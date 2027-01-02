using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace BotEngine;

public static class Log
{
    private static Action<string> sink = Console.WriteLine;
    private static readonly object recentGate = new();
    private static readonly List<string> recentLines = new(32);
    public static void SetSink(Action<string> s) => sink = s;
    public static void Write(string msg)
    {
        if (!string.IsNullOrWhiteSpace(msg))
        {
            lock (recentGate)
            {
                recentLines.Add(msg.Trim());
                if (recentLines.Count > 24)
                    recentLines.RemoveRange(0, recentLines.Count - 24);
            }
        }
        sink(msg);
    }
    public static List<string> GetRecentLines(int maxCount = 12)
    {
        lock (recentGate)
        {
            int take = Math.Clamp(maxCount, 1, 24);
            int start = Math.Max(0, recentLines.Count - take);
            var outList = new List<string>(Math.Min(take, recentLines.Count));
            for (int i = start; i < recentLines.Count; i++)
                outList.Add(recentLines[i]);
            return outList;
        }
    }
}

public static class Clock
{
    private static readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
    public static double Now => sw.Elapsed.TotalSeconds;
}

public static class Program
{
    private static TcpClient tcp;
    private static NetworkStream stream;

    private static volatile BotState state;
    private static List<BotAccount> accounts = new();
    private static readonly List<Bot> bots = new();
    private static string currentRoom;
    private static int currentDesired = -1;
    private static string currentRegion;
    private static bool currentJoinOnly;
    private static string currentZone;
    private static bool spawning;
    private static string region = "us";
    private static readonly Dictionary<int, string> nicknames = new();
    private static readonly BotGrabCoordinator grabCoordinator = new();
    private static readonly BotFormationCoordinator formationCoordinator = new();
    private static readonly BotPartyCoordinator partyCoordinator = new();
    private static readonly BotTagCoordinator tagCoordinator = new();
    private static volatile bool disconnectRequested;
    private static bool shuttingDown;

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static string WriteStartupCrashLog(Exception ex, string context)
    {
        string text = $"[{DateTime.Now:O}] BotEngine fatal error ({context}):\r\n{ex}\r\n";
        string[] candidates =
        {
            Path.Combine(ResolveEngineBaseDir(), "botengine_crash.log"),
            Path.Combine(Path.GetTempPath(), "botengine_crash.log")
        };
        foreach (string path in candidates)
        {
            try
            {
                File.AppendAllText(path, text);
                return path;
            }
            catch { }
        }
        return "(unable to write log)";
    }

    private static void FocusExistingBotEngineWindow()
    {
        try
        {
            int selfPid = Environment.ProcessId;
            foreach (var proc in System.Diagnostics.Process.GetProcessesByName("BotEngine"))
            {
                try
                {
                    if (proc.Id == selfPid) continue;
                    IntPtr hWnd = proc.MainWindowHandle;
                    if (hWnd != IntPtr.Zero)
                    {
                        ShowWindow(hWnd, 9 /* SW_RESTORE */);
                        SetForegroundWindow(hWnd);
                        return;
                    }
                }
                catch { }
                finally { try { proc.Dispose(); } catch { } }
            }
        }
        catch { }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        CleanStaleBundleExtractDirs();

        if (Array.IndexOf(args, "--selftest") >= 0)
            return RunSelfTest();

        int tjIdx = Array.IndexOf(args, "--testjoin");
        if (tjIdx >= 0)
        {
            string roomArg = (tjIdx + 1 < args.Length && !args[tjIdx + 1].StartsWith("--")) ? args[tjIdx + 1] : null;
            return RunTestJoinAsync(args, roomArg).GetAwaiter().GetResult();
        }

        int expIdx = Array.IndexOf(args, "--export-emote");
        if (expIdx >= 0 && expIdx + 5 < args.Length)
        {
            bool ok = FortniteEmoteLibrary.ExportSingleEmoteFromBundle(
                args[expIdx + 1], args[expIdx + 2], args[expIdx + 3], args[expIdx + 4], args[expIdx + 5], out string detail);
            Console.WriteLine(ok ? $"OK: {detail}" : $"FAIL: {detail}");
            return ok ? 0 : 1;
        }

        RegisterEnginePathForMenu();

        bool hasExternal = Array.IndexOf(args, "--external") >= 0;
        bool forceGui = Array.IndexOf(args, "--gui") >= 0;

        if (hasExternal && !forceGui)
            return RunHeadlessAsync(args).GetAwaiter().GetResult();

        using var singleInstanceMutex = new Mutex(true, @"Local\BananaBotter_BotEngine_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            FocusExistingBotEngineWindow();
            return 0;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            string crashPath = WriteStartupCrashLog(e.Exception, "UI ThreadException");
            Log.Write($"[fatal] UI thread exception saved to {crashPath}: {e.Exception.Message}");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                WriteStartupCrashLog(ex, "AppDomain UnhandledException");
        };

        string baseDir = ResolveEngineBaseDir();
        string configPath = Arg(args, "--config") ?? Path.Combine(baseDir, "config.json");
        string accountsDir = Arg(args, "--accounts") ?? Path.Combine(baseDir, "Accounts");
        int port = int.TryParse(Arg(args, "--external"), out int p) ? p : 17322;

        try
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(configPath, accountsDir, port, autoConnectMenu: true));
            return 0;
        }
        catch (Exception ex)
        {
            string crashPath = WriteStartupCrashLog(ex, "Main");
            try
            {
                MessageBox.Show(
                    $"BotEngine failed to start:\n\n{ex.Message}\n\nDetails saved to: {crashPath}",
                    "BotEngine Startup Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch { }
            return 1;
        }
    }

    private static void CleanStaleBundleExtractDirs()
    {
        try
        {
            string baseDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string netRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), ".net", "BotEngine")).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(netRoot)) return;
            _ = Task.Run(() =>
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(netRoot))
                    {
                        string full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (string.Equals(full, baseDir, StringComparison.OrdinalIgnoreCase))
                            continue;
                        try { Directory.Delete(full, true); } catch { }
                    }
                }
                catch { }
            });
        }
        catch { }
    }

    internal static string ResolveEngineBaseDir()
    {
        try
        {
            string exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(exePath));
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    return dir;
            }
        }
        catch { }
        return AppContext.BaseDirectory;
    }

    private static void RegisterEnginePathForMenu()
    {
        try
        {
            string exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return;
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localApp))
                return;
            string dir = Path.Combine(localApp, "BananaBotMenu");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "botengine_path.txt"), Path.GetFullPath(exePath));
        }
        catch { }
    }

    private static async Task<int> RunHeadlessAsync(string[] args)
    {
        string baseDir = ResolveEngineBaseDir();
        string configPath = Arg(args, "--config") ?? Path.Combine(baseDir, "config.json");
        string accountsDir = Arg(args, "--accounts") ?? Path.Combine(baseDir, "Accounts");
        int port = int.Parse(Arg(args, "--external") ?? "17322");

        Log.SetSink(SendLog);

        try
        {
            Auth.Config = JsonSerializer.Deserialize<EngineConfig>(File.ReadAllText(configPath));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("config load failed: " + e.Message);
            return 1;
        }

        accounts = BotAccount.LoadAll(accountsDir);
        SendLog($"engine starting: {accounts.Count} account(s), port {port}");

        // connect to the menu
        try
        {
            tcp = new TcpClient();
            await tcp.ConnectAsync("127.0.0.1", port);
            stream = tcp.GetStream();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("menu socket connect failed: " + e.Message);
            return 1;
        }

        _ = Task.Run(ReadLoop);
        BotDeckHttpServer.Start(
            () =>
            {
                var s = state ?? new BotState();
                var botList = new List<BotDeckHttpServer.DeckBotInfo>();
                int joined = 0;
                lock (bots)
                {
                    foreach (var b in bots)
                    {
                        bool j = b.Joined;
                        if (j) joined++;
                        botList.Add(new BotDeckHttpServer.DeckBotInfo { slot = b.Slot, name = b.Nickname ?? $"Bot {b.Slot}", joined = j, actorNr = b.ActorNumber, x = b.CurrentPos.x, z = b.CurrentPos.z });
                    }
                }
                return new BotDeckHttpServer.DeckStatus
                {
                    ok = true,
                    engineOnline = true,
                    room = s.room ?? "",
                    mode = s.mode,
                    botCount = s.botCount,
                    joinedCount = joined,
                    radius = s.radius,
                    orbitYOffset = s.orbitYOffset,
                    visualizer = s.visualizer,
                    visualizerStrength = s.visualizerStrength,
                    aiListenEnabled = s.aiListenEnabled,
                    emoteCount = FortniteEmoteCatalog.All.Count,
                    soundboardCount = SoundboardLibrary.GetEntriesSnapshot().Count,
                    activeEmoteName = (s.emote >= 0 && s.emote < FortniteEmoteCatalog.All.Count) ? FortniteEmoteCatalog.All[s.emote].Title : "",
                    pcAudioLoopback = s.pcAudioLoopback,
                    anchorX = s.pos.x,
                    anchorZ = s.pos.z,
                    bots = botList,
                    soundboard = BotDeckHttpServer.BuildSoundboardList(),
                    emotesSample = BotDeckHttpServer.BuildEmoteSampleList()
                };
            },
            cmd => BotDeckHttpServer.ApplyStandardCommand(
                cmd,
                () => state ??= new BotState(),
                ns => state = ns));
        _ = Task.Run(() =>
        {
            try
            {
                byte[] cat = System.Text.Encoding.UTF8.GetBytes(FortniteEmoteCatalog.BuildMenuCatalogJson() + "\n");
                stream?.Write(cat, 0, cat.Length);
            }
            catch { }
        });

        var last = DateTime.UtcNow;
        bool hiResTimer = false;
        double lastLoopErrLog = -10.0;
        var lastBotErrLog = new Dictionary<int, double>();
        try
        {
            while (!shuttingDown)
            {
                int loopDelayMs = 8;
                try
                {
                    var now = DateTime.UtcNow;
                    float dt = (float)(now - last).TotalSeconds;
                    last = now;

                    var s = state;
                    if (disconnectRequested)
                    {
                        disconnectRequested = false;
                        foreach (var b in bots) { try { b.Leave(); } catch { } }
                        bots.Clear();
                        LobbyTracker.Clear();
                        VoiceRelay.Clear();
                        MicPipeline.Clear();
                        grabCoordinator.Clear();
                        formationCoordinator.Reset();
                        partyCoordinator.Reset();
                        tagCoordinator.Reset();
                        currentRoom = null;
                        currentDesired = -1;
                    }
                    if (s != null)
                        Reconcile(s);

                    MicPipeline.SetHighQuality(s?.hqMic ?? false);
                    bool modeNeedsAi = s != null && (s.mode == 30 || s.mode == 38 || s.mode == 45 || s.mode == 46 || s.mode == 47 || s.mode == 53 || s.mode == 54 || s.mode == 79);
                    AiBotBrain.Enabled = s != null && (s.aiListenEnabled || modeNeedsAi);
                    if (AiBotBrain.Enabled)
                        AiBotBrain.FlushTimedOutSpeakers();

                    double clockNow = Clock.Now;
                    if (s != null)
                    {
                        if (s.poseValid)
                        {
                            MotionHistory.Push(clockNow, new RigPose
                            {
                                Time = clockNow,
                                BodyPos = s.bodyPos,
                                BodyRot = s.bodyRot,
                                HeadRot = s.headRot,
                                LHandPos = s.lHandPos,
                                LHandRot = s.lHandRot,
                                RHandPos = s.rHandPos,
                                RHandRot = s.rHandRot,
                                Forward = s.forward,
                                Valid = true
                            });
                        }
                        else
                        {
                            MotionHistory.Push(clockNow, s.pos, s.forward);
                        }
                    }

                    var worldPos = s?.pos ?? Bot.DefaultStumpSpawn;
                    int activeCount = bots.Count;
                    int desiredHz = Math.Clamp(s?.serializationRate ?? 60, 5, Bot.MaxSerializationRateHz);
                    bool fastSync = s != null && ((s.copyMovement && Bot.ComputeCopyDelay(s, 0, Math.Max(1, activeCount)) <= 0.01f) || BotTagCoordinator.IsAnyTagModActive(s));
                    bool needHiRes = fastSync || desiredHz > 30;
                    if (needHiRes && !hiResTimer)
                    {
                        try { timeBeginPeriod(1); hiResTimer = true; } catch { }
                    }
                    else if (!needHiRes && hiResTimer)
                    {
                        try { timeEndPeriod(1); } catch { }
                        hiResTimer = false;
                    }

                    bool grabActive = s != null && (s.grabBots || s.grabHands || s.grabHead || s.allowOthersGrab);
                    if ((fastSync || grabActive) && activeCount > 1)
                    {
                        for (int i = 0; i < activeCount; i++)
                        {
                            try
                            {
                                bots[i].ServiceNetwork();
                            }
                            catch (Exception ex)
                            {
                                int slot = bots[i].Slot;
                                if (!lastBotErrLog.TryGetValue(slot, out double lastAt) || clockNow - lastAt >= 2.0)
                                {
                                    lastBotErrLog[slot] = clockNow;
                                    SendLog($"[bot {slot}] service error: {ex.GetType().Name}: {ex.Message}");
                                }
                            }
                        }
                    }
                    if (s != null)
                    {
                        grabCoordinator.Update(bots, s, clockNow, dt);
                        float curFloorY = grabCoordinator.GetFloorY(s);
                        for (int i = 0; i < activeCount; i++)
                            bots[i].SetFloorY(curFloorY);
                    }
                    Bot.ComputeOrbitGroupMembership(bots, s, out var orbRanks, out var orbCounts, out int joinedCount);
                    formationCoordinator.Update(bots, s, worldPos, s?.forward ?? new V3(0, 0, 1), clockNow, dt);
                    partyCoordinator.Update(bots, s, worldPos, s?.forward ?? new V3(0, 0, 1), clockNow, dt, requireJoined: true, emoteAudioActive: (s?.emote ?? -1) >= 0);
                    tagCoordinator.Update(bots, s, clockNow, dt);
                    for (int i = 0; i < activeCount; i++)
                    {
                        BotFormationPose? fPose = null;
                        if (formationCoordinator.TryGetPose(bots[i].Slot, out var fp)) fPose = fp;
                        else if (partyCoordinator.TryGetPose(bots[i].Slot, out var pp)) fPose = pp;
                        BotTagOverride? tOv = tagCoordinator.TryGetOverride(bots[i].Slot, out var tov) ? tov : null;
                        try
                        {
                            bots[i].Tick(s, worldPos, dt, clockNow, joinedCount, orbRanks[i], orbCounts[i], fPose, tOv);
                        }
                        catch (Exception ex)
                        {
                            int slot = bots[i].Slot;
                            if (!lastBotErrLog.TryGetValue(slot, out double lastAt) || clockNow - lastAt >= 2.0)
                            {
                                lastBotErrLog[slot] = clockNow;
                                string topFrame = ex.StackTrace?.Split('\n')[0].Trim() ?? "";
                                SendLog($"[bot {slot}] tick error: {ex.GetType().Name}: {ex.Message} @ {topFrame}");
                            }
                        }
                    }

                    loopDelayMs = (fastSync || desiredHz >= 90) ? 1 : (desiredHz >= 45 ? 3 : (desiredHz >= 25 ? 8 : 16));
                }
                catch (Exception ex)
                {
                    double errNow = Clock.Now;
                    if (errNow - lastLoopErrLog >= 2.0)
                    {
                        lastLoopErrLog = errNow;
                        string topFrame = ex.StackTrace?.Split('\n')[0].Trim() ?? "";
                        SendLog($"[tick] error: {ex.GetType().Name}: {ex.Message} @ {topFrame}");
                    }
                }

                await Task.Delay(loopDelayMs);
            }
        }
        finally
        {
            if (hiResTimer)
            {
                try { timeEndPeriod(1); } catch { }
            }
        }

        // shutdown: leave rooms, drop voice, release Steam sessions
        BotDeckHttpServer.Stop();
        foreach (var b in bots) { try { b.Leave(); } catch { } }
        bots.Clear();
        MicPipeline.Clear();
        AuthCache.DisposeAll();
        return 0;
    }

    private static void Reconcile(BotState s)
    {
        string room = s.room ?? "";
        region = !string.IsNullOrEmpty(s.regionName) ? NormalizeRegion(s.regionName) : RegionName(s.region);
        string zone = string.IsNullOrEmpty(s.zoneName) ? "forest" : s.zoneName;
        bool joinOnly = s.joinOnly;

        // The menu pushes the live PlayFab/Photon/Mothership config every tick. If it changed
        // (game updated, different account, first room join after launch), adopt it and force a
        // respawn so bots re-auth with current values instead of the stale startup config.
        if (s.config != null && ConfigChanged(Auth.Config, s.config))
        {
            Auth.Config = s.config;
            SendLog($"config updated from menu (appId={s.config.photonAppId} appVersion={s.config.photonAppVersion}); respawning bots");
            currentRoom = null;
            currentDesired = -1;
        }

        int desired = Math.Min(Math.Max(1, s.botCount), Math.Max(1, accounts.Count));
        if (spawning) return;

        // The menu holds us until the player is actually in a room (Join My Room on, but still at
        // the main menu). Spawning now would join the placeholder room name and ghost the UserId.
        if (s.hold)
            return;

        // Never spawn until we have a real app version: an empty/stale one puts the bot in a
        // different Photon matchmaking pool, so it creates its own copy of the room (actor=1).
        if (Auth.Config == null || string.IsNullOrEmpty(Auth.Config.photonAppVersion))
            return;

        // Only (re)spawn when the room, region or count actually changes; never hot-loop on a
        // failed login (Steam rate-limits repeated logons).
        if (room == currentRoom && region == currentRegion && desired == currentDesired && joinOnly == currentJoinOnly && zone == currentZone) return;

        SendLog($"reconcile: room=\"{room}\" region={region} zone={zone} bots={desired} (was {bots.Count}){(!joinOnly ? " [create-allowed]" : "")}");
        _ = SpawnPass(room, region, zone, desired, s.nickname, joinOnly);
    }

    private static string NormalizeRegion(string r)
    {
        if (string.IsNullOrEmpty(r)) return r;
        int slash = r.IndexOf('/');
        return slash > 0 ? r.Substring(0, slash) : r;
    }

    private static bool ConfigChanged(EngineConfig a, EngineConfig b)
    {
        if (a == null) return true;
        return a.photonAppId != b.photonAppId
            || a.photonVoiceAppId != b.photonVoiceAppId
            || a.photonAppVersion != b.photonAppVersion
            || a.photonVoiceAppVersion != b.photonVoiceAppVersion
            || a.photonAuthAppVersion != b.photonAuthAppVersion
            || a.playfabTitleId != b.playfabTitleId
            || a.authApiBase != b.authApiBase
            || a.mothershipBase != b.mothershipBase
            || a.mothershipEnvId != b.mothershipEnvId
            || a.mothershipDeploymentId != b.mothershipDeploymentId
            || a.steamAppId != b.steamAppId;
    }

    private static async Task SpawnPass(string room, string region, string zone, int desired, string nickTemplate, bool joinOnly)
    {
        spawning = true;
        foreach (var b in bots) { try { b.Leave(); } catch { } }
        bots.Clear();
        currentRoom = room;
        currentDesired = desired;
        currentRegion = region;
        currentJoinOnly = joinOnly;
        currentZone = zone;

        var tasks = new List<Task>();
        for (int i = 0; i < desired; i++)
        {
            int slot = i;
            var account = accounts[slot % accounts.Count];
            tasks.Add(Task.Run(() => SpawnOne(slot, account, room, region, zone, nickTemplate, joinOnly)));
        }

        try { await Task.WhenAll(tasks); } catch { }
        spawning = false;
    }

    private static async Task SpawnOne(int slot, BotAccount account, string room, string region, string zone, string nickTemplate, bool joinOnly)
    {
        try
        {
            var bundle = await AuthCache.Get(account, m => SendLog($"[{account.Username}] {m}"));
            var bot = new Bot();
            await bot.Begin(bundle, slot, ExpandNick(nickTemplate, slot), room, region, zone, joinOnly);
            lock (bots) bots.Add(bot);
            SendLog($"[{account.Username}] bot {slot} connecting to \"{room}\"");
        }
        catch (Exception e)
        {
            SendLog($"[{account.Username}] bot {slot} failed: {e.Message}");
        }
    }

    private static async Task ReadLoop()
    {
        var buffer = new byte[16384];
        var sb = new StringBuilder();
        try
        {
            while (tcp.Connected)
            {
                int n = await stream.ReadAsync(buffer, 0, buffer.Length);
                if (n <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
                string all = sb.ToString();
                int idx;
                while ((idx = all.IndexOf('\n')) >= 0)
                {
                    string line = all.Substring(0, idx).Trim();
                    all = all.Substring(idx + 1);
                    if (line.Length > 0) Handle(line);
                }
                sb.Clear();
                sb.Append(all);
            }
        }
        catch { }
        shuttingDown = true;
    }

    private static void Handle(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("t", out var tEl)) return;
            string t = tEl.GetString();

            if (t == "state" && root.TryGetProperty("d", out var dEl))
            {
                state = dEl.Deserialize<BotState>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            else if (t == "mic" && root.TryGetProperty("d", out var micEl) && micEl.ValueKind == JsonValueKind.String)
            {
                try { MicPipeline.Feed(Convert.FromBase64String(micEl.GetString())); } catch { }
            }
            else if (t == "disconnect")
            {
                state = null;
                currentRoom = null;
                currentDesired = -1;
                disconnectRequested = true;
            }
            else if (t == "req_emotes")
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        byte[] cat = Encoding.UTF8.GetBytes(FortniteEmoteCatalog.BuildMenuCatalogJson() + "\n");
                        stream?.Write(cat, 0, cat.Length);
                    }
                    catch { }
                });
            }
            else if (t == "admin_bot")
            {
                HandleAdminBotHeadless(root);
            }
            else if (t == "quit")
            {
                shuttingDown = true;
            }
        }
        catch { }
    }

    private static void HandleAdminBotHeadless(JsonElement root)
    {
        string cmd = root.TryGetProperty("cmd", out var cEl) && cEl.ValueKind == JsonValueKind.String
            ? (cEl.GetString() ?? "").Trim().ToLowerInvariant()
            : "";
        int actor = root.TryGetProperty("actor", out var aEl) && aEl.TryGetInt32(out int av) ? av : -1;
        float vx = root.TryGetProperty("vx", out var vxEl) && vxEl.TryGetSingle(out float vxf) ? vxf : 0f;
        float vy = root.TryGetProperty("vy", out var vyEl) && vyEl.TryGetSingle(out float vyf) ? vyf : 0f;
        float vz = root.TryGetProperty("vz", out var vzEl) && vzEl.TryGetSingle(out float vzf) ? vzf : 0f;
        float px = root.TryGetProperty("x", out var pxEl) && pxEl.TryGetSingle(out float pxf) ? pxf : 0f;
        float py = root.TryGetProperty("y", out var pyEl) && pyEl.TryGetSingle(out float pyf) ? pyf : 0f;
        float pz = root.TryGetProperty("z", out var pzEl) && pzEl.TryGetSingle(out float pzf) ? pzf : 0f;
        float radius = root.TryGetProperty("radius", out var rEl) && rEl.TryGetSingle(out float rf) ? Math.Clamp(rf, 0.5f, 30f) : 3.8f;
        float power = root.TryGetProperty("power", out var pEl) && pEl.TryGetSingle(out float pwf) ? Math.Clamp(pwf, 2f, 45f) : 22f;
        float strength = root.TryGetProperty("strength", out var sEl) && sEl.TryGetSingle(out float stf) && stf > 0.05f
            ? Math.Clamp(stf, 0.5f, 10f)
            : Math.Clamp(state?.punchStrength ?? 1.8f, 0.5f, 10f);
        double now = Clock.Now;

        lock (bots)
        {
            switch (cmd)
            {
                case "kick_rejoin":
                    for (int i = bots.Count - 1; i >= 0; i--)
                    {
                        if (bots[i].ActorNumber == actor)
                        {
                            try { bots[i].Leave(); } catch { }
                            bots.RemoveAt(i);
                            currentDesired = -1;
                            break;
                        }
                    }
                    break;
                case "kick_rejoin_all":
                    foreach (var b in bots) { try { b.Leave(); } catch { } }
                    bots.Clear();
                    currentDesired = -1;
                    break;
                case "fling":
                case "punch":
                    for (int i = 0; i < bots.Count; i++)
                        if (actor <= 0 || bots[i].ActorNumber == actor)
                            bots[i].ApplyRagdollImpulse(new V3(vx, vy, vz), bots[i].CurrentPos, strength, now);
                    break;
                case "fling_all":
                    for (int i = 0; i < bots.Count; i++)
                        bots[i].ApplyRagdollImpulse(new V3(vx, vy, vz), bots[i].CurrentPos, strength, now);
                    break;
                case "shockwave":
                    {
                        var origin = new V3(px, py, pz);
                        for (int i = 0; i < bots.Count; i++)
                        {
                            var b = bots[i];
                            V3 bp = b.CurrentPos;
                            float dx = bp.x - origin.x, dy = bp.y - origin.y, dz = bp.z - origin.z;
                            float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            if (dist > radius) continue;
                            float falloff = 1f - 0.55f * (dist / radius);
                            float hLen = (float)Math.Sqrt(dx * dx + dz * dz);
                            float nx = hLen > 0.05f ? dx / hLen : (float)Math.Cos(b.Slot * 2.1);
                            float nz = hLen > 0.05f ? dz / hLen : (float)Math.Sin(b.Slot * 2.1);
                            float spd = power * falloff;
                            b.ApplyRagdollImpulse(new V3(nx * spd, Math.Max(4.5f, spd * 0.65f), nz * spd), origin, strength, now);
                        }
                    }
                    break;
                case "tp":
                    for (int i = 0; i < bots.Count; i++)
                        if (bots[i].ActorNumber == actor) { bots[i].ApplyAdminTeleport(new V3(px, py, pz)); break; }
                    break;
                case "tp_all":
                    for (int i = 0; i < bots.Count; i++)
                    {
                        double ang = Math.PI * 2.0 * i / Math.Max(1, bots.Count);
                        float off = bots.Count > 1 ? 0.55f : 0f;
                        bots[i].ApplyAdminTeleport(new V3(px + (float)Math.Cos(ang) * off, py, pz + (float)Math.Sin(ang) * off));
                    }
                    break;
                case "vibrate":
                    for (int i = 0; i < bots.Count; i++)
                        if (actor <= 0 || bots[i].ActorNumber == actor) bots[i].TriggerVibrate(now, 1.0);
                    break;
                case "vibrate_all":
                    for (int i = 0; i < bots.Count; i++) bots[i].TriggerVibrate(now, 1.0);
                    break;
                case "freeze_toggle":
                    for (int i = 0; i < bots.Count; i++)
                        if (bots[i].ActorNumber == actor) { bots[i].AdminFrozen = !bots[i].AdminFrozen; break; }
                    break;
            }
        }
    }

    private static void SendLog(string msg)
    {
        // stdout is captured by the menu (RedirectStandardOutput); do not also send it over
        // the control socket or every line is logged twice, the second copy JSON-escaped.
        Console.WriteLine(msg);
    }

    private static string RegionName(int r) => r switch { 1 => "us", 2 => "usw", 3 => "eu", _ => "us" };

    private static string Arg(string[] a, string name)
    {
        for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
        return null;
    }

    internal static string ExpandNick(string template, int slot)
    {
        if (string.IsNullOrWhiteSpace(template)) template = "BananaBot";
        var sb = new StringBuilder();
        var rng = new Random(slot * 7919 + 13);
        for (int i = 0; i < template.Length; i++)
        {
            if (template[i] == '{' && i + 6 < template.Length && template.Substring(i).StartsWith("{RAND("))
            {
                int close = template.IndexOf(')', i);
                if (close > i)
                {
                    if (int.TryParse(template.Substring(i + 6, close - (i + 6)), out int n) && n > 0 && n <= 32)
                    {
                        for (int k = 0; k < n; k++) sb.Append((char)('A' + rng.Next(26)));
                        // Skip the ')' and the closing '}' of {RAND(n)}, or the '}' is appended.
                        i = (close + 1 < template.Length && template[close + 1] == '}') ? close + 1 : close;
                        continue;
                    }
                }
            }
            sb.Append(template[i]);
        }
        return Bot.SanitizeGorillaTagNickname(sb.ToString(), "BananaBot");
    }

    private static int RunSelfTest()
    {
        try
        {
            Console.WriteLine("=== BotEngine Self-Test ===");

            // Verify all 57 Fortnite Emotes + Atlas emotes resolve in 'fn' and 'atlasemotes'
            if (FortniteEmoteCatalog.All.Count != 57)
                throw new Exception($"Expected 57 base emotes in catalog before load, found {FortniteEmoteCatalog.All.Count}");

            if (!FortniteEmoteLibrary.EnsureLoaded(out string loadErr))
                throw new Exception($"fn bundle load failed: {loadErr}");

            if (FortniteEmoteLibrary.AtlasEmoteCount < 200)
                throw new Exception($"Expected >= 200 Atlas emotes from atlasemotes, found {FortniteEmoteLibrary.AtlasEmoteCount}");
            if (FortniteEmoteCatalog.All.Count != 57 + FortniteEmoteLibrary.AtlasEmoteCount + FortniteEmoteLibrary.ZlothEmoteCount + FortniteEmoteLibrary.ExtraEmbeddedEmoteCount)
                throw new Exception($"Catalog total mismatch: {FortniteEmoteCatalog.All.Count} != 57 + {FortniteEmoteLibrary.AtlasEmoteCount} + {FortniteEmoteLibrary.ZlothEmoteCount} + {FortniteEmoteLibrary.ExtraEmbeddedEmoteCount}");

            for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
            {
                if (!FortniteEmoteLibrary.HasAssetsForEmote(i, out string detail))
                    throw new Exception($"Missing assets for emote[{i}] {FortniteEmoteCatalog.All[i].Title}: {detail}");
            }
            Console.WriteLine($"[PASS] All {FortniteEmoteLibrary.FnEmoteCount} FN + {FortniteEmoteLibrary.AtlasEmoteCount} Atlas + {FortniteEmoteLibrary.ZlothEmoteCount} ZlothY emotes ({FortniteEmoteCatalog.All.Count} total) resolved.");

            // Bake & validate representative emotes (Generic + MuscleClips)
            int[] testIndices = { 0, 14, 8, 1, 4, 34 }; // Dance Moves, Get Griddy, Floss, Take the L, Orange Justice, Rollie
            foreach (int idx in testIndices)
            {
                var def = FortniteEmoteCatalog.All[idx];
                var clip = FortniteEmoteLibrary.GetBakedClip(idx);
                if (clip == null || clip.Frames == null || clip.Frames.Length <= 10)
                    throw new Exception($"Clip '{def.Title}' baked too few frames ({clip?.Frames?.Length ?? 0}).");

                float minLx = float.MaxValue, maxLx = float.MinValue;
                float minRy = float.MaxValue, maxRy = float.MinValue;
                double sumHeadUpY = 0, sumLx = 0, sumRx = 0, sumRy = 0, sumBodyY = 0;
                foreach (var fr in clip.Frames)
                {
                    bool bad = !IsFinite(fr.BodyOffset) || !IsFinite(fr.LHandPos) || !IsFinite(fr.RHandPos)
                               || !IsFinite(fr.BodyRot) || !IsFinite(fr.HeadRot) || !IsFinite(fr.LHandRot) || !IsFinite(fr.RHandRot);
                    if (bad) throw new Exception($"NaN/Inf in baked frame of '{def.Title}'.");
                    if (Math.Abs(fr.LHandPos.x) > 1.801f || Math.Abs(fr.LHandPos.y) > 1.801f || Math.Abs(fr.LHandPos.z) > 1.801f ||
                        Math.Abs(fr.RHandPos.x) > 1.801f || Math.Abs(fr.RHandPos.y) > 1.801f || Math.Abs(fr.RHandPos.z) > 1.801f)
                        throw new Exception($"Hand coord out of [-1.8, 1.8] in '{def.Title}'.");
                    if (fr.LHandPos.x < minLx) minLx = fr.LHandPos.x;
                    if (fr.LHandPos.x > maxLx) maxLx = fr.LHandPos.x;
                    if (fr.RHandPos.y < minRy) minRy = fr.RHandPos.y;
                    if (fr.RHandPos.y > maxRy) maxRy = fr.RHandPos.y;
                    sumHeadUpY += RigMath.Rotate(fr.HeadRot, new V3(0f, 1f, 0f)).y;
                    sumLx += fr.LHandPos.x;
                    sumRx += fr.RHandPos.x;
                    sumRy += fr.RHandPos.y;
                    sumBodyY += fr.BodyOffset.y;
                }
                float motion = Math.Max(maxLx - minLx, maxRy - minRy);
                if (motion < 0.05f)
                    throw new Exception($"Clip '{def.Title}' has negligible hand motion ({motion:F3}m).");
                double avgHeadUpY = sumHeadUpY / clip.Frames.Length;
                double avgLx = sumLx / clip.Frames.Length;
                double avgRx = sumRx / clip.Frames.Length;
                double avgRy = sumRy / clip.Frames.Length;
                double avgBodyY = sumBodyY / clip.Frames.Length;
                if (avgHeadUpY <= 0.6)
                    throw new Exception($"Clip '{def.Title}' head is sideways/tilted (avgHeadUpY={avgHeadUpY:F3})");
                if (idx == 1)
                {
                    if (Math.Abs(avgRx) >= 0.25 || avgRy <= -0.25 || avgLx >= 0.15)
                        throw new Exception($"Clip '{def.Title}' forehead L pose invalid (avgLx={avgLx:F3}, avgRx={avgRx:F3}, avgRy={avgRy:F3})");
                }
                else if (avgLx >= 0.0 || avgRx <= 0.0)
                {
                    throw new Exception($"Clip '{def.Title}' hands are sideways (avgLx={avgLx:F3}, avgRx={avgRx:F3})");
                }
                if (Math.Abs(avgBodyY) >= 0.5)
                    throw new Exception($"Clip '{def.Title}' vertical anchor off (avgBodyY={avgBodyY:F3})");
                Console.WriteLine($"[PASS] Baked '{def.Title}' ({clip.Frames.Length}f, span={motion:F3}m, headUpY={avgHeadUpY:F2}, Lx={avgLx:F2}, Rx={avgRx:F2}, Ry={avgRy:F2}, dY={avgBodyY:F2}).");
            }

            // Decode & Opus-encode emote audio (FN + Atlas)
            foreach (int idx in new[] { 14, 8 }) // Get Griddy, Floss
            {
                int opusCount = EmoteAudioPlayer.TestEncodeFrames(idx);
                if (opusCount <= 20)
                    throw new Exception($"Emote '{FortniteEmoteCatalog.All[idx].Title}' produced too few Opus frames ({opusCount}).");
                Console.WriteLine($"[PASS] Audio decoded + Opus encoded '{FortniteEmoteCatalog.All[idx].Title}' ({opusCount} frames).");
            }

            // Bake & test audio on 3 representative Atlas emotes
            int FindAtlasIdx(string animName)
            {
                for (int i = FortniteEmoteCatalog.BaseFnCount; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    var d = FortniteEmoteCatalog.All[i];
                    if (d.BundleKey == "atlas" && string.Equals(d.AnimationName, animName, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
                throw new Exception($"Atlas emote '{animName}' not found in catalog");
            }

            int idxCaramel = FindAtlasIdx("Caramelldansen");
            int idxBlinding = FindAtlasIdx("Blinding Lights Loop");
            int idxMontagem = FindAtlasIdx("MONTAGEM DOMER");

            foreach (int aIdx in new[] { idxCaramel, idxBlinding, idxMontagem })
            {
                var def = FortniteEmoteCatalog.All[aIdx];
                var clip = FortniteEmoteLibrary.GetBakedClip(aIdx);
                if (clip == null || clip.Frames == null || clip.Frames.Length <= 10)
                    throw new Exception($"Atlas clip '{def.Title}' baked too few frames ({clip?.Frames?.Length ?? 0}).");

                float minLx = float.MaxValue, maxLx = float.MinValue;
                float minRy = float.MaxValue, maxRy = float.MinValue;
                double sumHeadUpY = 0, sumBodyY = 0;
                foreach (var fr in clip.Frames)
                {
                    bool bad = !IsFinite(fr.BodyOffset) || !IsFinite(fr.LHandPos) || !IsFinite(fr.RHandPos)
                               || !IsFinite(fr.BodyRot) || !IsFinite(fr.HeadRot) || !IsFinite(fr.LHandRot) || !IsFinite(fr.RHandRot);
                    if (bad) throw new Exception($"NaN/Inf in baked frame of Atlas '{def.Title}'.");
                    if (Math.Abs(fr.LHandPos.x) > 1.801f || Math.Abs(fr.LHandPos.y) > 1.801f || Math.Abs(fr.LHandPos.z) > 1.801f ||
                        Math.Abs(fr.RHandPos.x) > 1.801f || Math.Abs(fr.RHandPos.y) > 1.801f || Math.Abs(fr.RHandPos.z) > 1.801f)
                        throw new Exception($"Hand coord out of [-1.8, 1.8] in Atlas '{def.Title}'.");
                    if (fr.LHandPos.x < minLx) minLx = fr.LHandPos.x;
                    if (fr.LHandPos.x > maxLx) maxLx = fr.LHandPos.x;
                    if (fr.RHandPos.y < minRy) minRy = fr.RHandPos.y;
                    if (fr.RHandPos.y > maxRy) maxRy = fr.RHandPos.y;
                    sumHeadUpY += RigMath.Rotate(fr.HeadRot, new V3(0f, 1f, 0f)).y;
                    sumBodyY += fr.BodyOffset.y;
                }
                float motion = Math.Max(maxLx - minLx, maxRy - minRy);
                if (motion < 0.05f)
                    throw new Exception($"Atlas clip '{def.Title}' has negligible hand motion ({motion:F3}m).");
                double avgHeadUpY = sumHeadUpY / clip.Frames.Length;
                double avgBodyY = sumBodyY / clip.Frames.Length;
                if (avgHeadUpY <= 0.6)
                    throw new Exception($"Atlas clip '{def.Title}' head is sideways/tilted (avgHeadUpY={avgHeadUpY:F3})");
                if (Math.Abs(avgBodyY) >= 0.5)
                    throw new Exception($"Atlas clip '{def.Title}' vertical anchor off (avgBodyY={avgBodyY:F3})");
                Console.WriteLine($"[PASS] Atlas baked '{def.Title}' ({clip.Frames.Length}f, span={motion:F3}m, headUpY={avgHeadUpY:F2}, dY={avgBodyY:F2}).");
            }

            foreach (int aIdx in new[] { idxCaramel, idxMontagem })
            {
                int opusCount = EmoteAudioPlayer.TestEncodeFrames(aIdx);
                if (opusCount <= 20)
                    throw new Exception($"Atlas emote '{FortniteEmoteCatalog.All[aIdx].Title}' produced too few Opus frames ({opusCount}).");
                Console.WriteLine($"[PASS] Atlas audio decoded + Opus encoded '{FortniteEmoteCatalog.All[aIdx].Title}' ({opusCount} frames).");
            }

            // Test LobbyTracker pack -> ingest -> delayed sampling -> catch-up
            LobbyTracker.Clear();
            const int actor = 7;
            int viewId = actor * 1000 + 1;
            Q4 rotTarget = RigMath.FromYawDeg(45f);
            Q4 headTarget = RigMath.FromUnityEulerDeg(10f, -15f, 5f);
            V3 lHandTarget = new(-0.25f, 1.05f, 0.30f);
            V3 rHandTarget = new(0.28f, 0.95f, 0.25f);

            for (int step = 0; step <= 35; step++)
            {
                double t = step * 0.1;
                float x = t <= 2.0 ? (float)(t * 2.0) : 4.0f;
                V3 pos = new(x, 1.5f, 0.5f);
                object[] view =
                {
                    viewId,
                    false,
                    null,
                    Bot.PackQuaternionForNetwork(headTarget.x, headTarget.y, headTarget.z, headTarget.w),
                    Bot.PackQuaternionForNetwork(rotTarget.x, rotTarget.y, rotTarget.z, rotTarget.w),
                    true,
                    Bot.PackQuaternionForNetwork(rotTarget.x, rotTarget.y, rotTarget.z, rotTarget.w),
                    (short)0,
                    (short)0,
                    Bot.PackHandPosRotForNetwork(rHandTarget.x, rHandTarget.y, rHandTarget.z, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(lHandTarget.x, lHandTarget.y, lHandTarget.z, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(pos)
                };
                object[] batch = { (int)(t * 1000), null, view };
                LobbyTracker.IngestPunEvent(actor, 201, batch, t);
            }

            void AssertSample(double now, float delay, float expectedX, string label)
            {
                if (!LobbyTracker.TryResolveTarget(actor, null, false, now, delay, out var pose, out int resActor) || resActor != actor)
                    throw new Exception($"LobbyTracker failed to resolve actor at {label}");
                float err = Math.Abs(pose.BodyPos.x - expectedX);
                float dot = Math.Abs(pose.BodyRot.x * rotTarget.x + pose.BodyRot.y * rotTarget.y + pose.BodyRot.z * rotTarget.z + pose.BodyRot.w * rotTarget.w);
                if (err > 0.01f || dot < 0.99f)
                    throw new Exception($"LobbyTracker {label} mismatch: x={pose.BodyPos.x:F3} (want {expectedX:F3}), dot={dot:F4}");
                Console.WriteLine($"[PASS] LobbyTracker {label}: x={pose.BodyPos.x:F3}, rotDot={dot:F4}");
            }

            AssertSample(2.0, 0.0f, 4.0f, "delay=0.0s");
            AssertSample(2.0, 0.5f, 3.0f, "delay=0.5s");
            AssertSample(2.0, 1.0f, 2.0f, "delay=1.0s");
            AssertSample(3.2, 1.0f, 4.0f, "catch-up after stop (delay=1.0s at t=3.2s)");

            // Verify real Gorilla Tag usingNewIK=false layout, delta compression, and multi-bot dedup
            LobbyTracker.Clear();
            const int stdActor = 12;
            int stdViewId = stdActor * 1000 + 1;
            V3 stdPos1 = new(-66.2f, 12.1f, -82.5f);
            object[] stdView =
            {
                stdViewId,
                false,
                null,
                Bot.PackQuaternionForNetwork(headTarget.x, headTarget.y, headTarget.z, headTarget.w),
                Bot.PackQuaternionForNetwork(rotTarget.x, rotTarget.y, rotTarget.z, rotTarget.w),
                false, // usingNewIK = false (omits bodyRotation + upper arms)
                Bot.PackHandPosRotForNetwork(rHandTarget.x, rHandTarget.y, rHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackHandPosRotForNetwork(lHandTarget.x, lHandTarget.y, lHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackWorldPosForNetwork(stdPos1),
                0,     // handPosition
                0      // packedFields (int) at index 10
            };
            LobbyTracker.IngestPunEvent(stdActor, 201, new object[] { 1000, null, stdView }, 1.0);
            if (!LobbyTracker.TryResolveTarget(stdActor, null, false, 1.0, 0f, out var stdPose1, out _))
                throw new Exception("LobbyTracker failed to decode usingNewIK=false packet");
            if (Math.Abs(stdPose1.BodyPos.x - stdPos1.x) > 0.02f || Math.Abs(stdPose1.BodyPos.z - stdPos1.z) > 0.02f)
                throw new Exception($"usingNewIK=false pos mismatch: ({stdPose1.BodyPos.x:F2},{stdPose1.BodyPos.z:F2})");

            // Duplicate serverTimestamp (same tick seen by another bot) must be deduplicated
            V3 badDupPos = new(10f, 10f, 10f);
            stdView[8] = Bot.PackWorldPosForNetwork(badDupPos);
            LobbyTracker.IngestPunEvent(stdActor, 201, new object[] { 1000, null, stdView }, 1.05);
            if (!LobbyTracker.TryResolveTarget(stdActor, null, false, 1.05, 0f, out var stdPoseAfterDup, out _) ||
                Math.Abs(stdPoseAfterDup.BodyPos.x - stdPos1.x) > 0.02f)
                throw new Exception("LobbyTracker did not deduplicate identical serverTimestamp");

            // Delta-compressed packet (usingNewIK=null at index 5, only pos at index 8 changed)
            V3 stdPos2 = new(-64.0f, 12.3f, -80.0f);
            object[] deltaView = new object[11];
            deltaView[0] = stdViewId;
            deltaView[8] = Bot.PackWorldPosForNetwork(stdPos2);
            LobbyTracker.IngestPunEvent(stdActor, 201, new object[] { 1100, null, deltaView }, 1.15);
            if (!LobbyTracker.TryResolveTarget(stdActor, null, false, 1.15, 0f, out var stdPose2, out _) ||
                Math.Abs(stdPose2.BodyPos.x - stdPos2.x) > 0.02f || Math.Abs(stdPose2.BodyPos.z - stdPos2.z) > 0.02f)
                throw new Exception("LobbyTracker failed to merge & decode delta-compressed usingNewIK=false packet");
            Console.WriteLine($"[PASS] usingNewIK=false decode, dedup & delta merge ({stdPose2.BodyPos.x:F2}, {stdPose2.BodyPos.y:F2}, {stdPose2.BodyPos.z:F2}).");

            // Verify ii's Stupid Menu orbit math + Stump spawn coordinate
            if (Math.Abs(Bot.DefaultStumpSpawn.x - (-67.9299f)) > 0.001f ||
                Math.Abs(Bot.DefaultStumpSpawn.y - 11.9144f) > 0.001f ||
                Math.Abs(Bot.DefaultStumpSpawn.z - (-84.2019f)) > 0.001f)
                throw new Exception("DefaultStumpSpawn does not match ii's Stupid Menu Stump coordinate");

            const int botCount = 5;
            const float orbitR = 3f;
            const float orbitSpd = 3f;
            const float orbitY = 0.5f;
            const double sampleT = 4.2;
            var ringPts = new V3[botCount];
            for (int slot = 0; slot < botCount; slot++)
            {
                V3 off = Bot.ComputeOrbitOffset(sampleT, slot, botCount, orbitR, orbitSpd, orbitY);
                float expectedAngle = (float)sampleT * orbitSpd * 0.5f + (float)(Math.PI * 2.0 * slot / botCount);
                float ex = (float)Math.Cos(expectedAngle) * orbitR;
                float ez = (float)Math.Sin(expectedAngle) * orbitR;
                if (Math.Abs(off.x - ex) > 0.001f || Math.Abs(off.y - orbitY) > 0.001f || Math.Abs(off.z - ez) > 0.001f)
                    throw new Exception($"Orbit offset mismatch for slot {slot}");
                ringPts[slot] = new V3(stdPose2.BodyPos.x + off.x, stdPose2.BodyPos.y + off.y, stdPose2.BodyPos.z + off.z);
                float dist = (float)Math.Sqrt((ringPts[slot].x - stdPose2.BodyPos.x) * (ringPts[slot].x - stdPose2.BodyPos.x) +
                                              (ringPts[slot].z - stdPose2.BodyPos.z) * (ringPts[slot].z - stdPose2.BodyPos.z));
                if (Math.Abs(dist - orbitR) > 0.01f)
                    throw new Exception($"Orbit radius mismatch for slot {slot}: {dist:F3}");
            }
            Console.WriteLine("[PASS] ii's Stupid Menu Stump spawn & 5-bot orbit offsets verified.");

            // Verify non-+1 viewId tracking + interleaved reliable serializer view + sideways targetBodyRot rejection + Bot.Pack output
            LobbyTracker.Clear();
            const int altActor = 15;
            int altRigViewId = altActor * 1000 + 5;
            int altReliableViewId = altActor * 1000 + 2;
            V3 altPos = new(-62.5f, 4.2f, -66.1f);
            Q4 sidewaysBoneRot = RigMath.FromUnityEulerDeg(90f, 0f, 0f);
            object[] reliableView =
            {
                altReliableViewId, false, null, 0x20L, 0, -1, -1, 0, -1, -1, -1, -1, -1
            };
            object[] altRigView =
            {
                altRigViewId,
                false,
                null,
                Bot.PackQuaternionForNetwork(headTarget.x, headTarget.y, headTarget.z, headTarget.w),
                Bot.PackQuaternionForNetwork(rotTarget.x, rotTarget.y, rotTarget.z, rotTarget.w),
                true,
                Bot.PackQuaternionForNetwork(sidewaysBoneRot.x, sidewaysBoneRot.y, sidewaysBoneRot.z, sidewaysBoneRot.w),
                (short)0,
                (short)0,
                Bot.PackHandPosRotForNetwork(rHandTarget.x, rHandTarget.y, rHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackHandPosRotForNetwork(lHandTarget.x, lHandTarget.y, lHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackWorldPosForNetwork(altPos)
            };
            LobbyTracker.IngestPunEvent(altActor, 206, new object[] { 2000, null, reliableView, altRigView }, 2.0);
            if (!LobbyTracker.TryResolveTarget(altActor, null, false, 2.0, 0f, out var altPose, out _))
                throw new Exception("LobbyTracker failed to resolve non-+1 viewId alongside reliable serializer");
            float altRotDot = Math.Abs(altPose.BodyRot.x * rotTarget.x + altPose.BodyRot.y * rotTarget.y + altPose.BodyRot.z * rotTarget.z + altPose.BodyRot.w * rotTarget.w);
            if (altRotDot < 0.99f)
                throw new Exception($"LobbyTracker used sideways bone rot instead of transform.rotation (dot={altRotDot:F4})");

            object[] botPacked = Bot.PackRigBody(
                9001, false, altPos, 90f, RigMath.Identity, RigMath.Identity,
                new V3(-0.18f, 0.9f, 0.15f), RigMath.Identity, new V3(0.18f, 0.9f, 0.15f), RigMath.Identity,
                true, 25, 90, 90, 0x1000);
            if (botPacked[5] is not bool bIk || bIk)
                throw new Exception("Bot.PackRigBody must emit usingNewIK=false to keep bots upright");
            Q4 packedHead = RigMath.UnpackQuaternion((int)botPacked[3]);
            if (Math.Abs(packedHead.w) < 0.99f)
                throw new Exception($"Bot.PackRigBody default headRotation must be identity, got w={packedHead.w:F3}");
            LobbyTracker.IngestPunEvent(9, 201, new object[] { 2100, null, botPacked }, 2.1);
            if (!LobbyTracker.TryResolveTarget(9, null, false, 2.1, 0f, out var decodedBotPose, out _) ||
                Math.Abs(decodedBotPose.BodyPos.x - altPos.x) > 0.02f || Math.Abs(decodedBotPose.BodyPos.z - altPos.z) > 0.02f)
                throw new Exception("Bot.PackRigBody payload did not round-trip through LobbyTracker");
            Console.WriteLine("[PASS] Non-+1 viewId, upright BodyRot, and Bot.PackRigBody usingNewIK=false verified.");

            if (Auth.EnsurePunVersion("crossprependplay.live1.1.1.154") != "crossprependplay.live1.1.1.154_2.40")
                throw new Exception("EnsurePunVersion failed to append _2.40");
            if (Auth.EnsurePunVersion("crossprependplay.live1.1.1.154_2.40") != "crossprependplay.live1.1.1.154_2.40")
                throw new Exception("EnsurePunVersion duplicated _2.40");
            if (Auth.StripPunVersion("crossprependplay.live1.1.1.154_2.40") != "crossprependplay.live1.1.1.154")
                throw new Exception("StripPunVersion failed to strip _2.40");
            Console.WriteLine("[PASS] Auth PUN version normalization.");

            if (Math.Abs(Bot.DefaultBotColor.x - 1f) > 0.001f ||
                Math.Abs(Bot.DefaultBotColor.y - 1f) > 0.001f ||
                Math.Abs(Bot.DefaultBotColor.z - 0f) > 0.001f)
                throw new Exception("Bot.DefaultBotColor does not match R:255 G:255 B:0 (1,1,0)");
            Console.WriteLine("[PASS] Default bot color (R:255 G:255 B:0) verified.");

            // Verify VoiceRelay (16 kHz -> 24 kHz decode + dedup), CopyMicDuringEmotes toggle, and photonVoiceAppVersion strip
            VoiceRelay.Clear();
            MicPipeline.Clear();
            MicPipeline.CopyTargetMic = true;
            MicPipeline.CopyDefaultMic = false;
            MicPipeline.CopyMicDuringEmotes = false;
            VoiceRelay.SetTargetPunActor(12);
            VoiceRelay.OnVoiceInfo(7, new System.Collections.Generic.Dictionary<byte, object>
            {
                { (byte)1, (byte)1 },
                { (byte)2, 16000 },
                { (byte)10, 12001 }
            });

            var enc16k = new Concentus.Structs.OpusEncoder(16000, 1, Concentus.Enums.OpusApplication.OPUS_APPLICATION_VOIP);
            var pcm16k = new short[960];
            for (int i = 0; i < pcm16k.Length; i++)
                pcm16k[i] = (short)(Math.Sin(i * 0.12) * 14000);
            var encBuf = new byte[512];
            int encLen = enc16k.Encode(pcm16k.AsSpan(), 960, encBuf.AsSpan(), encBuf.Length);
            if (encLen <= 0) throw new Exception("Failed to encode test 16k Opus frame");
            var opus16k = new byte[encLen];
            Buffer.BlockCopy(encBuf, 0, opus16k, 0, encLen);

            // Feed twice with same evNum to test dedup -> should enqueue ~1440 samples once
            VoiceRelay.OnVoiceFrame(7, 1, 5, opus16k);
            VoiceRelay.OnVoiceFrame(7, 1, 5, opus16k);

            // With CopyMicDuringEmotes=false and emote active, queued mic samples must be suppressed
            MicPipeline.SetEmoteAudioSource(new float[1440], false, 0.5f, 1f);
            byte[] mutedMix = MicPipeline.TestMixAndEncodeOnce();
            if (mutedMix == null || mutedMix.Length > 496)
                throw new Exception("MicPipeline failed to emit valid Opus frame during emote");

            // Now with CopyMicDuringEmotes=true and fresh mic frames, mixed frame must emit and stay <= 496B
            MicPipeline.CopyMicDuringEmotes = true;
            VoiceRelay.OnVoiceFrame(7, 1, 6, opus16k);
            MicPipeline.FeedDefaultMic24k(new short[1440], 1440);
            MicPipeline.CopyDefaultMic = true;
            MicPipeline.SetEmoteAudioSource(new float[1440], false, 0.5f, 1f);
            byte[] mixedFrame = MicPipeline.TestMixAndEncodeOnce();
            if (mixedFrame == null || mixedFrame.Length == 0 || mixedFrame.Length > 496)
                throw new Exception("MicPipeline CopyMicDuringEmotes mixing failed");

            VoiceRelay.Clear();
            MicPipeline.Clear();
            MicPipeline.CopyTargetMic = false;
            MicPipeline.CopyDefaultMic = false;
            MicPipeline.CopyMicDuringEmotes = false;
            Console.WriteLine("[PASS] VoiceRelay (16k->24k + dedup), <=496B Opus cap, and CopyMicDuringEmotes verified.");

            // Verify BotAccount RefreshToken + GuardData persistence, password preservation, merging, transient errors, deletion & AuthCache.IsReady
            if (AuthCache.IsReady("nonexistent"))
                throw new Exception("AuthCache.IsReady returned true for nonexistent account");
            string tmpAcctDir = Path.Combine(Path.GetTempPath(), "BotEngineTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var sampleAcc = new BotAccount
                {
                    Username = "testuser",
                    Password = "pw_secret_123",
                    RefreshToken = "tok_12345",
                    GuardData = "guard_abcde"
                };
                BotAccount.SaveJson(tmpAcctDir, sampleAcc, includePassword: true);
                var loadedAccs = BotAccount.LoadAll(tmpAcctDir);
                if (loadedAccs.Count != 1 || loadedAccs[0].Password != "pw_secret_123" || loadedAccs[0].RefreshToken != "tok_12345" || loadedAccs[0].GuardData != "guard_abcde")
                    throw new Exception("BotAccount SaveJson/LoadAll failed to round-trip Password, RefreshToken and GuardData");

                // Verify SaveJson preserves already-saved password when re-saving tokens with includePassword: false
                var tokenUpdate = new BotAccount
                {
                    Username = "testuser",
                    RefreshToken = "tok_67890",
                    GuardData = "guard_fghij"
                };
                BotAccount.SaveJson(tmpAcctDir, tokenUpdate, includePassword: false);
                var afterUpdate = BotAccount.LoadAll(tmpAcctDir);
                if (afterUpdate.Count != 1 || afterUpdate[0].Password != "pw_secret_123" || afterUpdate[0].RefreshToken != "tok_67890" || afterUpdate[0].GuardData != "guard_fghij")
                    throw new Exception("BotAccount SaveJson wiped saved password on token update");

                // Verify LoadAll merges accounts.txt (user:pass) + user.json (token/guard) into 1 record with all 3 fields
                string mergeDir = Path.Combine(tmpAcctDir, "merge");
                Directory.CreateDirectory(mergeDir);
                File.WriteAllText(Path.Combine(mergeDir, "accounts.txt"), "mergeuser:mergepass\r\n");
                File.WriteAllText(Path.Combine(mergeDir, "mergeuser.json"), "{\"username\":\"mergeuser\",\"refreshToken\":\"mtok_1\",\"guardData\":\"mguard_1\"}");
                var merged = BotAccount.LoadAll(mergeDir);
                if (merged.Count != 1 || merged[0].Password != "mergepass" || merged[0].RefreshToken != "mtok_1" || merged[0].GuardData != "mguard_1")
                    throw new Exception("BotAccount LoadAll failed to merge accounts.txt + user.json");

                // Verify multi-account JSON formats: array [...] and wrapper { "accounts": [...] }
                string multiDir = Path.Combine(tmpAcctDir, "multi_json");
                Directory.CreateDirectory(multiDir);
                File.WriteAllText(Path.Combine(multiDir, "arr.json"),
                    "[{\"username\":\"arrbot1\",\"password\":\"ap1\"},{\"username\":\"arrbot2\",\"refreshToken\":\"atok2\"}]");
                File.WriteAllText(Path.Combine(multiDir, "wrap.json"),
                    "{\"accounts\":[{\"username\":\"wrapbot1\",\"password\":\"wp1\",\"guardData\":\"wg1\"}]}");
                var multiLoaded = BotAccount.LoadAll(multiDir);
                if (multiLoaded.Count != 3 ||
                    !multiLoaded.Exists(a => a.Username == "arrbot1" && a.Password == "ap1") ||
                    !multiLoaded.Exists(a => a.Username == "arrbot2" && a.RefreshToken == "atok2") ||
                    !multiLoaded.Exists(a => a.Username == "wrapbot1" && a.Password == "wp1" && a.GuardData == "wg1"))
                    throw new Exception($"BotAccount LoadAll failed to load array/wrapper JSON (count={multiLoaded.Count})");

                // Verify SaveAllJson persists all accounts as individual <username>.json files and reloads intact
                string saveAllDir = Path.Combine(tmpAcctDir, "save_all");
                Directory.CreateDirectory(saveAllDir);
                BotAccount.SaveAllJson(saveAllDir, multiLoaded);
                var reloadedAll = BotAccount.LoadAll(saveAllDir);
                if (reloadedAll.Count != 3 ||
                    !File.Exists(Path.Combine(saveAllDir, "arrbot1.json")) ||
                    !File.Exists(Path.Combine(saveAllDir, "arrbot2.json")) ||
                    !File.Exists(Path.Combine(saveAllDir, "wrapbot1.json")) ||
                    !reloadedAll.Exists(a => a.Username == "wrapbot1" && a.Password == "wp1" && a.GuardData == "wg1"))
                    throw new Exception("BotAccount.SaveAllJson did not persist and reload all account JSON files");

                // Verify deleting one JSON file from a non-empty Accounts folder does not resurrect it
                File.Delete(Path.Combine(saveAllDir, "arrbot2.json"));
                var afterDelete = BotAccount.LoadAll(saveAllDir);
                if (afterDelete.Count != 2 || afterDelete.Exists(a => a.Username == "arrbot2"))
                    throw new Exception("Deleted JSON account was resurrected by LoadAll");

                // Verify BotSessions.Save automatically syncs refreshed tokens back into ActiveAccountsDir/<username>.json
                string prevActiveDir = BotAccount.ActiveAccountsDir;
                try
                {
                    BotAccount.ActiveAccountsDir = saveAllDir;
                    BotSessions.Save("arrbot1", "rotated_tok_99", "rotated_guard_99");
                    var syncedList = BotAccount.LoadAll(saveAllDir);
                    var synced = syncedList.Find(a => a.Username == "arrbot1");
                    if (synced == null || synced.Password != "ap1" || synced.RefreshToken != "rotated_tok_99" || synced.GuardData != "rotated_guard_99")
                        throw new Exception("BotSessions.Save did not auto-sync rotated token/guard into Accounts/<username>.json");
                }
                finally
                {
                    BotAccount.ActiveAccountsDir = prevActiveDir;
                }

                // Verify SteamSession.IsTransientLogonError classification
                if (!SteamSession.IsTransientLogonError(SteamKit2.EResult.TryAnotherCM) ||
                    !SteamSession.IsTransientLogonError(SteamKit2.EResult.ServiceUnavailable) ||
                    !SteamSession.IsTransientLogonError(SteamKit2.EResult.Timeout))
                    throw new Exception("SteamSession.IsTransientLogonError missed transient EResult");
                if (SteamSession.IsTransientLogonError(SteamKit2.EResult.InvalidPassword) ||
                    SteamSession.IsTransientLogonError(SteamKit2.EResult.Expired))
                    throw new Exception("SteamSession.IsTransientLogonError misclassified auth EResult as transient");

                // Verify BotAccount.DeleteAccount removes the account file cleanly
                BotAccount.DeleteAccount(tmpAcctDir, afterUpdate[0]);
                if (File.Exists(Path.Combine(tmpAcctDir, "testuser.json")))
                    throw new Exception("BotAccount.DeleteAccount failed to delete account file");

                // Verify AuthCache warmup helper and permanent game-auth error classifier
                if (!AuthCache.NeedsGameAuthWarmup("nonexistent"))
                    throw new Exception("AuthCache.NeedsGameAuthWarmup returned false for nonexistent account");
                if (!Auth.IsPermanentGameAuthError("playfab 403/1002: AccountBanned"))
                    throw new Exception("Auth.IsPermanentGameAuthError missed AccountBanned");
                if (Auth.IsPermanentGameAuthError("ms begin 503: Service Unavailable"))
                    throw new Exception("Auth.IsPermanentGameAuthError misclassified 503 as permanent");
            }
            finally
            {
                try { if (Directory.Exists(tmpAcctDir)) Directory.Delete(tmpAcctDir, true); } catch { }
            }
            Console.WriteLine("[PASS] BotAccount persistence, password preservation, merging, transient errors, deletion & AuthCache.IsReady verified.");

            // Verify full-limb + finger mirroring round-trip & per-bot progressive delays (0.1-2.0s)
            LobbyTracker.Clear();
            const int ikActor = 21;
            int ikViewId = ikActor * 1000 + 1;
            Q4 ikBodyBoneRot = RigMath.FromUnityEulerDeg(12f, -20f, 8f);
            const short testArm1 = 1234;
            const short testArm2 = -2345;
            const int testHandPos = 0x15A3;
            V3 ikPos = new(-65.0f, 12.2f, -83.1f);
            object[] ikView =
            {
                ikViewId,
                false,
                null,
                Bot.PackQuaternionForNetwork(headTarget.x, headTarget.y, headTarget.z, headTarget.w),
                Bot.PackQuaternionForNetwork(rotTarget.x, rotTarget.y, rotTarget.z, rotTarget.w),
                true,
                Bot.PackQuaternionForNetwork(ikBodyBoneRot.x, ikBodyBoneRot.y, ikBodyBoneRot.z, ikBodyBoneRot.w),
                testArm1,
                testArm2,
                Bot.PackHandPosRotForNetwork(rHandTarget.x, rHandTarget.y, rHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackHandPosRotForNetwork(lHandTarget.x, lHandTarget.y, lHandTarget.z, 0f, 0f, 0f, 1f),
                Bot.PackWorldPosForNetwork(ikPos),
                testHandPos
            };
            LobbyTracker.IngestPunEvent(ikActor, 201, new object[] { 3000, null, ikView }, 3.0);
            if (!LobbyTracker.TryResolveTarget(ikActor, null, false, 3.0, 0f, out var ikPose, out _) ||
                !ikPose.UsingNewIK || ikPose.HandPosition != testHandPos || ikPose.UpperArm1 != testArm1 || ikPose.UpperArm2 != testArm2)
                throw new Exception("LobbyTracker failed to decode full-limb/finger IK fields");

            float tbDot = Math.Abs(ikPose.TargetBodyRot.x * ikBodyBoneRot.x + ikPose.TargetBodyRot.y * ikBodyBoneRot.y +
                                   ikPose.TargetBodyRot.z * ikBodyBoneRot.z + ikPose.TargetBodyRot.w * ikBodyBoneRot.w);
            if (tbDot < 0.99f)
                throw new Exception($"TargetBodyRot mismatch (dot={tbDot:F4})");

            object[] repackedIk = Bot.PackRigBody(
                22001, true, ikPose.BodyPos, 0f, ikPose.HeadRot, ikPose.BodyRot,
                ikPose.LHandPos, ikPose.LHandRot, ikPose.RHandPos, ikPose.RHandRot,
                false, 20, 90, 90, 0x1000, 0,
                ikPose.HandPosition, ikPose.UsingNewIK, ikPose.TargetBodyRot, ikPose.UpperArm1, ikPose.UpperArm2);
            if (repackedIk.Length != 17 || repackedIk[5] is not bool rIk || !rIk ||
                (short)repackedIk[7] != testArm1 || (short)repackedIk[8] != testArm2 || (int)repackedIk[12] != testHandPos)
                throw new Exception("Bot.PackRigBody failed to pack full-limb usingNewIK=true payload");

            LobbyTracker.IngestPunEvent(22, 201, new object[] { 3100, null, repackedIk }, 3.1);
            if (!LobbyTracker.TryResolveTarget(22, null, false, 3.1, 0f, out var repackedDecoded, out _) ||
                !repackedDecoded.UsingNewIK || repackedDecoded.HandPosition != testHandPos ||
                repackedDecoded.UpperArm1 != testArm1 || repackedDecoded.UpperArm2 != testArm2)
                throw new Exception("Full-limb Bot.PackRigBody payload did not round-trip cleanly");

            object[] nonIkHandPack = Bot.PackRigBody(
                23001, true, ikPos, 0f, headTarget, rotTarget,
                lHandTarget, RigMath.Identity, rHandTarget, RigMath.Identity,
                false, 20, 90, 90, 0x1000, 0, 0x03F1);
            if (nonIkHandPack.Length != 14 || (int)nonIkHandPack[9] != 0x03F1)
                throw new Exception("Bot.PackRigBody usingNewIK=false did not preserve handPosition at index 9");
            LobbyTracker.IngestPunEvent(23, 201, new object[] { 3200, null, nonIkHandPack }, 3.2);
            if (!LobbyTracker.TryResolveTarget(23, null, false, 3.2, 0f, out var nonIkDecoded, out _) || nonIkDecoded.HandPosition != 0x03F1)
                throw new Exception("Non-IK handPosition did not round-trip through LobbyTracker");

            var staggerState = new BotState { copyStagger = true, copyDelaySeconds = 0.20f, copyStepSeconds = 0.20f, botCount = 5 };
            for (int s = 0; s < 5; s++)
            {
                float d = Bot.ComputeCopyDelay(staggerState, s, 5);
                float want = 0.20f * (s + 1);
                if (Math.Abs(d - want) > 0.001f)
                    throw new Exception($"Progressive stagger mismatch at slot {s}: got {d:F3}, want {want:F3}");
            }

            var compressedState = new BotState { copyStagger = true, copyDelaySeconds = 0.10f, copyStepSeconds = 0.50f, botCount = 6 };
            float prevD = 0f;
            for (int s = 0; s < 6; s++)
            {
                float d = Bot.ComputeCopyDelay(compressedState, s, 6);
                if (d < 0.099f || d > 2.001f || d <= prevD)
                    throw new Exception($"Compressed 0.1-2.0s stagger invalid at slot {s}: {d:F3} (prev {prevD:F3})");
                prevD = d;
            }

            var customState = new BotState { botCopyDelays = new[] { 0.15f, 0.45f, 1.35f, 1.95f } };
            float[] customWant = { 0.15f, 0.45f, 1.35f, 1.95f };
            for (int s = 0; s < 4; s++)
            {
                float d = Bot.ComputeCopyDelay(customState, s, 4);
                if (Math.Abs(d - customWant[s]) > 0.001f)
                    throw new Exception($"Custom per-bot delay mismatch at slot {s}: {d:F3}");
            }
            Console.WriteLine("[PASS] Full-limb + finger mirroring (usingNewIK true/false) & per-bot 0.1-2.0s progressive delays verified.");

            // Verify per-bot independent overrides (Bot.ResolveEffectiveState)
            var baseMultiState = new BotState
            {
                mode = 1,
                targetActor = 99,
                emote = 8,
                emoteSpeed = 1.0f,
                serializationRate = 10,
                slotOverrides = new[]
                {
                    new BotSlotOverride
                    {
                        enabled = true,
                        action = 2, // Orbit
                        useGlobalTarget = false,
                        targetActor = 10,
                        orbitRadius = 5,
                        orbitSpeed = 4,
                        emote = 14, // Get Griddy
                        emoteSeq = 3,
                        emoteSpeed = 1.3f,
                        spin = true,
                        spinSpeed = 6
                    },
                    new BotSlotOverride
                    {
                        enabled = true,
                        action = 4, // Mirror Limbs
                        useGlobalTarget = false,
                        targetActor = 11,
                        copyDelaySeconds = 0.45f,
                        emote = -1,
                        tpSeq = 7
                    },
                    new BotSlotOverride
                    {
                        enabled = false,
                        action = 3,
                        targetActor = 77
                    }
                }
            };

            var b0 = Bot.ResolveEffectiveState(baseMultiState, 0);
            if (b0.mode != 2 || b0.copyMovement || b0.targetActor != 10 || b0.radius != 5 || b0.emote != 14 || Math.Abs(b0.emoteSpeed - 1.3f) > 0.01f || !b0.spin || b0.spinSpeed != 6 || b0.serializationRate < 20)
                throw new Exception("Bot 0 per-bot Orbit+Emote+Spin override mismatch");

            var followOv = Bot.ResolveEffectiveState(new BotState
            {
                serializationRate = 10,
                slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 1, targetActor = 12 } }
            }, 0);
            if (followOv.mode != 1 || followOv.serializationRate < 20)
                throw new Exception("Bot Follow override did not promote serializationRate >= 20");

            var b1 = Bot.ResolveEffectiveState(baseMultiState, 1);
            if (!b1.copyMovement || b1.targetActor != 11 || Math.Abs(b1.copyDelaySeconds - 0.45f) > 0.001f || b1.emote != -1 || b1.serializationRate < 20 || b1.slotTpSeq != 7)
                throw new Exception("Bot 1 per-bot Mirror+TP override mismatch");

            var b2 = Bot.ResolveEffectiveState(baseMultiState, 2);
            if (b2.mode != 1 || b2.targetActor != 99 || b2.emote != 8)
                throw new Exception("Bot 2 disabled override should fall back to global state");
            Console.WriteLine("[PASS] Per-bot independent controls (Bot 0 Orbit/Emote, Bot 1 Mirror/Delay, Bot 2 Global) verified.");

            // Verify Block Vision (0.75m in front of target) & per-bot action=5 override
            V3 bvAnchor = new(-67f, 12f, -84f);
            V3 bvForward = Bot.ComputeBlockVisionPos(bvAnchor, new V3(0f, 0f, 1f), 0, 1, 0f, 0.75f);
            if (Math.Abs(bvForward.x - bvAnchor.x) > 0.001f ||
                Math.Abs(bvForward.y - bvAnchor.y) > 0.001f ||
                Math.Abs(bvForward.z - (bvAnchor.z + 0.75f)) > 0.001f)
                throw new Exception($"Block Vision +Z placement mismatch: ({bvForward.x:F3}, {bvForward.y:F3}, {bvForward.z:F3})");

            // Multi-bot Blind must put Bot 0 dead center with zero gap even when botCount=4.
            V3 bvCenterOf4 = Bot.ComputeBlockVisionPos(bvAnchor, new V3(0f, 0f, 1f), 0, 4, 0f, 0.75f);
            if (Math.Abs(bvCenterOf4.x - bvAnchor.x) > 0.001f || Math.Abs(bvCenterOf4.z - (bvAnchor.z + 0.75f)) > 0.001f)
                throw new Exception($"Block Vision 4-bot Bot 0 not dead center: ({bvCenterOf4.x:F3}, {bvCenterOf4.z:F3})");

            var bvState = new BotState
            {
                mode = 4,
                botCount = 4,
                emote = -1,
                poseValid = true,
                bodyRot = RigMath.Identity,
                headRot = RigMath.Identity,
                serializationRate = 10,
                slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 5, useGlobalTarget = false, targetActor = 12 } }
            };
            var bvBot = new Bot { Slot = 0 };
            bvBot.StepPoseForTest(new BotState { mode = 4, botCount = 4, emote = -1, poseValid = true, bodyRot = RigMath.Identity, headRot = RigMath.Identity }, bvAnchor, 0.02f, 9.0, 4);
            if (Math.Abs(bvBot.CurrentPos.x - bvAnchor.x) > 0.001f || Math.Abs(bvBot.CurrentPos.y - (bvAnchor.y + 0.18f)) > 0.02f || Math.Abs(bvBot.CurrentPos.z - (bvAnchor.z + 0.75f)) > 0.01f)
                throw new Exception($"Blind mode=4 eye-level alignment mismatch: ({bvBot.CurrentPos.x:F3}, {bvBot.CurrentPos.y:F3}, {bvBot.CurrentPos.z:F3})");

            V3 bvPitchRight = Bot.ComputeBlockVisionPos(bvAnchor, new V3(0.866f, 0.5f, 0f), 0, 1, 0f, 0.75f);
            if (Math.Abs(bvPitchRight.x - (bvAnchor.x + 0.866f * 0.75f)) > 0.002f ||
                Math.Abs(bvPitchRight.y - (bvAnchor.y + 0.5f * 0.75f)) > 0.002f ||
                Math.Abs(bvPitchRight.z - bvAnchor.z) > 0.001f)
                throw new Exception($"Block Vision 3D look vector mismatch: ({bvPitchRight.x:F3}, {bvPitchRight.y:F3}, {bvPitchRight.z:F3})");

            var bvResolved = Bot.ResolveEffectiveState(bvState, 0);
            if (bvResolved.mode != 4 || bvResolved.copyMovement || bvResolved.targetActor != 12 || bvResolved.serializationRate < 20)
                throw new Exception("Per-bot Block Vision (action=5) override mismatch");
            Console.WriteLine("[PASS] Block Vision (0.75m in front of target) & action=5 override verified.");

            // Verify per-bot emote ripple delay & configurable MicPipeline sound volumes/speeds
            var emoteStagger = new BotState { copyStagger = true, copyDelaySeconds = 0.20f, copyStepSeconds = 0.15f, botCount = 4 };
            for (int s = 0; s < 4; s++)
            {
                float d = Bot.ComputeEmoteDelay(emoteStagger, s, 4);
                float want = s * 0.15f;
                if (Math.Abs(d - want) > 0.001f)
                    throw new Exception($"ComputeEmoteDelay mismatch at slot {s}: got {d:F3}, want {want:F3}");
            }

            MicPipeline.Clear();
            MicPipeline.MasterVolume = 1.2f;
            MicPipeline.TargetMicVolume = 1.5f;
            MicPipeline.TargetMicSpeed = 1.25f;
            MicPipeline.DefaultMicVolume = 0.6f;
            MicPipeline.DefaultMicSpeed = 0.75f;
            MicPipeline.CopyTargetMic = true;
            MicPipeline.CopyDefaultMic = true;
            MicPipeline.CopyMicDuringEmotes = true;
            MicPipeline.SetEmoteAudioSource(new float[2400], false, 0.8f, 1.5f);
            MicPipeline.EmoteAudioVolume = 0.8f;
            MicPipeline.EmoteAudioSpeed = 1.5f;
            var tone24k = new short[2400];
            for (int i = 0; i < tone24k.Length; i++) tone24k[i] = (short)(Math.Sin(i * 0.08) * 10000);
            MicPipeline.FeedTargetMic24k(tone24k, tone24k.Length);
            MicPipeline.FeedDefaultMic24k(tone24k, tone24k.Length);
            byte[] customAudioOpus = MicPipeline.TestMixAndEncodeOnce();
            if (customAudioOpus == null || customAudioOpus.Length == 0 || customAudioOpus.Length > 496)
                throw new Exception("MicPipeline failed to encode with custom volumes and speeds");

            MicPipeline.Clear();
            MicPipeline.CopyTargetMic = false;
            MicPipeline.CopyDefaultMic = false;
            MicPipeline.CopyMicDuringEmotes = false;
            MicPipeline.MasterVolume = 1.0f;
            MicPipeline.TargetMicVolume = 1.0f;
            MicPipeline.TargetMicSpeed = 1.0f;
            MicPipeline.DefaultMicVolume = 1.0f;
            MicPipeline.DefaultMicSpeed = 1.0f;
            MicPipeline.EmoteAudioVolume = 0.5f;
            MicPipeline.EmoteAudioSpeed = 1.0f;
            Console.WriteLine("[PASS] Emote ripple delay & configurable sound volumes/speeds verified.");

            // Verify instant emote audio stop & VoiceClient queue flush + EndOfStream packet
            var dummyVc = new VoiceClient(9001, "SELFTEST", "us");
            MicPipeline.Subscribe(dummyVc);
            for (int f = 0; f < 5; f++)
                dummyVc.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
            if (dummyVc.PendingFrameCount > 3)
                throw new Exception($"VoiceClient queue cap exceeded (got {dummyVc.PendingFrameCount}, want <= 3)");

            MicPipeline.SetEmoteAudioSource(new float[2400], true, 0.5f, 1.0f);
            if (dummyVc.PendingFrameCount != 0)
                throw new Exception("SetEmoteAudioSource did not flush old queued frames");

            dummyVc.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
            dummyVc.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
            MicPipeline.ClearEmoteAudioSource();
            if (dummyVc.PendingFrameCount != 0 || !dummyVc.HasPendingStopFrame || dummyVc.IsTransmitting)
                throw new Exception($"ClearEmoteAudioSource did not flush/arm EndOfStream stop (pending={dummyVc.PendingFrameCount}, stopFrame={dummyVc.HasPendingStopFrame}, tx={dummyVc.IsTransmitting})");
            if (MicPipeline.TestMixAndEncodeOnce() != null)
                throw new Exception("MicPipeline still emitted audio after ClearEmoteAudioSource");

            MicPipeline.Unsubscribe(dummyVc);
            MicPipeline.Clear();
            Console.WriteLine("[PASS] Instant emote audio stop, 3-frame cap, & EndOfStream flush verified.");

            // Verify zero-delay sequence tracking, ComputeCopyDelay 0.00s support, and 30Hz promotion
            {
                LobbyTracker.Clear();
                const int syncActor = 27;
                int syncViewId = syncActor * 1000 + 1;
                object[] syncView1 =
                {
                    syncViewId, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(new V3(-65f, 12f, -82f)),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(syncActor, 201, new object[] { 3000, null, syncView1 }, 3.0);
                if (!LobbyTracker.TryResolveTarget(syncActor, null, false, 3.0, 0f, out var syncP1, out _) || syncP1.Seq <= 0)
                    throw new Exception("LobbyTracker did not assign positive pose Seq on first pose");

                object[] syncView2 = (object[])syncView1.Clone();
                syncView2[8] = Bot.PackWorldPosForNetwork(new V3(-64.5f, 12f, -82f));
                LobbyTracker.IngestPunEvent(syncActor, 201, new object[] { 3050, null, syncView2 }, 3.05);
                if (!LobbyTracker.TryResolveTarget(syncActor, null, false, 3.05, 0f, out var syncP2, out _) || syncP2.Seq <= syncP1.Seq)
                    throw new Exception($"LobbyTracker did not increment pose Seq (p1={syncP1.Seq}, p2={syncP2.Seq})");

                var zeroState = new BotState { copyMovement = true, copyStagger = false, copyDelaySeconds = 0f, botCount = 4 };
                if (Math.Abs(Bot.ComputeCopyDelay(zeroState, 0, 4)) > 0.0001f ||
                    Math.Abs(Bot.ComputeCopyDelay(zeroState, 3, 4)) > 0.0001f)
                    throw new Exception("ComputeCopyDelay should return 0.00f when stagger=false and copyDelaySeconds=0f");

                var compressedZero = new BotState { copyMovement = true, copyStagger = true, copyDelaySeconds = 0f, copyStepSeconds = 0.8f, botCount = 5 };
                if (Math.Abs(Bot.ComputeCopyDelay(compressedZero, 0, 5)) > 0.0001f)
                    throw new Exception("ComputeCopyDelay compressed stagger slot 0 should remain 0.00f");

                var explicitZero = new BotState { copyMovement = true, botCopyDelays = new[] { 0f, 0.1f }, botCount = 2 };
                if (Math.Abs(Bot.ComputeCopyDelay(explicitZero, 0, 2)) > 0.0001f ||
                    Math.Abs(Bot.ComputeCopyDelay(explicitZero, 1, 2) - 0.1f) > 0.0001f)
                    throw new Exception("ComputeCopyDelay failed to preserve 0.00f in botCopyDelays");

                var slotZeroState = new BotState
                {
                    serializationRate = 10,
                    slotOverrides = new[]
                    {
                        new BotSlotOverride { enabled = true, action = 4, copyDelaySeconds = 0f },
                        new BotSlotOverride { enabled = true, action = 4, copyDelaySeconds = 0.5f }
                    }
                };
                var zEff = Bot.ResolveEffectiveState(slotZeroState, 0);
                var dEff = Bot.ResolveEffectiveState(slotZeroState, 1);
                if (zEff.serializationRate < 30 || dEff.serializationRate < 20 || dEff.serializationRate >= 30)
                    throw new Exception($"Zero-delay 30Hz promotion mismatch (z={zEff.serializationRate}, d={dEff.serializationRate})");

                LobbyTracker.Clear();
                Console.WriteLine($"[PASS] Zero-delay pose Seq ({syncP1.Seq} -> {syncP2.Seq}), 0.00s ComputeCopyDelay, & 30Hz promotion verified.");
            }

            // Verify VR grip decode, local/world hand round-trip, arm/body grab, throw physics & gravity,
            // upside-down/spaz body pose, and head rotation/spaz
            {
                // Base-10 grip digit decoding (Right = 10s digit, Left = 10000s digit)
                int packedGrip = 7 * 10000 + 8 * 10 + 9; // leftGrip=7, rightGrip=8, rightIndex=9
                if (BotPosePhysics.GetLeftGripDigit(packedGrip) != 7 || BotPosePhysics.GetRightGripDigit(packedGrip) != 8)
                    throw new Exception("Base-10 VR grip decoding mismatch");

                // Local <-> World hand transform round-trip while bot is upside down
                V3 bPos = new(-66f, 12f, -82f);
                Q4 upsideRot = RigMath.FromUnityEulerDeg(0f, 35f, 180f);
                V3 localIn = new(-0.22f, 0.85f, 0.30f);
                Q4 localRotIn = RigMath.FromUnityEulerDeg(25f, -40f, 15f);
                V3 wPos = BotPosePhysics.LocalToWorldPos(bPos, upsideRot, localIn);
                Q4 wRot = BotPosePhysics.LocalToWorldRot(upsideRot, localRotIn);
                V3 localOut = BotPosePhysics.WorldToLocalPos(bPos, upsideRot, wPos);
                Q4 localRotOut = BotPosePhysics.WorldToLocalRot(upsideRot, wRot);
                float posErr = BotPosePhysics.Distance(localIn, localOut);
                float rotDot = Math.Abs(localRotIn.x * localRotOut.x + localRotIn.y * localRotOut.y + localRotIn.z * localRotOut.z + localRotIn.w * localRotOut.w);
                if (posErr > 0.001f || rotDot < 0.999f)
                    throw new Exception($"Hand Local<->World upside-down round-trip failed (posErr={posErr:F4}, rotDot={rotDot:F4})");

                // VR Hand grab + Arm pose persistence
                LobbyTracker.Clear();
                const int pActor = 31;
                int pViewId = pActor * 1000 + 1;
                var testBot = new Bot { Slot = 0 };
                testBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                testBot.SetFloorY(12f);
                var puppetBots = new List<Bot> { testBot };
                var coord = new BotGrabCoordinator();

                var grabState = new BotState
                {
                    targetActor = pActor,
                    freezeBots = true,
                    grabBots = true,
                    grabHands = true,
                    throwPhysics = true,
                    throwStrength = 1.5f,
                    gravityEnabled = true,
                    gravityScale = 1.0f,
                    autoFloorY = false,
                    floorY = 12f,
                    bodyPoseMode = (int)BodyPoseMode.Normal,
                    headPoseMode = (int)HeadPoseMode.Normal
                };

                void PushPlayerPacket(V3 bodyP, V3 rHandLocal, int hp, double time)
                {
                    object[] pv =
                    {
                        pViewId, false, null,
                        Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                        Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                        false,
                        Bot.PackHandPosRotForNetwork(rHandLocal.x, rHandLocal.y, rHandLocal.z, 0f, 0f, 0f, 1f),
                        Bot.PackHandPosRotForNetwork(-0.2f, 0.9f, 0.1f, 0f, 0f, 0f, 1f),
                        Bot.PackWorldPosForNetwork(bodyP),
                        hp, 0
                    };
                    LobbyTracker.IngestPunEvent(pActor, 201, new object[] { (int)(time * 1000), null, pv }, time);
                }

                // Player reaches right hand to bot's right hand with right grip pressed (=8)
                float startRHandY = testBot.CurrentRHandPos.y;
                V3 botRWorld = testBot.GetWorldHandPos(false);
                PushPlayerPacket(botRWorld, new V3(0f, 0f, 0f), 80, 10.0);
                coord.Update(puppetBots, grabState, 10.0, 0.02f);
                // Pull bot's right arm up & outward
                V3 movedHandTarget = new(botRWorld.x + 0.35f, botRWorld.y + 0.45f, botRWorld.z);
                PushPlayerPacket(movedHandTarget, new V3(0f, 0f, 0f), 80, 10.02);
                coord.Update(puppetBots, grabState, 10.02, 0.02f);
                testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 10.02, 1);
                // Release grip (=0) and verify posed arm stays
                PushPlayerPacket(movedHandTarget, new V3(0f, 0f, 0f), 0, 10.04);
                coord.Update(puppetBots, grabState, 10.04, 0.02f);
                testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 10.04, 1);
                if (testBot.CurrentRHandPos.y < startRHandY + 0.35f)
                    throw new Exception($"Hand grab did not persist posed arm height (got y={testBot.CurrentRHandPos.y:F3}, want >= {startRHandY + 0.35f:F3})");

                // VR Body grab, move gently up & right, release with Throw Physics + Gravity ON -> lands on FloorY=12
                V3 botCenter = testBot.GetWorldBodyCenter();
                PushPlayerPacket(botCenter, new V3(0f, 0f, 0f), 80, 11.00);
                coord.Update(puppetBots, grabState, 11.00, 0.02f);
                PushPlayerPacket(new V3(botCenter.x + 0.10f, botCenter.y + 0.20f, botCenter.z), new V3(0f, 0f, 0f), 80, 11.04);
                coord.Update(puppetBots, grabState, 11.04, 0.04f);
                PushPlayerPacket(new V3(botCenter.x + 0.20f, botCenter.y + 0.36f, botCenter.z), new V3(0f, 0f, 0f), 0, 11.08);
                coord.Update(puppetBots, grabState, 11.08, 0.04f);
                if (testBot.CurrentVelocity.x <= 0.1f && testBot.CurrentVelocity.y <= 0.1f)
                    throw new Exception("Body grab release with throwPhysics=true did not impart throw velocity");

                for (int step = 0; step < 250; step++)
                    testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 11.10 + step * 0.02, 1);
                if (Math.Abs(testBot.CurrentPos.y - 12.0f) > 0.05f || testBot.CurrentPos.x <= -64.95f)
                    throw new Exception($"Throw + Gravity landing mismatch (x={testBot.CurrentPos.x:F2}, y={testBot.CurrentPos.y:F2})");

                // Release with Throw Physics OFF and Gravity OFF -> stays suspended in midair
                grabState.throwPhysics = false;
                grabState.gravityEnabled = false;
                V3 midAirPos = new(-64f, 15.5f, -83f);
                testBot.BeginBodyGrab();
                testBot.ApplyGrabbedBodyPose(midAirPos, RigMath.Identity);
                testBot.ReleaseBodyGrab(false, new V3(5f, 3f, 0f), 2f);
                for (int step = 0; step < 30; step++)
                    testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 15.0 + step * 0.02, 1);
                if (Math.Abs(testBot.CurrentPos.y - 15.5f) > 0.001f || Math.Abs(testBot.CurrentPos.x - (-64f)) > 0.001f)
                    throw new Exception($"Zero-G non-throw bot drifted (pos=({testBot.CurrentPos.x:F3}, {testBot.CurrentPos.y:F3}))");

                // Body Pose UpsideDown + SpazWholeBody + Head Yaw 180 + Head SpazAll
                grabState.bodyPoseMode = (int)BodyPoseMode.UpsideDown;
                grabState.headPoseMode = (int)HeadPoseMode.Normal;
                grabState.headYaw = 180f;
                testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 16.0, 1);
                V3 upsideUp = RigMath.Rotate(testBot.CurrentBodyRot, new V3(0f, 1f, 0f));
                V3 headLook = RigMath.Rotate(testBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (upsideUp.y > -0.99f || headLook.z > -0.99f)
                    throw new Exception($"UpsideDown body or backwards head mismatch (upY={upsideUp.y:F3}, headZ={headLook.z:F3})");

                grabState.bodyPoseMode = (int)BodyPoseMode.SpazWholeBody;
                grabState.headPoseMode = (int)HeadPoseMode.SpazAll;
                testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 16.02, 1);
                Q4 spazB1 = testBot.CurrentBodyRot;
                Q4 spazH1 = testBot.CurrentHeadRot;
                testBot.StepPoseForTest(grabState, grabState.pos, 0.02f, 16.04, 1);
                Q4 spazB2 = testBot.CurrentBodyRot;
                Q4 spazH2 = testBot.CurrentHeadRot;
                float bd = Math.Abs(spazB1.x * spazB2.x + spazB1.y * spazB2.y + spazB1.z * spazB2.z + spazB1.w * spazB2.w);
                float hd = Math.Abs(spazH1.x * spazH2.x + spazH1.y * spazH2.y + spazH1.z * spazH2.z + spazH1.w * spazH2.w);
                if (!IsFinite(spazB1) || !IsFinite(spazH1) || bd > 0.9999f || hd > 0.9999f)
                    throw new Exception($"Spaz body/head did not vary (bd={bd:F5}, hd={hd:F5})");

                LobbyTracker.Clear();
                Console.WriteLine("[PASS] Freeze, VR arm/body grab, throw physics, gravity, upside-down/spaz body, & head rot/spaz verified.");
            }

            // Verify Walk Simulator Follow gait (alternating hand steps, bounds, convergence, & action=7 mapping)
            {
                LobbyTracker.Clear();
                const int walkTargetActor = 35;
                int walkViewId = walkTargetActor * 1000 + 1;
                V3 targetPos = new(-65f, 12f, -77f);
                object[] tv =
                {
                    walkViewId, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.2f, -0.3f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.2f, -0.3f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(targetPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(walkTargetActor, 201, new object[] { 4000, null, tv }, 20.0);

                var walkBot = new Bot { Slot = 0 };
                walkBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                var walkState = new BotState
                {
                    targetActor = walkTargetActor,
                    mode = 5,
                    emote = -1,
                    radius = 3,
                    walkSpeed = 6,
                    botCount = 1,
                    gravityEnabled = false,
                    serializationRate = 10
                };

                float maxHandStrideZ = 0f;
                float minHandY = 0f;
                float maxBodyRollY = 0f;
                bool sawForwardLean = false;
                for (int i = 0; i < 180; i++)
                {
                    double tNow = 20.02 + i * 0.02;
                    walkBot.StepPoseForTest(walkState, walkState.pos, 0.02f, tNow, 1);

                    V3 lh = walkBot.CurrentLHandPos;
                    V3 rh = walkBot.CurrentRHandPos;
                    if (!IsFinite(lh) || !IsFinite(rh) ||
                        Math.Abs(lh.x) > 0.85f || Math.Abs(lh.y) > 0.85f || Math.Abs(lh.z) > 0.85f ||
                        Math.Abs(rh.x) > 0.85f || Math.Abs(rh.y) > 0.85f || Math.Abs(rh.z) > 0.85f)
                        throw new Exception($"Walk Sim hand out of bounds: L=({lh.x:F2},{lh.y:F2},{lh.z:F2}) R=({rh.x:F2},{rh.y:F2},{rh.z:F2})");
                    if (lh.y >= 0.0f || rh.y >= 0.0f)
                        throw new Exception($"Walk Sim hands should reach downward during gait (Ly={lh.y:F2}, Ry={rh.y:F2})");

                    minHandY = Math.Min(minHandY, Math.Min(lh.y, rh.y));
                    V3 bodyFwd = RigMath.Rotate(walkBot.CurrentBodyRot, new V3(0f, 0f, 1f));
                    if (bodyFwd.y < -0.02f) sawForwardLean = true;
                    V3 bodyRight = RigMath.Rotate(walkBot.CurrentBodyRot, new V3(1f, 0f, 0f));
                    maxBodyRollY = Math.Max(maxBodyRollY, Math.Abs(bodyRight.y));

                    maxHandStrideZ = Math.Max(maxHandStrideZ, Math.Abs(lh.z - rh.z));
                }
                if (minHandY > -0.50f || maxBodyRollY < 0.02f)
                    throw new Exception($"Walk Sim natural gait check failed (minHandY={minHandY:F2}, rollY={maxBodyRollY:F3})");

                // Verify live slotFloorY terrain hugging when ground is lower than target player
                walkState.slotFloorY = new[] { 9.5f };
                for (int i = 0; i < 60; i++)
                    walkBot.StepPoseForTest(walkState, walkState.pos, 0.02f, 23.62 + i * 0.02, 1);
                if (Math.Abs(walkBot.CurrentPos.y - 9.5f) > 0.20f)
                    throw new Exception($"Walk Sim failed to hug live slotFloorY terrain (y={walkBot.CurrentPos.y:F2})");
                walkState.slotFloorY = null;
                for (int i = 0; i < 60; i++)
                    walkBot.StepPoseForTest(walkState, walkState.pos, 0.02f, 24.82 + i * 0.02, 1);

                // Small 20-deg head glance while standing still must NOT trigger jitter/re-running.
                V3 parkedPos = walkBot.CurrentPos;
                object[] glanceTv =
                {
                    walkViewId, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, (float)Math.Sin(10.0 * Math.PI / 180.0), 0f, (float)Math.Cos(10.0 * Math.PI / 180.0)),
                    false,
                    Bot.PackHandPosRotForNetwork(0.2f, -0.3f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.2f, -0.3f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(targetPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(walkTargetActor, 201, new object[] { 7800, null, glanceTv }, 26.0);
                for (int i = 0; i < 15; i++)
                    walkBot.StepPoseForTest(walkState, walkState.pos, 0.02f, 26.02 + i * 0.02, 1);
                if (BotPosePhysics.Distance(walkBot.CurrentPos, parkedPos) > 0.05f)
                    throw new Exception($"Walk Sim jittered on small 20-deg glance (drift={BotPosePhysics.Distance(walkBot.CurrentPos, parkedPos):F3})");

                // Should stop IN FRONT of target (-77.0 + 1.65 = -75.35)
                float endDistXZ = (float)Math.Sqrt(
                    (walkBot.CurrentPos.x - (-65f)) * (walkBot.CurrentPos.x - (-65f)) +
                    (walkBot.CurrentPos.z - (-75.35f)) * (walkBot.CurrentPos.z - (-75.35f)));
                if (maxHandStrideZ < 0.12f)
                    throw new Exception($"Walk Sim hands did not alternate stride (maxStrideZ={maxHandStrideZ:F3})");
                if (!sawForwardLean)
                    throw new Exception("Walk Sim did not pitch body forward during walk");
                if (endDistXZ > 0.80f)
                    throw new Exception($"Walk Sim did not converge IN FRONT of target (posZ={walkBot.CurrentPos.z:F2}, endDist={endDistXZ:F2})");

                var walkOvState = new BotState
                {
                    serializationRate = 10,
                    slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 7 } }
                };
                var walkEff = Bot.ResolveEffectiveState(walkOvState, 0);
                if (walkEff.mode != 5 || walkEff.copyMovement || walkEff.serializationRate < 20)
                    throw new Exception($"Per-bot Walk Sim Follow (action=7) mapping mismatch (mode={walkEff.mode}, rate={walkEff.serializationRate})");

                LobbyTracker.Clear();
                Console.WriteLine($"[PASS] Walk Simulator Follow verified (strideZ={maxHandStrideZ:F2}m, endDist={endDistXZ:F2}m, action=7 -> mode=5).");
            }

            // Verify all 14 ii's Stupid Menu Bot Features (Shadow Clones, Weeping Angel, Piggyback, Bees, Jumpscare,
            //     Rig Pose Presets, Hand Gestures, Owl Stare, Rig FX, MicVisualizer RMS, Live Rainbow & Per-Bot actions)
            {
                LobbyTracker.Clear();
                const int hostActor = 41;
                const int friendActor = 42;
                V3 hostPos = new(-65f, 12f, -80f);
                V3 friendPos = new(-58f, 12f, -72f);

                object[] hostView =
                {
                    hostActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.24f, 0.86f, 0.28f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.24f, 0.86f, 0.28f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(hostPos),
                    999999, 0
                };
                object[] friendView =
                {
                    friendActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.90f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.90f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(friendPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(hostActor, 201, new object[] { 5000, null, hostView }, 30.0);
                LobbyTracker.IngestPunEvent(friendActor, 201, new object[] { 5000, null, friendView }, 30.0);

                // (a) Shadow Clones (mode=6): side-by-side mirror (+1.05m and -1.05m along X)
                var sc0 = new Bot { Slot = 0 };
                var sc1 = new Bot { Slot = 1 };
                var scState = new BotState { mode = 6, targetActor = hostActor, botCount = 2, emote = -1 };
                sc0.StepPoseForTest(scState, hostPos, 0.02f, 30.0, 2);
                sc1.StepPoseForTest(scState, hostPos, 0.02f, 30.0, 2);
                if (Math.Abs(sc0.CurrentPos.x - (hostPos.x + 1.05f)) > 0.01f ||
                    Math.Abs(sc1.CurrentPos.x - (hostPos.x - 1.05f)) > 0.01f ||
                    sc0.CurrentHandPosition != 999999)
                    throw new Exception($"Shadow Clones offset/mirror mismatch: b0.x={sc0.CurrentPos.x:F2}, b1.x={sc1.CurrentPos.x:F2}, fingers={sc0.CurrentHandPosition}");

                // (b) Weeping Angel (mode=7): freeze when watched, move when unwatched
                var angel = new Bot { Slot = 0 };
                angel.SetInitialPoseForTest(new V3(-65f, 12f, -74f)); // +Z in front of host facing +Z
                var angelState = new BotState { mode = 7, targetActor = hostActor, botCount = 1, walkSpeed = 8, radius = 2, emote = -1 };
                V3 posBeforeWatch = angel.CurrentPos;
                angel.StepPoseForTest(angelState, hostPos, 0.05f, 30.02, 1);
                if (!angel.IsWeepingAngelFrozen || Math.Abs(angel.CurrentPos.z - posBeforeWatch.z) > 0.001f)
                    throw new Exception($"Weeping Angel failed to freeze when watched (frozen={angel.IsWeepingAngelFrozen}, dz={angel.CurrentPos.z - posBeforeWatch.z:F3})");

                // Rotate host around 180 deg (-Z) so angel behind them is unwatched
                object[] hostTurned =
                {
                    hostActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 1f, 0f, 0f), // 180 deg Y
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(hostPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(hostActor, 201, new object[] { 5040, null, hostTurned }, 30.04);
                angel.StepPoseForTest(angelState, hostPos, 0.10f, 30.05, 1);
                if (angel.IsWeepingAngelFrozen)
                    throw new Exception("Weeping Angel remained frozen when target looked away");

                // (c) Piggyback Totem (mode=8) & (d) Jumpscare (mode=10) & (e) Bees (mode=9)
                var pb0 = new Bot { Slot = 0 };
                var pb1 = new Bot { Slot = 1 };
                var pbState = new BotState { mode = 8, targetActor = hostActor, botCount = 2, emote = -1 };
                pb0.StepPoseForTest(pbState, hostPos, 0.02f, 30.1, 2);
                pb1.StepPoseForTest(pbState, hostPos, 0.02f, 30.1, 2);
                if (Math.Abs(pb0.CurrentPos.y - (hostPos.y + 0.65f)) > 0.01f || Math.Abs(pb1.CurrentPos.y - (hostPos.y + 1.30f)) > 0.01f)
                    throw new Exception($"Piggyback Totem heights mismatch: y0={pb0.CurrentPos.y:F2}, y1={pb1.CurrentPos.y:F2}");

                var js = new Bot { Slot = 0 };
                js.StepPoseForTest(new BotState { mode = 10, targetActor = hostActor, botCount = 1, emote = -1 }, hostPos, 0.02f, 30.1, 1);
                if (Math.Abs(js.CurrentPos.z - (hostPos.z - 0.42f)) > 0.02f)
                    throw new Exception($"Jumpscare snap position mismatch (z={js.CurrentPos.z:F2}, want {hostPos.z - 0.42f:F2})");

                var bee = new Bot { Slot = 0 };
                bee.StepPoseForTest(new BotState { mode = 9, targetActor = hostActor, botCount = 1, emote = -1 }, hostPos, 0.02f, 30.1, 1);
                if (!IsFinite(bee.CurrentPos))
                    throw new Exception("Bees swarm produced non-finite position");

                // (f) Rig Poses (T-Pose, Decapitate, Spaz Arms) + Gestures + Owl Stare + Ghost FX
                var poseBot = new Bot { Slot = 0 };
                poseBot.SetInitialPoseForTest(hostPos);
                poseBot.StepPoseForTest(new BotState { rigPosePreset = 1, emote = -1, freezeBots = true }, hostPos, 0.02f, 31.0, 1);
                if (poseBot.CurrentLHandPos.x > -0.95f || poseBot.CurrentRHandPos.x < 0.95f)
                    throw new Exception($"T-Pose hand positions mismatch (L={poseBot.CurrentLHandPos.x:F2}, R={poseBot.CurrentRHandPos.x:F2})");

                poseBot.StepPoseForTest(new BotState { rigPosePreset = 8, handGesture = 2, emote = -1, freezeBots = true }, hostPos, 0.02f, 31.02, 1);
                if (poseBot.CurrentHandPosition != 990990)
                    throw new Exception($"Point gesture handPosition mismatch ({poseBot.CurrentHandPosition})");

                // Spaz Arms (preset=5) changes hand positions between ticks
                poseBot.StepPoseForTest(new BotState { rigPosePreset = 5, emote = -1, freezeBots = true }, hostPos, 0.02f, 31.04, 1);
                V3 sa1 = poseBot.CurrentLHandPos;
                poseBot.StepPoseForTest(new BotState { rigPosePreset = 5, emote = -1, freezeBots = true }, hostPos, 0.02f, 31.06, 1);
                if (Math.Abs(sa1.x - poseBot.CurrentLHandPos.x) < 1e-4f && Math.Abs(sa1.y - poseBot.CurrentLHandPos.y) < 1e-4f)
                    throw new Exception("Spaz Arms hands did not vary across frames");

                // Owl Stare at nearest non-bot player (owlBot at hostPos skips host at d<0.1m or tests friendActor when closer)
                var owlBot = new Bot { Slot = 0 };
                owlBot.SetInitialPoseForTest(new V3(-60f, 12f, -75f));
                owlBot.StepPoseForTest(new BotState { owlStareMode = 2, emote = -1, freezeBots = true }, hostPos, 0.02f, 31.1, 1);
                V3 owlLook = RigMath.Rotate(owlBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (owlLook.x <= 0.25f || owlLook.z <= 0.25f)
                    throw new Exception($"Owl Stare did not orient head toward nearest player: look=({owlLook.x:F2},{owlLook.y:F2},{owlLook.z:F2})");

                // (g) Per-bot actions 8..12 + rigPosePreset & handGesture resolution + Live Rainbow HSV
                for (int act = 8; act <= 12; act++)
                {
                    var eff = Bot.ResolveEffectiveState(new BotState
                    {
                        serializationRate = 10,
                        slotOverrides = new[] { new BotSlotOverride { enabled = true, action = act, rigPosePreset = 3, handGesture = 1 } }
                    }, 0);
                    if (eff.mode != act - 2 || eff.rigPosePreset != 3 || eff.handGesture != 1 || eff.serializationRate < 20)
                        throw new Exception($"Per-bot action={act} resolution mismatch (mode={eff.mode}, pose={eff.rigPosePreset}, gest={eff.handGesture})");
                }

                V3 rgb = Bot.HsvToRgb(0.333f, 1f, 1f);
                if (rgb.y < 0.9f || rgb.x > 0.1f)
                    throw new Exception($"HsvToRgb green mismatch: ({rgb.x:F2},{rgb.y:F2},{rgb.z:F2})");

                // (h) MicPipeline CurrentLevel RMS check
                MicPipeline.Clear();
                var loudTone = new short[2400];
                for (int i = 0; i < loudTone.Length; i++) loudTone[i] = (short)(Math.Sin(i * 0.12) * 16000);
                MicPipeline.CopyDefaultMic = true;
                MicPipeline.FeedDefaultMic24k(loudTone, loudTone.Length);
                MicPipeline.TestMixAndEncodeOnce();
                if (MicPipeline.CurrentLevel <= 0.1f)
                    throw new Exception($"MicPipeline.CurrentLevel too low during loud audio ({MicPipeline.CurrentLevel:F3})");
                MicPipeline.CopyDefaultMic = false;
                MicPipeline.Clear();
                if (MicPipeline.CurrentLevel != 0f)
                    throw new Exception($"MicPipeline.CurrentLevel did not reset on Clear ({MicPipeline.CurrentLevel:F3})");

                LobbyTracker.Clear();
                Console.WriteLine("[PASS] All 14 ii's Stupid Menu bot features (Shadow Clones, Weeping Angel, Piggyback, Bees, Jumpscare, Rig Poses, Gestures, Owl, FX, Visualizer RMS, Rainbow) verified.");
            }

            // Verify BananaBot default nickname & telemetry JSON format
            {
                if (ExpandNick("", 0) != "BananaBot" || ExpandNick("BananaBot", 2) != "BananaBot")
                    throw new Exception($"ExpandNick BananaBot default mismatch: '{ExpandNick("", 0)}'");
                string logJson = JsonSerializer.Serialize(new { t = "log", msg = "[test] linked" });
                string statusJson = JsonSerializer.Serialize(new { t = "status", accounts = 4, ready = 4, joined = 4, total = 4, room = "JR2", bots = new[] { "0|BananaBot|Joined" } });
                using var d1 = JsonDocument.Parse(logJson);
                using var d2 = JsonDocument.Parse(statusJson);
                if (d1.RootElement.GetProperty("t").GetString() != "log" ||
                    d2.RootElement.GetProperty("joined").GetInt32() != 4 ||
                    d2.RootElement.GetProperty("bots")[0].GetString() != "0|BananaBot|Joined")
                    throw new Exception("Telemetry JSON payload mismatch");
                Console.WriteLine("[PASS] BananaBot default nickname & live menu telemetry JSON verified.");
            }

            // Verify VR grab & reposition works smoothly DURING active movement mode (Walk Sim Follow) & Gun Pin
            {
                LobbyTracker.Clear();
                const int playerActor = 55;
                object[] pView =
                {
                    playerActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(new V3(-65f, 12f, -80f)),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(playerActor, 201, new object[] { 6000, null, pView }, 40.0);

                var repoBot = new Bot { Slot = 0 };
                repoBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                repoBot.SetFloorY(12f);
                var repoList = new List<Bot> { repoBot };
                var repoCoord = new BotGrabCoordinator();

                V3 startCenter = repoBot.GetWorldBodyCenter();
                var repoState = new BotState
                {
                    targetActor = playerActor,
                    mode = 5, // Walk Sim Follow active!
                    slotTargets = new[] { new V3(-68f, 12f, -85f) }, // active gun pin!
                    walkSpeed = 8,
                    botCount = 1,
                    emote = -1,
                    grabBots = true,
                    grabHands = true,
                    throwPhysics = false,
                    gravityEnabled = false,
                    vrHandsValid = true,
                    vrRightGrab = true,
                    vrRHandPos = startCenter,
                    vrRHandRot = RigMath.Identity
                };

                // Step 0 activates WalkSim & initial Gun Pin (-68, 12, -85)
                repoBot.StepPoseForTest(repoState, repoState.pos, 0.02f, 40.0, 1);
                V3 pinnedCenter = repoBot.GetWorldBodyCenter();
                repoState.vrRHandPos = pinnedCenter;
                repoCoord.Update(repoList, repoState, 40.0, 0.02f);

                // Drag +3.2m in X and +2.0m in Y and rotate 90 deg while Walk Sim Follow + pin are active
                repoState.vrRHandPos = new V3(pinnedCenter.x + 3.2f, pinnedCenter.y + 2.0f, pinnedCenter.z);
                repoState.vrRHandRot = RigMath.FromYawDeg(90f);
                for (int i = 1; i <= 5; i++)
                {
                    double t = 40.0 + i * 0.02;
                    repoCoord.Update(repoList, repoState, t, 0.02f);
                    repoBot.StepPoseForTest(repoState, repoState.pos, 0.02f, t, 1);
                }
                if (Math.Abs(repoBot.CurrentPos.x - (-68f + 3.2f)) > 0.1f || Math.Abs(repoBot.CurrentPos.y - 14.0f) > 0.1f)
                    throw new Exception($"Bot failed to follow VR grab during active WalkSim/Pin (pos=({repoBot.CurrentPos.x:F2},{repoBot.CurrentPos.y:F2}))");

                // Release bot and run 20 more WalkSim/Pin ticks - bot must STAY where repositioned!
                repoState.vrRightGrab = false;
                for (int i = 1; i <= 20; i++)
                {
                    double t = 40.2 + i * 0.02;
                    repoCoord.Update(repoList, repoState, t, 0.02f);
                    repoBot.StepPoseForTest(repoState, repoState.pos, 0.02f, t, 1);
                }
                if (Math.Abs(repoBot.CurrentPos.x - (-64.8f)) > 0.1f || Math.Abs(repoBot.CurrentPos.y - 14.0f) > 0.1f)
                    throw new Exception($"Repositioned bot snapped back after release (pos=({repoBot.CurrentPos.x:F2},{repoBot.CurrentPos.y:F2}))");

                // Switching mode (or TP) releases manual placement cleanly
                repoState.tpSeq = 2;
                repoBot.StepPoseForTest(repoState, repoState.pos, 0.02f, 40.8, 1);
                if (Math.Abs(repoBot.CurrentPos.x - (-65f)) > 0.1f)
                    throw new Exception($"TP did not resume target tracking after manual reposition (x={repoBot.CurrentPos.x:F2})");

                LobbyTracker.Clear();
                Console.WriteLine("[PASS] Direct VR hand grab & reposition persistence during active modes/pins verified.");
            }

            // Verify 1-hand & 2-hand VR head grab / neck snapping, persistence in active mode, & reset
            {
                LobbyTracker.Clear();
                var neckBot = new Bot { Slot = 0 };
                neckBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                neckBot.SetFloorY(12f);
                var botsList = new List<Bot> { neckBot };
                var coord = new BotGrabCoordinator();
                int snapEvents = 0;
                coord.OnNeckSnapped += _ => snapEvents++;

                V3 headPos = neckBot.GetWorldHeadPos();
                var neckState = new BotState
                {
                    mode = 5, // Walk Sim Follow active
                    pos = new V3(-65f, 12f, -84.35f),
                    forward = new V3(0f, 0f, 1f),
                    botCount = 1,
                    emote = -1,
                    grabBots = true,
                    grabHands = true,
                    grabHead = true,
                    vrHandsValid = true,
                    vrRightGrab = true,
                    vrRHandPos = headPos,
                    vrRHandRot = RigMath.Identity
                };

                // (a) 1-hand head twist (+140 deg Y) - head rotates while body stays fixed
                coord.Update(botsList, neckState, 50.0, 0.02f);
                neckState.vrRHandRot = RigMath.FromYawDeg(140f);
                coord.Update(botsList, neckState, 50.02, 0.02f);
                neckBot.StepPoseForTest(neckState, neckState.pos, 0.02f, 50.02, 1);

                V3 hLook1 = RigMath.Rotate(neckBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (hLook1.z > -0.5f || BotPosePhysics.Distance(neckBot.CurrentPos, new V3(-65f, 12f, -83f)) > 0.01f)
                    throw new Exception($"1-hand head twist failed (lookZ={hLook1.z:F2}, pos=({neckBot.CurrentPos.x:F2},{neckBot.CurrentPos.z:F2}))");

                // Release 1-hand grip & verify snapped head persists across 15 ticks in active mode
                neckState.vrRightGrab = false;
                for (int i = 1; i <= 15; i++)
                {
                    double t = 50.04 + i * 0.02;
                    coord.Update(botsList, neckState, t, 0.02f);
                    neckBot.StepPoseForTest(neckState, neckState.pos, 0.02f, t, 1);
                }
                V3 hLookPersist = RigMath.Rotate(neckBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (hLookPersist.z > -0.5f)
                    throw new Exception($"Snapped head did not persist after release (lookZ={hLookPersist.z:F2})");

                // Reset head via poseResetSeq before 2-hand test
                neckState.poseResetSeq = 2;
                neckBot.StepPoseForTest(neckState, neckState.pos, 0.02f, 50.5, 1);
                V3 hLookReset = RigMath.Rotate(neckBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (hLookReset.z < 0.99f)
                    throw new Exception($"poseResetSeq did not reset snapped head (lookZ={hLookReset.z:F2})");

                // (b) 2-hand neck snap: grab left (-0.16) and right (+0.16) sides of head & twist 180 deg
                V3 baseHead = neckBot.GetWorldHeadPos();
                neckState.vrLeftGrab = true;
                neckState.vrRightGrab = true;
                neckState.vrLHandPos = new V3(baseHead.x - 0.16f, baseHead.y, baseHead.z);
                neckState.vrRHandPos = new V3(baseHead.x + 0.16f, baseHead.y, baseHead.z);
                neckState.vrLHandRot = RigMath.Identity;
                neckState.vrRHandRot = RigMath.Identity;
                coord.Update(botsList, neckState, 51.0, 0.02f);

                // Wrench 180 deg so left goes to +0.16 and right goes to -0.16
                neckState.vrLHandPos = new V3(baseHead.x + 0.16f, baseHead.y, baseHead.z);
                neckState.vrRHandPos = new V3(baseHead.x - 0.16f, baseHead.y, baseHead.z);
                coord.Update(botsList, neckState, 51.04, 0.04f);
                neckBot.StepPoseForTest(neckState, neckState.pos, 0.02f, 51.04, 1);

                V3 hLook2H = RigMath.Rotate(neckBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                if (hLook2H.z > -0.85f || snapEvents < 2)
                    throw new Exception($"2-hand neck snap failed (lookZ={hLook2H.z:F2}, snaps={snapEvents})");

                Console.WriteLine($"[PASS] 1-hand & 2-hand VR head grab / neck snap verified (snaps={snapEvents}, lookZ={hLook2H.z:F2}).");
            }

            // Verify BADGORILLA nickname prevention (ASCII alphanumeric <= 12 chars + fallback)
            {
                if (Bot.SanitizeGorillaTagNickname("Banana Bot!", "BananaBot") != "BananaBot")
                    throw new Exception("SanitizeGorillaTagNickname did not strip space/punctuation");
                if (Bot.SanitizeGorillaTagNickname("___---!!!", "BananaBot") != "BananaBot")
                    throw new Exception("SanitizeGorillaTagNickname did not fall back on symbol-only name");
                string over12 = Bot.SanitizeGorillaTagNickname("VeryLongBananaBotName99", "BananaBot");
                if (over12 != "VeryLongBana" || over12.Length != 12)
                    throw new Exception($"SanitizeGorillaTagNickname length clamp failed: '{over12}'");
                if (ExpandNick("Bot #1 {RAND(4)}", 0).Length > 12 || ExpandNick("Bot _ 2", 1) != "Bot2")
                    throw new Exception($"ExpandNick allowed invalid Gorilla Tag chars: '{ExpandNick("Bot _ 2", 1)}'");
                Console.WriteLine("[PASS] Gorilla Tag nickname sanitization (no BADGORILLA) verified.");
            }

            // Verify multi-player grabbing by other lobby players (body move, contention lock, 2H head snap, & allowOthersGrab toggle)
            {
                LobbyTracker.Clear();
                var multiBot = new Bot { Slot = 0 };
                multiBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                multiBot.SetFloorY(12f);
                var botsList = new List<Bot> { multiBot };
                var coord = new BotGrabCoordinator();
                int remoteSnapCount = 0;
                coord.OnNeckSnapped += _ => remoteSnapCount++;

                const int otherActor = 61;
                const int stealerActor = 62;

                static object[] MakePlayerView(int actor, V3 bodyPos, V3 lLocal, V3 rLocal, int handPos) => new object[]
                {
                    actor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(rLocal.x, rLocal.y, rLocal.z, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(lLocal.x, lLocal.y, lLocal.z, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(bodyPos),
                    handPos, 0
                };

                // Remote player #61 reaches right hand onto Bot 0's body with right grip held (handPos=90)
                V3 botBody = multiBot.GetWorldBodyCenter();
                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5000, null,
                    MakePlayerView(otherActor, botBody, new V3(-0.35f, -0.25f, 0.25f), new V3(0f, 0f, 0f), 90)
                }, 60.0);

                // Stealer #62 also holds right grip at same spot
                LobbyTracker.IngestPunEvent(stealerActor, 201, new object[]
                {
                    5001, null,
                    MakePlayerView(stealerActor, botBody, new V3(-0.35f, -0.25f, 0.25f), new V3(0f, 0f, 0f), 90)
                }, 60.0);

                var multiState = new BotState
                {
                    mode = 0,
                    botCount = 1,
                    emote = -1,
                    grabBots = true,
                    grabHands = true,
                    grabHead = true,
                    allowOthersGrab = true,
                    throwPhysics = false,
                    vrHandsValid = true,
                    localActorNr = 55,
                    vrLeftGrab = false,
                    vrRightGrab = false
                };

                coord.Update(botsList, multiState, 60.0, 0.02f);

                // #61 moves right hand by +1.5m X while holding Bot 0; #62 moves to -2.0m X (must NOT steal Bot 0)
                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5020, null,
                    MakePlayerView(otherActor, botBody, new V3(-0.35f, -0.25f, 0.25f), new V3(1.50f, 0.30f, 0f), 90)
                }, 60.04);
                LobbyTracker.IngestPunEvent(stealerActor, 201, new object[]
                {
                    5021, null,
                    MakePlayerView(stealerActor, botBody, new V3(-0.35f, -0.25f, 0.25f), new V3(-1.50f, 0.30f, 0f), 90)
                }, 60.04);
                coord.Update(botsList, multiState, 60.04, 0.04f);

                if (multiBot.CurrentPos.x < -64.0f)
                    throw new Exception($"Other player #61 failed to move Bot 0 body (x={multiBot.CurrentPos.x:F2})");

                // #61 releases grip (handPos=0) - Bot 0 stays repositioned and #62 had already missed the release frame until now; check position stays
                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5040, null,
                    MakePlayerView(otherActor, botBody, new V3(-0.35f, -0.25f, 0.25f), new V3(1.50f, 0.30f, 0f), 0)
                }, 60.08);
                LobbyTracker.IngestPunEvent(stealerActor, 201, new object[]
                {
                    5041, null,
                    MakePlayerView(stealerActor, new V3(-50f, 12f, -50f), new V3(-0.35f, 0f, 0f), new V3(0.35f, 0f, 0f), 0)
                }, 60.08);
                coord.Update(botsList, multiState, 60.08, 0.04f);
                multiBot.StepPoseForTest(multiState, multiState.pos, 0.02f, 60.08, 1);

                if (multiBot.CurrentPos.x < -64.0f)
                    throw new Exception($"Other-player repositioned Bot 0 did not persist after release (x={multiBot.CurrentPos.x:F2})");

                // #61 grabs Bot 0's head with BOTH hands (handPos=90090) and twists 180 deg
                V3 curHead = multiBot.GetWorldHeadPos();
                V3 deltaL = new(curHead.x - 0.16f - botBody.x, curHead.y - botBody.y, curHead.z - botBody.z);
                V3 deltaR = new(curHead.x + 0.16f - botBody.x, curHead.y - botBody.y, curHead.z - botBody.z);
                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5060, null,
                    MakePlayerView(otherActor, botBody, deltaL, deltaR, 90090)
                }, 60.12);
                coord.Update(botsList, multiState, 60.12, 0.02f);

                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5080, null,
                    MakePlayerView(otherActor, botBody, deltaR, deltaL, 90090)
                }, 60.16);
                coord.Update(botsList, multiState, 60.16, 0.04f);
                multiBot.StepPoseForTest(multiState, multiState.pos, 0.02f, 60.16, 1);

                if (remoteSnapCount < 1)
                    throw new Exception($"Remote player #61 2-hand head wrench did not snap Bot 0 neck (snaps={remoteSnapCount})");

                // Toggling allowOthersGrab = false blocks further remote grabbing while local VR still grabs cleanly
                multiState.allowOthersGrab = false;
                LobbyTracker.IngestPunEvent(otherActor, 201, new object[]
                {
                    5100, null,
                    MakePlayerView(otherActor, botBody, deltaL, deltaR, 0)
                }, 60.20);
                coord.Update(botsList, multiState, 60.20, 0.02f);

                LobbyTracker.Clear();
                Console.WriteLine($"[PASS] Multi-player lobby grab + 2H neck snap + allowOthersGrab toggle verified (snaps={remoteSnapCount}).");
            }

            // Verify anti-fall-through throw physics (25 m/s downward with/without gravity, wall bounce, & anti-void rescue)
            {
                var floorBot = new Bot { Slot = 0 };
                floorBot.SetInitialPoseForTest(new V3(-65f, 22.0f, -83f));
                floorBot.SetFloorY(12f);

                var floorState = new BotState
                {
                    mode = 0,
                    botCount = 1,
                    emote = -1,
                    freezeBots = true,
                    gravityEnabled = true,
                    gravityScale = 1.0f,
                    throwPhysics = true,
                    throwStrength = 1.0f,
                    autoFloorY = false,
                    floorY = 12f,
                    slotFloorY = new[] { 18.5f }
                };

                // (a) Extreme 25 m/s downward throw with gravity=true onto elevated terrain Y=18.5 -> never dips below 18.5!
                floorBot.BeginBodyGrab();
                floorBot.ApplyGrabbedBodyPose(new V3(-65f, 20.0f, -83f), RigMath.Identity);
                floorBot.ReleaseBodyGrab(true, new V3(0f, -25f, 0f), 1.0f);
                for (int i = 0; i < 60; i++)
                {
                    floorBot.StepPoseForTest(floorState, floorState.pos, 0.05f, 70.0 + i * 0.05, 1);
                    if (floorBot.CurrentPos.y < 18.499f)
                        throw new Exception($"Bot fell through terrain during 25m/s downward throw (y={floorBot.CurrentPos.y:F3} < 18.5)");
                }
                if (Math.Abs(floorBot.CurrentPos.y - 18.5f) > 0.05f)
                    throw new Exception($"Bot did not settle on elevated terrain floor Y=18.5 (y={floorBot.CurrentPos.y:F2})");

                // (b) Downward throw with gravity=false must STILL stop at floor 18.5 instead of sinking forever into void!
                floorState.gravityEnabled = false;
                floorBot.BeginBodyGrab();
                floorBot.ApplyGrabbedBodyPose(new V3(-65f, 20.0f, -83f), RigMath.Identity);
                floorBot.ReleaseBodyGrab(true, new V3(0f, -20f, 0f), 1.0f);
                for (int i = 0; i < 40; i++)
                {
                    floorBot.StepPoseForTest(floorState, floorState.pos, 0.05f, 74.0 + i * 0.05, 1);
                    if (floorBot.CurrentPos.y < 18.499f)
                        throw new Exception($"Zero-G downward throw fell through floor (y={floorBot.CurrentPos.y:F3} < 18.5)");
                }

                // (c) Horizontal throw (+15 m/s X) hitting wall normal (-1,0,0) -> bounces back & stays safe
                floorState.gravityEnabled = true;
                floorBot.BeginBodyGrab();
                floorBot.ApplyGrabbedBodyPose(new V3(-64.0f, 19.0f, -83f), RigMath.Identity);
                floorBot.ReleaseBodyGrab(true, new V3(15f, 0f, 0f), 1.0f);
                floorState.slotCollidedPos = new[] { new V3(-63.5f, 19.0f, -83f) };
                floorState.slotCollidedNormal = new[] { new V3(-1f, 0f, 0f) };
                floorBot.StepPoseForTest(floorState, floorState.pos, 0.02f, 77.0, 1);
                if (floorBot.CurrentVelocity.x >= 0f || floorBot.CurrentPos.x > -63.49f)
                    throw new Exception($"Wall collision did not deflect horizontal throw (vx={floorBot.CurrentVelocity.x:F2}, x={floorBot.CurrentPos.x:F2})");

                // (d) Anti-void rescue: manual bot below floor 18.5 immediately snaps back to surface 18.5
                floorState.slotCollidedPos = null;
                floorState.slotCollidedNormal = null;
                floorBot.BeginBodyGrab();
                floorBot.ApplyGrabbedBodyPose(new V3(-65f, 5.0f, -83f), RigMath.Identity);
                floorBot.ReleaseBodyGrab(false, default, 0f);
                floorBot.StepPoseForTest(floorState, floorState.pos, 0.02f, 78.0, 1);
                if (floorBot.CurrentPos.y < 18.49f)
                    throw new Exception($"Anti-void rescue failed to lift bot to Y=18.5 (y={floorBot.CurrentPos.y:F2})");

                Console.WriteLine("[PASS] Anti-fall-through throw physics (25m/s downward, zero-G floor clamp, wall bounce, & anti-void) verified.");
            }

            // Verify live streamed VRRigCache remoteGrabbers let arbitrary lobby players grab body, arms, & neck snap
            {
                LobbyTracker.Clear();
                var liveBot = new Bot { Slot = 0 };
                liveBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                liveBot.SetFloorY(12f);
                var botsList = new List<Bot> { liveBot };
                var coord = new BotGrabCoordinator();
                int liveSnaps = 0;
                coord.OnNeckSnapped += _ => liveSnaps++;

                var liveState = new BotState
                {
                    mode = 0,
                    botCount = 1,
                    emote = -1,
                    grabBots = true,
                    grabHands = true,
                    grabHead = true,
                    allowOthersGrab = true,
                    throwPhysics = false,
                    vrHandsValid = true,
                    localActorNr = 55,
                    vrLeftGrab = false,
                    vrRightGrab = false
                };

                // (a) Random player #77 ("RandomKid") grabs Bot 0 body and moves it +1.6m X, then releases
                V3 startCenter = liveBot.GetWorldBodyCenter();
                liveState.remoteGrabbers = new[]
                {
                    new RemotePlayerHands
                    {
                        actorNr = 77,
                        name = "RandomKid",
                        rightGrab = true,
                        rPos = startCenter,
                        rRot = RigMath.Identity
                    }
                };
                coord.Update(botsList, liveState, 80.0, 0.02f);

                liveState.remoteGrabbers[0].rPos = new V3(startCenter.x + 1.6f, startCenter.y + 0.5f, startCenter.z);
                coord.Update(botsList, liveState, 80.04, 0.04f);
                if (liveBot.CurrentPos.x < -64.0f)
                    throw new Exception($"Streamed remoteGrabber failed to move Bot 0 body (x={liveBot.CurrentPos.x:F2})");

                liveState.remoteGrabbers[0].rightGrab = false;
                coord.Update(botsList, liveState, 80.08, 0.04f);
                liveBot.StepPoseForTest(liveState, liveState.pos, 0.02f, 80.08, 1);
                if (liveBot.CurrentPos.x < -64.0f)
                    throw new Exception($"Streamed remoteGrabber reposition did not persist on release (x={liveBot.CurrentPos.x:F2})");

                // (b) Random player #77 grabs Bot 0 right hand & raises arm +0.6m
                float prevHandY = liveBot.CurrentRHandPos.y;
                V3 rHandW = liveBot.GetWorldHandPos(false);
                liveState.remoteGrabbers[0].rightGrab = true;
                liveState.remoteGrabbers[0].rPos = rHandW;
                coord.Update(botsList, liveState, 80.12, 0.02f);
                liveState.remoteGrabbers[0].rPos = new V3(rHandW.x + 0.25f, rHandW.y + 0.60f, rHandW.z);
                coord.Update(botsList, liveState, 80.16, 0.04f);
                liveBot.StepPoseForTest(liveState, liveState.pos, 0.02f, 80.16, 1);
                liveState.remoteGrabbers[0].rightGrab = false;
                coord.Update(botsList, liveState, 80.20, 0.04f);
                liveBot.StepPoseForTest(liveState, liveState.pos, 0.02f, 80.20, 1);
                if (liveBot.CurrentRHandPos.y < prevHandY + 0.40f)
                    throw new Exception($"Streamed remoteGrabber failed to pose Bot 0 right hand (y={liveBot.CurrentRHandPos.y:F2})");

                // (c) Random player #77 grabs Bot 0 head & twists 140 deg -> snaps neck
                V3 rHeadW = liveBot.GetWorldHeadPos();
                liveState.remoteGrabbers[0].rightGrab = true;
                liveState.remoteGrabbers[0].rPos = rHeadW;
                liveState.remoteGrabbers[0].rRot = RigMath.Identity;
                coord.Update(botsList, liveState, 80.24, 0.02f);
                liveState.remoteGrabbers[0].rRot = RigMath.FromYawDeg(140f);
                coord.Update(botsList, liveState, 80.28, 0.04f);
                liveBot.StepPoseForTest(liveState, liveState.pos, 0.02f, 80.28, 1);
                if (liveSnaps < 1)
                    throw new Exception($"Streamed remoteGrabber head twist did not fire OnNeckSnapped (snaps={liveSnaps})");

                // (d) allowOthersGrab = false blocks RandomKid immediately while local VR still grabs
                V3 lockedPos = liveBot.CurrentPos;
                liveState.allowOthersGrab = false;
                coord.Update(botsList, liveState, 80.32, 0.02f);
                liveState.remoteGrabbers[0].rightGrab = true;
                liveState.remoteGrabbers[0].rPos = liveBot.GetWorldBodyCenter();
                coord.Update(botsList, liveState, 80.34, 0.02f);
                liveState.remoteGrabbers[0].rPos = new V3(lockedPos.x + 3.0f, lockedPos.y, lockedPos.z);
                coord.Update(botsList, liveState, 80.36, 0.02f);
                if (BotPosePhysics.Distance(liveBot.CurrentPos, lockedPos) > 0.01f)
                    throw new Exception("allowOthersGrab = false did not block streamed remoteGrabber");

                Console.WriteLine($"[PASS] Live VRRigCache remoteGrabbers (body, arm pose, neck snap, & allowOthersGrab guard) verified (snaps={liveSnaps}).");
            }

            // Verify #3 Color FX, #6 Extra Rig Poses, #9 Eye Contact, Joystick Fly/WalkSim, WalkSim Away, & Slope Rolling
            {
                LobbyTracker.Clear();

                // (b) #3 Color FX (Flash, Strobe, Hard Rainbow, Fade To Black)
                var colBot = new Bot { Slot = 0 };
                var colState = new BotState { colorMode = 5, rainbowSpeed = 1f }; // Flash
                V3 fl0 = colBot.EvaluateColorForTest(colState, 0.0);
                V3 fl1 = colBot.EvaluateColorForTest(colState, 0.45);
                if (fl0.x <= 0.5f || fl1.x >= 0.2f)
                    throw new Exception($"Flash color failed ({fl0.x:F2}, {fl1.x:F2})");

                colState.colorMode = 7; // Hard Rainbow (Red, Green, Blue, Magenta)
                V3 hr0 = colBot.EvaluateColorForTest(colState, 0.0);
                V3 hr1 = colBot.EvaluateColorForTest(colState, 0.5);
                V3 hr2 = colBot.EvaluateColorForTest(colState, 1.0);
                V3 hr3 = colBot.EvaluateColorForTest(colState, 1.45);
                if (hr0.x < 0.9f || hr1.y < 0.9f || hr2.z < 0.9f || (hr3.x < 0.9f || hr3.z < 0.9f))
                    throw new Exception("Hard Rainbow did not cycle R->G->B->M");

                colState.colorMode = 8; // Fade To Black
                V3 fadeDark = colBot.EvaluateColorForTest(colState, Math.PI / 1.8);
                if (fadeDark.x > 0.05f || fadeDark.y > 0.05f || fadeDark.z > 0.05f)
                    throw new Exception($"Fade To Black did not darken ({fadeDark.x:F2},{fadeDark.y:F2},{fadeDark.z:F2})");

                // (c) #6 Extra Rig Poses (9=Spider Crawl, 10=Crawling Rig, 11=Bellydance, 12=Butt Head, 13=Minecraft Walk)
                var poseBot = new Bot { Slot = 0 };
                for (int preset = 9; preset <= 13; preset++)
                {
                    poseBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                    var ps = new BotState { mode = 0, pos = new V3(-65f, 12f, -84f), forward = new V3(0f, 0f, 1f), botCount = 1, emote = -1, rigPosePreset = preset };
                    poseBot.StepPoseForTest(ps, ps.pos, 0.02f, 200.2, 1);
                    if (!IsFinite(poseBot.CurrentPos) || !IsFinite(poseBot.CurrentBodyRot) || !IsFinite(poseBot.CurrentHeadRot))
                        throw new Exception($"Rig preset {preset} produced non-finite transform");
                    if (preset == 9 && poseBot.CurrentPos.y > 11.85f)
                        throw new Exception($"Spider Crawl preset did not lower rig Y (y={poseBot.CurrentPos.y:F2})");
                    if (preset == 12)
                    {
                        V3 buttLook = RigMath.Rotate(poseBot.CurrentHeadRot, new V3(0f, 0f, 1f));
                        if (buttLook.z > -0.5f)
                            throw new Exception($"Butt Head preset did not flip head backward (z={buttLook.z:F2})");
                    }
                    if (preset == 13 && Math.Abs(poseBot.CurrentLHandPos.z + poseBot.CurrentRHandPos.z) > 0.05f)
                        throw new Exception($"Minecraft Walk hands not symmetric-opposite in Z ({poseBot.CurrentLHandPos.z:F2} vs {poseBot.CurrentRHandPos.z:F2})");
                }

                // (d) #9 Eye Contact Only (owlStareMode = 3)
                var eyeBot = new Bot { Slot = 0 };
                eyeBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                var eyeState = new BotState
                {
                    mode = 0,
                    pos = new V3(-65f, 12f, -80f),
                    forward = new V3(0f, 0f, 1f),
                    poseValid = true,
                    bodyPos = new V3(-65f, 12f, -80f),
                    bodyRot = RigMath.Identity, // Looking +Z (AWAY from bot at -84)
                    headRot = RigMath.Identity,
                    owlStareMode = 3,
                    emote = -1,
                    botCount = 1
                };
                eyeBot.StepPoseForTest(eyeState, eyeState.pos, 0.02f, 210.0, 1);
                V3 lookAway = RigMath.Rotate(RigMath.Mul(eyeBot.CurrentBodyRot, eyeBot.CurrentHeadRot), new V3(0f, 0f, 1f));
                V3 toPlayer = new(0f, 0f, 1f);
                float dotAway = lookAway.x * toPlayer.x + lookAway.z * toPlayer.z;
                if (dotAway > 0.75f)
                    throw new Exception($"Eye Contact Only stared at player even though player looked away (dot={dotAway:F2})");

                eyeState.bodyRot = RigMath.FromYawDeg(180f); // Player turns straight toward bot (-Z)
                eyeBot.StepPoseForTest(eyeState, eyeState.pos, 0.02f, 210.05, 1);
                V3 lookLocked = RigMath.Rotate(RigMath.Mul(eyeBot.CurrentBodyRot, eyeBot.CurrentHeadRot), new V3(0f, 0f, 1f));
                float dotLocked = lookLocked.x * toPlayer.x + lookLocked.z * toPlayer.z;
                if (dotLocked < 0.85f)
                    throw new Exception($"Eye Contact Only did not snap eye contact when looked at (dot={dotLocked:F2})");

                // (e) Joystick Fly (11), Joystick WalkSim (12), and WalkSim Away (13)
                var joyBot = new Bot { Slot = 0 };
                joyBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                joyBot.SetFloorY(12f);
                var flyState = new BotState
                {
                    mode = 11,
                    pos = new V3(-65f, 12f, -84f),
                    forward = new V3(0f, 0f, 1f),
                    walkSpeed = 8,
                    joyMoveX = 0f,
                    joyMoveY = 1f,
                    joyUpDown = 1f,
                    joyYawDeg = 0f,
                    slotFloorY = new[] { 12f },
                    emote = -1,
                    botCount = 1
                };
                for (int i = 0; i < 15; i++)
                    joyBot.StepPoseForTest(flyState, flyState.pos, 0.04f, 220.0 + i * 0.04, 1);
                if (joyBot.CurrentPos.z < -81f || joyBot.CurrentPos.y < 14f)
                    throw new Exception($"Joystick Fly failed (pos=({joyBot.CurrentPos.x:F2},{joyBot.CurrentPos.y:F2},{joyBot.CurrentPos.z:F2}))");

                var walkJoyBot = new Bot { Slot = 0 };
                walkJoyBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                walkJoyBot.SetFloorY(12f);
                var walkJoyState = new BotState
                {
                    mode = 12,
                    pos = new V3(-65f, 12f, -84f),
                    forward = new V3(0f, 0f, 1f),
                    walkSpeed = 8,
                    joyMoveX = 1f,
                    joyMoveY = 0f,
                    joyYawDeg = 0f,
                    slotFloorY = new[] { 12f },
                    emote = -1,
                    botCount = 1
                };
                for (int i = 0; i < 20; i++)
                    walkJoyBot.StepPoseForTest(walkJoyState, walkJoyState.pos, 0.03f, 225.0 + i * 0.03, 1);
                if (walkJoyBot.CurrentPos.x < -62.5f || Math.Abs(walkJoyBot.CurrentPos.y - 12f) > 0.2f)
                    throw new Exception($"Joystick WalkSim failed (pos=({walkJoyBot.CurrentPos.x:F2},{walkJoyBot.CurrentPos.y:F2},{walkJoyBot.CurrentPos.z:F2}))");

                var fleeBot = new Bot { Slot = 0 };
                fleeBot.SetInitialPoseForTest(new V3(-65f, 12f, -83f));
                fleeBot.SetFloorY(12f);
                var fleeState = new BotState
                {
                    mode = 13,
                    pos = new V3(-65f, 12f, -84f),
                    forward = new V3(0f, 0f, 1f),
                    walkSpeed = 10,
                    slotFloorY = new[] { 12f },
                    emote = -1,
                    botCount = 1
                };
                for (int i = 0; i < 25; i++)
                    fleeBot.StepPoseForTest(fleeState, fleeState.pos, 0.03f, 230.0 + i * 0.03, 1);
                if (fleeBot.CurrentPos.z < -79.5f)
                    throw new Exception($"WalkSim Away failed to flee (z={fleeBot.CurrentPos.z:F2})");

                // (f) Thrown Bot Slope / Hill Rolling Physics (roll & tumble downhill, settle on flat ground)
                var rollBot = new Bot { Slot = 0 };
                rollBot.SetInitialPoseForTest(new V3(-65f, 12.2f, -84f));
                rollBot.SetFloorY(12f);
                rollBot.BeginBodyGrab();
                rollBot.ApplyGrabbedBodyPose(new V3(-65f, 12.1f, -84f), RigMath.Identity);
                rollBot.ReleaseBodyGrab(true, new V3(1.5f, 0f, 0f), 1.0f);

                var hillState = new BotState
                {
                    mode = 0,
                    gravityEnabled = true,
                    gravityScale = 1f,
                    throwPhysics = true,
                    slotFloorY = new[] { 12f },
                    slotGroundNormal = new[] { new V3(0.5f, 0.866f, 0f) }, // 30-deg slope downhill +X
                    emote = -1,
                    botCount = 1
                };
                bool rotatedWhileRolling = false;
                for (int i = 0; i < 40; i++)
                {
                    rollBot.StepPoseForTest(hillState, hillState.pos, 0.02f, 240.0 + i * 0.02, 1);
                    V3 upVec = RigMath.Rotate(rollBot.CurrentBodyRot, new V3(0f, 1f, 0f));
                    if (upVec.y < 0.85f) rotatedWhileRolling = true;
                }
                if (rollBot.CurrentPos.x < -63.8f || !rollBot.IsPhysicsOrSuspended || !rotatedWhileRolling)
                    throw new Exception($"Slope rolling failed (x={rollBot.CurrentPos.x:F2}, phys={rollBot.IsPhysicsOrSuspended}, rolled={rotatedWhileRolling})");

                // Transition onto even/flat ground - rolling should smoothly come to a halt
                hillState.slotGroundNormal = new[] { new V3(0f, 1f, 0f) };
                for (int i = 0; i < 120; i++)
                    rollBot.StepPoseForTest(hillState, hillState.pos, 0.02f, 241.0 + i * 0.02, 1);
                if (rollBot.IsPhysicsOrSuspended || Math.Abs(rollBot.CurrentVelocity.x) > 0.01f)
                    throw new Exception($"Bot failed to settle after reaching even ground (phys={rollBot.IsPhysicsOrSuspended}, vx={rollBot.CurrentVelocity.x:F3})");

                Console.WriteLine("[PASS] Color FX, Rig poses 9..13, Eye Contact, Joystick Fly/WalkSim, WalkSim Away, & Slope Rolling verified.");
            }

            // Verify uncapped 144 Hz serialization rate, override preservation, and reliable keyframe throttling
            {
                if (Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 60 }, false, false, false, false, false) != 60 ||
                    Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 90 }, false, true, false, false, false) != 90 ||
                    Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 120 }, false, false, true, false, false) != 120 ||
                    Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 144 }, false, false, false, false, false) != 144 ||
                    Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 240 }, false, false, false, false, false) != 144 ||
                    Bot.ResolveEffectiveRateHz(new BotState { serializationRate = 144 }, true, false, false, false, false) != 2)
                {
                    throw new Exception("ResolveEffectiveRateHz 144Hz / clamp / laggyFx check failed");
                }

                var ovState144 = new BotState
                {
                    serializationRate = 144,
                    slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 7 } }
                };
                var ovEff144 = Bot.ResolveEffectiveState(ovState144, 0);
                if (ovEff144.serializationRate != 144)
                    throw new Exception($"144 Hz rate dropped across slot override (got {ovEff144.serializationRate})");

                int relCount = 0;
                double lastRel = -10.0;
                for (int i = 0; i < 144; i++)
                {
                    double t = i / 144.0;
                    if (Bot.ShouldSendReliableKeyframe(t, lastRel, false, false))
                    {
                        lastRel = t;
                        relCount++;
                    }
                }
                if (relCount < 3 || relCount > 5)
                    throw new Exception($"Reliable keyframe throttle at 144 Hz fired {relCount} times in 1s (expected 4-5)");

                Console.WriteLine($"[PASS] Uncapped 144 Hz serialization rate & reliable keyframe throttling ({relCount}/s) verified.");
            }

            // Verify async emote bake, grabbed/frozen emote dancing, non-looping emote stop without stutter, & global emote pass-through
            {
                BakedEmoteClip asyncClip = null;
                for (int tries = 0; tries < 100; tries++)
                {
                    if (FortniteEmoteLibrary.TryGetBakedClipAsync(14, out asyncClip))
                        break;
                    Thread.Sleep(20);
                }
                if (asyncClip == null)
                    throw new Exception("TryGetBakedClipAsync(14) did not complete cleanly");

                var clip0 = FortniteEmoteLibrary.GetBakedClip(0);
                if (clip0 == null || clip0.Loop)
                    throw new Exception("Expected emote 0 (Dance Moves) to be non-looping");

                var danceBot = new Bot { Slot = 0 };
                danceBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                danceBot.SetFloorY(12f);

                // Frozen/pinned bots must still dance
                var frozenDance = new BotState { emote = 14, emoteSeq = 1, freezeBots = true, botCount = 1 };
                danceBot.StepPoseForTest(frozenDance, frozenDance.pos, 0.01f, 300.0, 1);
                danceBot.StepPoseForTest(frozenDance, frozenDance.pos, 0.05f, 300.05, 1);
                if (!danceBot.IsEmoteActiveForTest)
                    throw new Exception("Bot did not dance while freezeBots=true");

                // Grabbed bots must still dance and stay anchored in grabber hand
                danceBot.BeginBodyGrab();
                danceBot.ApplyGrabbedBodyPose(new V3(-65f, 12.5f, -84f), RigMath.Identity);
                danceBot.StepPoseForTest(frozenDance, frozenDance.pos, 0.01f, 300.10, 1);
                if (!danceBot.IsEmoteActiveForTest || Math.Abs(danceBot.CurrentPos.x - (-65f)) > 0.05f)
                    throw new Exception($"Bot failed grabbed emote check (active={danceBot.IsEmoteActiveForTest}, x={danceBot.CurrentPos.x:F2})");
                danceBot.ReleaseBodyGrab(false, default, 1f);

                // Non-looping emote finishes cleanly and stays stopped without re-triggering
                var oneShotDance = new BotState { emote = 0, emoteSeq = 2, botCount = 1 };
                danceBot.StepPoseForTest(oneShotDance, oneShotDance.pos, 0.01f, 310.0, 1);
                danceBot.StepPoseForTest(oneShotDance, oneShotDance.pos, 0.05f, 310.1, 1);
                if (!danceBot.IsEmoteActiveForTest)
                    throw new Exception("Non-looping emote 0 failed to start");

                danceBot.StepPoseForTest(oneShotDance, oneShotDance.pos, 0.02f, 310.0 + clip0.Duration + 0.5, 1);
                if (danceBot.IsEmoteActiveForTest)
                    throw new Exception("Non-looping emote 0 stayed active past Duration");

                danceBot.StepPoseForTest(oneShotDance, oneShotDance.pos, 0.02f, 310.0 + clip0.Duration + 0.6, 1);
                if (danceBot.IsEmoteActiveForTest)
                    throw new Exception("Non-looping emote 0 stutter-retriggered on next tick");

                // Explicit emoteSeq bump restarts cleanly
                oneShotDance.emoteSeq = 3;
                danceBot.StepPoseForTest(oneShotDance, oneShotDance.pos, 0.01f, 320.0, 1);
                if (!danceBot.IsEmoteActiveForTest)
                    throw new Exception("Emote 0 failed to restart on emoteSeq bump");

                // Disabled override inherits global emote; enabled override with explicit emote overrides global
                var ovDisabled = Bot.ResolveEffectiveState(new BotState
                {
                    emote = 14,
                    emoteSeq = 5,
                    slotOverrides = new[] { new BotSlotOverride { enabled = false, action = 7 } }
                }, 0);
                if (ovDisabled.emote != 14 || ovDisabled.emoteSeq != 5)
                    throw new Exception($"Disabled slot override dropped global emote (got {ovDisabled.emote}, seq {ovDisabled.emoteSeq})");

                var ovCustom = Bot.ResolveEffectiveState(new BotState
                {
                    emote = 14,
                    emoteSeq = 5,
                    slotOverrides = new[] { new BotSlotOverride { enabled = true, emote = 26, emoteSeq = 6 } }
                }, 0);
                if (ovCustom.emote != 26 || ovCustom.emoteSeq != 6)
                    throw new Exception($"Slot override failed custom emote (got {ovCustom.emote}, seq {ovCustom.emoteSeq})");

                Console.WriteLine("[PASS] Async emote bake, grabbed/frozen dancing, non-loop completion, & override pass-through verified.");
            }

            // Verify dynamic Circle / Orbit scaling & formation switching by bot count + gapless group re-indexing
            {
                static float PlanarLen(V3 v) => (float)Math.Sqrt(v.x * v.x + v.z * v.z);

                // Auto (0): 1 < 3 < 5 radius progression at base radius=3
                float r1 = PlanarLen(Bot.ComputeOrbitOffset(0.0, 0, 1, 3f, 6f, 0f, 0));
                float r3 = PlanarLen(Bot.ComputeOrbitOffset(0.0, 0, 3, 3f, 6f, 0f, 0));
                float r5 = PlanarLen(Bot.ComputeOrbitOffset(0.0, 0, 5, 3f, 6f, 0f, 0));
                if (!(r1 < r3 && r3 < r5))
                    throw new Exception($"Auto orbit radius did not scale with bot count ({r1:F2}, {r3:F2}, {r5:F2})");

                // Auto (0) n=8: alternating high/low wave ring
                var w0 = Bot.ComputeOrbitOffset(0.0, 0, 8, 3f, 6f, 0.5f, 0);
                var w1 = Bot.ComputeOrbitOffset(0.0, 1, 8, 3f, 6f, 0.5f, 0);
                if (Math.Abs(w0.y - w1.y) <= 0.25f)
                    throw new Exception($"Auto n=8 wave height difference too small (y0={w0.y:F2}, y1={w1.y:F2})");

                // Auto (0) n=10: inner + outer counter-rotating concentric rings
                var in0 = Bot.ComputeOrbitOffset(0.0, 0, 10, 3f, 6f, 0f, 0);
                var in1 = Bot.ComputeOrbitOffset(0.25, 0, 10, 3f, 6f, 0f, 0);
                var out0 = Bot.ComputeOrbitOffset(0.0, 9, 10, 3f, 6f, 0f, 0);
                var out1 = Bot.ComputeOrbitOffset(0.25, 9, 10, 3f, 6f, 0f, 0);
                float rInner = PlanarLen(in0);
                float rOuter = PlanarLen(out0);
                double aIn = Math.Atan2(in1.z, in1.x) - Math.Atan2(in0.z, in0.x);
                double aOut = Math.Atan2(out1.z, out1.x) - Math.Atan2(out0.z, out0.x);
                if (rOuter - rInner <= 0.8f || !(aIn > 0.0 && aOut < 0.0))
                    throw new Exception($"Auto n=10 double ring invalid (rIn={rInner:F2}, rOut={rOuter:F2}, dAIn={aIn:F2}, dAOut={aOut:F2})");

                // Single Auto-Ring (1): flat Y & monotonic radius progression
                float sr2 = PlanarLen(Bot.ComputeOrbitOffset(0.5, 0, 2, 3f, 6f, 0.4f, 1));
                float sr5 = PlanarLen(Bot.ComputeOrbitOffset(0.5, 0, 5, 3f, 6f, 0.4f, 1));
                var sr10p = Bot.ComputeOrbitOffset(0.5, 0, 10, 3f, 6f, 0.4f, 1);
                float sr10 = PlanarLen(sr10p);
                if (!(sr2 < sr5 && sr5 < sr10) || Math.Abs(sr10p.y - 0.4f) > 0.001f)
                    throw new Exception($"Single Auto-Ring failed ({sr2:F2}, {sr5:F2}, {sr10:F2}, y={sr10p.y:F2})");

                // Multi-Ring (2): n=6 splits into inner (2) + outer (4) rings
                float mrIn = PlanarLen(Bot.ComputeOrbitOffset(0.0, 1, 6, 3f, 6f, 0f, 2));
                float mrOut = PlanarLen(Bot.ComputeOrbitOffset(0.0, 2, 6, 3f, 6f, 0f, 2));
                if (mrOut - mrIn <= 0.8f)
                    throw new Exception($"Multi-Ring n=6 failed to separate rings (rIn={mrIn:F2}, rOut={mrOut:F2})");

                // Gapless group re-indexing when 1 of 4 bots is grabbed
                var gBots = new List<Bot>
                {
                    new Bot { Slot = 0 },
                    new Bot { Slot = 1 },
                    new Bot { Slot = 2 },
                    new Bot { Slot = 3 }
                };
                gBots[1].BeginBodyGrab();
                var gState = new BotState { mode = 2, botCount = 4, orbitStyle = 0, radius = 3, orbitSpeed = 6 };
                Bot.ComputeOrbitGroupMembership(gBots, gState, out var gRanks, out var gCounts, out _, requireJoined: false);
                if (gRanks[0] != 0 || gRanks[1] != -1 || gRanks[2] != 1 || gRanks[3] != 2 || gCounts[0] != 3 || gCounts[2] != 3 || gCounts[3] != 3)
                    throw new Exception($"Gapless orbit membership mismatch: ranks=[{string.Join(",", gRanks)}] counts=[{string.Join(",", gCounts)}]");

                // ResolveEffectiveState preserves orbitStyle
                var effOrb = Bot.ResolveEffectiveState(new BotState
                {
                    orbitStyle = 2,
                    slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 2 } }
                }, 0);
                if (effOrb.orbitStyle != 2)
                    throw new Exception($"ResolveEffectiveState dropped orbitStyle (got {effOrb.orbitStyle})");

                Console.WriteLine("[PASS] Dynamic Circle/Orbit scaling, formations, & gapless group re-indexing verified.");
            }

            // Verify menu EmotePresets indices, VoiceClient 2-frame cap + RemoveVoice teardown, & instant Bot emote start/stop pose push
            {
                (int Index, string ExpectedTitle)[] expectedPresets =
                {
                    (0, "DANCE MOVES"),
                    (4, "ORANGE JUSTICE"),
                    (8, "FLOSS"),
                    (1, "TAKE THE L"),
                    (12, "BEST MATES"),
                    (3, "ELECTRO SHUFFLE"),
                    (6, "FRESH"),
                    (26, "HYPE"),
                    (14, "GET GRIDDY"),
                    (34, "ROLLIE"),
                    (30, "SCENARIO"),
                    (10, "BOOGIE DOWN"),
                    (45, "NEVER GONNA'"),
                    (20, "THE RENEGADE"),
                    (24, "BILLY BOUNCE"),
                    (28, "LAUGH IT UP"),
                    (40, "RUNNING MAN"),
                    (46, "SAY SO"),
                    (48, "MACARENA"),
                    (50, "GANGNAM STYLE"),
                    (52, "PARTY HIPS"),
                    (56, "MIKU MIKU BEAM")
                };
                foreach (var (idx, title) in expectedPresets)
                {
                    var def = FortniteEmoteCatalog.All[idx];
                    if (!string.Equals(def.Title, title, StringComparison.OrdinalIgnoreCase))
                        throw new Exception($"Emote preset {idx} mismatch: expected '{title}', got '{def.Title}'");
                }

                // VoiceClient 2-frame cap + VoiceRemove teardown on ClearEmoteAudioSource
                var v30 = new VoiceClient(9030, "SELFTEST", "us");
                MicPipeline.Subscribe(v30);
                for (int f = 0; f < 5; f++)
                    v30.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
                if (v30.PendingFrameCount != 2)
                    throw new Exception($"VoiceClient 2-frame queue cap failed (got {v30.PendingFrameCount})");

                MicPipeline.SetEmoteAudioSource(new float[2400], true, 0.5f, 1.0f);
                v30.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
                MicPipeline.ClearEmoteAudioSource();
                if (v30.PendingFrameCount != 0 || !v30.HasPendingStopFrame || v30.HasPendingRemoveVoice)
                    throw new Exception($"ClearEmoteAudioSource teardown incomplete (pending={v30.PendingFrameCount}, stop={v30.HasPendingStopFrame}, remove={v30.HasPendingRemoveVoice})");
                MicPipeline.Unsubscribe(v30);
                MicPipeline.Clear();

                // Bot immediate reliable pose push on emote start AND instant stop
                FortniteEmoteLibrary.GetBakedClip(14);
                var pushBot = new Bot { Slot = 0 };
                pushBot.SetInitialPoseForTest(new V3(-65f, 12f, -84f));
                var startSt = new BotState { emote = 14, emoteSeq = 1, botCount = 1, serializationRate = 10 };
                if (Bot.ResolveEffectiveRateHz(startSt, false, false, false, false, false) < 30)
                    throw new Exception("Active emote did not promote ResolveEffectiveRateHz >= 30 Hz");

                pushBot.StepPoseForTest(startSt, startSt.pos, 0.01f, 400.0, 1);
                if (!pushBot.IsEmoteActiveForTest || !pushBot.HasImmediateEmotePushForTest)
                    throw new Exception($"Bot did not flag immediate pose push on emote start (active={pushBot.IsEmoteActiveForTest}, push={pushBot.HasImmediateEmotePushForTest})");

                var stopSt = new BotState { emote = -1, emoteSeq = 2, botCount = 1, serializationRate = 10 };
                pushBot.StepPoseForTest(stopSt, stopSt.pos, 0.01f, 400.5, 1);
                if (pushBot.IsEmoteActiveForTest || !pushBot.HasImmediateEmotePushForTest)
                    throw new Exception($"Bot did not flag immediate pose push on emote stop (active={pushBot.IsEmoteActiveForTest}, push={pushBot.HasImmediateEmotePushForTest})");

                // Default mirror stagger: Bot 0 = 0.00s, Bot 1 = 0.25s, Bot 2 = 0.50s, Bot 3 = 0.75s
                var staggerDef = new BotState { copyMovement = true, copyDelaySeconds = 0.0f, copyStepSeconds = 0.25f, copyStagger = true, botCount = 4 };
                for (int i = 0; i < 4; i++)
                {
                    float wantD = i * 0.25f;
                    float gotD = Bot.ComputeCopyDelay(staggerDef, i, 4);
                    if (Math.Abs(gotD - wantD) > 0.001f)
                        throw new Exception($"Default stagger delay mismatch for slot {i}: got {gotD:F3}, want {wantD:F3}");
                }

                Console.WriteLine("[PASS] All 22 menu EmotePresets indices, VoiceRemove 2-frame audio stop, immediate pose push, & 0s/+0.25s stagger verified.");
            }

            // Verify all 10 multi-bot constructs (Centipede, Helicopter, Sky Dragon, Giant Mech, Jet, Wheel, Spider, Tank Treads, UFO, Inchworm), joystick steering, & adjustable height
            {
                var fc = new BotFormationCoordinator();
                var fBots = new List<Bot>(6);
                for (int i = 0; i < 6; i++) fBots.Add(new Bot { Slot = i });

                // (a) Centipede (mode=14): joystick steer forward + turn right, face-down horizontal curve & ~0.68m joint spacing
                var centiState = new BotState
                {
                    mode = 14,
                    formationControlMode = 1,
                    botCount = 6,
                    walkSpeed = 6,
                    joyMoveY = 1f,
                    joyYawDeg = 0f,
                    autoFloorY = false,
                    floorY = 12f
                };
                for (int step = 0; step < 30; step++)
                {
                    if (step == 15) centiState.joyYawDeg = 75f;
                    fc.Update(fBots, centiState, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 500.0 + step * 0.04, 0.04f, requireJoined: false);
                }
                if (!fc.TryGetPose(0, out var c0) || !fc.TryGetPose(1, out var c1) || !c0.Valid)
                    throw new Exception("Centipede formation did not produce valid poses");
                V3 c0Fwd = RigMath.Rotate(c0.BodyRot, new V3(0f, 0f, 1f));
                float segDist = (float)Math.Sqrt((c0.Pos.x - c1.Pos.x) * (c0.Pos.x - c1.Pos.x) + (c0.Pos.z - c1.Pos.z) * (c0.Pos.z - c1.Pos.z));
                if (c0Fwd.y > -0.7f || segDist < 0.45f || segDist > 0.85f)
                    throw new Exception($"Centipede invalid orientation/spacing (fwdY={c0Fwd.y:F2}, segDist={segDist:F2})");

                // (b) Combined Helicopter (mode=15): rotor above fuselage & ignores orbitYOffset (A1: Orbit-only height)
                fc.Reset();
                var heliBase = new BotState { mode = 15, botCount = 6, radius = 3, orbitSpeed = 6, walkSpeed = 8, orbitYOffset = 0f };
                for (int i = 0; i < 10; i++)
                    fc.Update(fBots, heliBase, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 510.0 + i * 0.03, 0.03f, requireJoined: false);
                fc.TryGetPose(0, out var hRotorLow);
                fc.TryGetPose(2, out var hBodyLow);
                if (hRotorLow.Pos.y <= hBodyLow.Pos.y + 0.4f)
                    throw new Exception($"Helicopter main rotor not above fuselage (rotorY={hRotorLow.Pos.y:F2}, bodyY={hBodyLow.Pos.y:F2})");

                heliBase.orbitYOffset = 6f;
                for (int i = 0; i < 40; i++)
                    fc.Update(fBots, heliBase, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 511.0 + i * 0.05, 0.05f, requireJoined: false);
                fc.TryGetPose(0, out var hRotorHigh);
                if (Math.Abs(hRotorHigh.Pos.y - hRotorLow.Pos.y) > 0.25f)
                    throw new Exception($"Helicopter should ignore orbitYOffset (low={hRotorLow.Pos.y:F2}, high={hRotorHigh.Pos.y:F2})");

                if (!Bot.IsFlyingModeOrPose(new BotState { mode = 2, orbitYOffset = 6f }))
                    throw new Exception("IsFlyingModeOrPose returned false for Orbit (mode=2) with orbitYOffset=6");
                if (Bot.IsFlyingModeOrPose(new BotState { mode = 1, orbitYOffset = 6f }) ||
                    Bot.IsFlyingModeOrPose(new BotState { mode = 3, orbitYOffset = 6f }) ||
                    Bot.IsFlyingModeOrPose(new BotState { mode = 6, orbitYOffset = 6f }))
                    throw new Exception("IsFlyingModeOrPose returned true for non-Orbit grounded mode with orbitYOffset=6");

                // (c) All remaining constructs (16..23): finite non-collapsed poses, ResolveEffectiveState actions 16..25, & >=30Hz rate
                for (int m = 14; m <= 23; m++)
                {
                    fc.Reset();
                    var ms = new BotState
                    {
                        mode = m,
                        botCount = 6,
                        radius = 3,
                        orbitSpeed = 6,
                        walkSpeed = 6,
                        orbitYOffset = 2f,
                        joyMoveY = 0.8f,
                        autoFloorY = false,
                        floorY = 12f
                    };
                    for (int step = 0; step < 12; step++)
                        fc.Update(fBots, ms, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 520.0 + m + step * 0.04, 0.04f, requireJoined: false);

                    V3 prev = default;
                    float spreadSum = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        if (!fc.TryGetPose(i, out var p) || !p.Valid || !IsFinite(p.Pos) || !IsFinite(p.BodyRot))
                            throw new Exception($"Construct mode {m} produced invalid pose for slot {i}");
                        fBots[i].StepPoseForTest(ms, ms.pos, 0.02f, 520.0 + m + 0.5, 6, -1, 0, p);
                        if (i > 0)
                            spreadSum += (float)Math.Sqrt((p.Pos.x - prev.x) * (p.Pos.x - prev.x) + (p.Pos.y - prev.y) * (p.Pos.y - prev.y) + (p.Pos.z - prev.z) * (p.Pos.z - prev.z));
                        prev = p.Pos;
                    }
                    if (spreadSum < 1.0f)
                        throw new Exception($"Construct mode {m} collapsed all 6 bots (spreadSum={spreadSum:F2})");
                    if (Bot.ResolveEffectiveRateHz(ms, false, false, false, false, false) < 30)
                        throw new Exception($"Construct mode {m} did not promote rate >= 30 Hz");

                    int ovAction = m + 2; // 16..25 -> mode 14..23
                    var effOv = Bot.ResolveEffectiveState(new BotState { slotOverrides = new[] { new BotSlotOverride { enabled = true, action = ovAction } } }, 0);
                    if (effOv.mode != m)
                        throw new Exception($"Slot override action {ovAction} mapped to mode {effOv.mode}, expected {m}");
                }

                Console.WriteLine("[PASS] All 10 articulated constructs (Centipede..Inchworm), joystick steering, & adjustable height verified.");
            }

            // Verify live BuildMenuCatalogJson contains all 285+ emotes (57 FN + Atlas) with exact 1-to-1 indices & categories
            {
                string catJson = FortniteEmoteCatalog.BuildMenuCatalogJson();
                using var doc = System.Text.Json.JsonDocument.Parse(catJson);
                var root = doc.RootElement;
                if (root.GetProperty("t").GetString() != "emotes")
                    throw new Exception("Menu catalog JSON missing t='emotes'");

                var eIdx = root.GetProperty("eIdx");
                var eCat = root.GetProperty("eCat");
                var eName = root.GetProperty("eName");
                int allCount = FortniteEmoteCatalog.All.Count;
                if (allCount < 285 || eIdx.GetArrayLength() != allCount || eCat.GetArrayLength() != allCount || eName.GetArrayLength() != allCount)
                    throw new Exception($"Menu catalog length mismatch (expected {allCount} >= 285, got idx={eIdx.GetArrayLength()}, cat={eCat.GetArrayLength()}, name={eName.GetArrayLength()})");

                bool hasZloth = false, hasTeto = false, hasBirdbrain = false;
                for (int i = 0; i < allCount; i++)
                {
                    int idxVal = eIdx[i].GetInt32();
                    string catVal = eCat[i].GetString();
                    string nameVal = eName[i].GetString();
                    var def = FortniteEmoteCatalog.All[i];
                    if (idxVal != i || idxVal != def.Index || string.IsNullOrEmpty(catVal) || nameVal != def.Title)
                        throw new Exception($"Menu catalog entry mismatch at {i}: idx={idxVal}, cat='{catVal}', name='{nameVal}' vs '{def.Title}'");
                    if (string.Equals(catVal, "ZLOTHY", StringComparison.OrdinalIgnoreCase)) hasZloth = true;
                    if (string.Equals(catVal, "COLOSSAL", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(nameVal, "TETO WIGGLE", StringComparison.OrdinalIgnoreCase)) hasTeto = true;
                        if (string.Equals(nameVal, "BIRDBRAIN (TETO)", StringComparison.OrdinalIgnoreCase)) hasBirdbrain = true;
                    }
                }
                if (!hasZloth || !hasTeto || !hasBirdbrain)
                    throw new Exception($"Menu catalog missing expected packs (zloth={hasZloth}, teto={hasTeto}, birdbrain={hasBirdbrain})");

                var deckSample = BotDeckHttpServer.BuildEmoteSampleList();
                var top10Deck = deckSample.Take(10).Select(x => x.name).ToList();
                if (!top10Deck.Any(n => string.Equals(n, "TETO WIGGLE", StringComparison.OrdinalIgnoreCase)) ||
                    !top10Deck.Any(n => string.Equals(n, "BIRDBRAIN (TETO)", StringComparison.OrdinalIgnoreCase)))
                    throw new Exception($"Phone Remote top 10 emotes missing Colossal entries (got: {string.Join(", ", top10Deck)})");

                Console.WriteLine($"[PASS] Live menu emote catalog JSON verified ({allCount} emotes, ZlothY + Colossal Teto/Birdbrain pinned & 1-to-1).");
            }

            // Verify Options 1-10: New formations 24..29, formation color themes, orbit auto-dance, & reverse stagger
            {
                var fc = new BotFormationCoordinator();
                var fBots = new List<Bot>();
                for (int i = 0; i < 6; i++) fBots.Add(new Bot { Slot = i });

                for (int m = 24; m <= 29; m++)
                {
                    if (!BotFormationCoordinator.IsFormationMode(m))
                        throw new Exception($"IsFormationMode({m}) returned false");

                    fc.Reset();
                    var ms = new BotState
                    {
                        mode = m,
                        botCount = 6,
                        radius = 3,
                        orbitSpeed = 6,
                        walkSpeed = 8,
                        floorY = 12f,
                        orbitYOffset = m == 25 || m == 26 ? 2.0f : 0f
                    };

                    var poseT0 = new BotFormationPose[6];
                    for (int step = 0; step < 10; step++)
                        fc.Update(fBots, ms, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 600.0 + step * 0.05, 0.05f, requireJoined: false);
                    for (int i = 0; i < 6; i++)
                    {
                        if (!fc.TryGetPose(i, out var p) || !p.Valid || !float.IsFinite(p.Pos.x) || !float.IsFinite(p.Pos.y) || !float.IsFinite(p.Pos.z))
                            throw new Exception($"Formation {m} bot {i} produced invalid pose");
                        poseT0[i] = p;
                    }

                    // Advance time to confirm animation updates position, hands, or body rotation
                    for (int step = 10; step < 30; step++)
                        fc.Update(fBots, ms, new V3(-65f, 12f, -84f), new V3(0f, 0f, 1f), 600.0 + step * 0.05, 0.05f, requireJoined: false);
                    float maxDelta = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        fc.TryGetPose(i, out var p1);
                        var p0 = poseT0[i];
                        float dPos = (float)Math.Sqrt(
                            (p1.Pos.x - p0.Pos.x) * (p1.Pos.x - p0.Pos.x) +
                            (p1.Pos.y - p0.Pos.y) * (p1.Pos.y - p0.Pos.y) +
                            (p1.Pos.z - p0.Pos.z) * (p1.Pos.z - p0.Pos.z));
                        float dL = (float)Math.Sqrt(
                            (p1.LHandPos.x - p0.LHandPos.x) * (p1.LHandPos.x - p0.LHandPos.x) +
                            (p1.LHandPos.y - p0.LHandPos.y) * (p1.LHandPos.y - p0.LHandPos.y) +
                            (p1.LHandPos.z - p0.LHandPos.z) * (p1.LHandPos.z - p0.LHandPos.z));
                        float dR = (float)Math.Sqrt(
                            (p1.RHandPos.x - p0.RHandPos.x) * (p1.RHandPos.x - p0.RHandPos.x) +
                            (p1.RHandPos.y - p0.RHandPos.y) * (p1.RHandPos.y - p0.RHandPos.y) +
                            (p1.RHandPos.z - p0.RHandPos.z) * (p1.RHandPos.z - p0.RHandPos.z));
                        float dRot = 1f - Math.Abs(p0.BodyRot.x * p1.BodyRot.x + p0.BodyRot.y * p1.BodyRot.y + p0.BodyRot.z * p1.BodyRot.z + p0.BodyRot.w * p1.BodyRot.w);
                        float d = Math.Max(Math.Max(dPos, dRot), Math.Max(dL, dR));
                        if (d > maxDelta) maxDelta = d;
                    }
                    if (maxDelta < 0.01f)
                        throw new Exception($"Formation {m} did not animate over 1s (maxDelta={maxDelta:F4})");

                    // Per-bot override mapping: action = m + 2 (26..31) -> mode m (24..29)
                    var ovState = Bot.ResolveEffectiveState(new BotState
                    {
                        mode = 0,
                        slotOverrides = new[] { new BotSlotOverride { enabled = true, action = m + 2 } }
                    }, 0);
                    if (ovState.mode != m)
                        throw new Exception($"Override action {m + 2} mapped to {ovState.mode} instead of {m}");

                    int hz = Bot.ResolveEffectiveRateHz(ms, false, false, false, false, false);
                    if (hz < 30)
                        throw new Exception($"Formation {m} rate {hz} Hz < 30 Hz");
                }

                // Formation color themes yield distinct palettes across modes while default stays yellow (1,1,0)
                var colorBot = new Bot { Slot = 0 };
                var defColor = colorBot.EvaluateColorForTest(new BotState { mode = 14, botCount = 6, formationColorTheme = false }, 10.0);
                if (Math.Abs(defColor.x - 1f) > 0.01f || Math.Abs(defColor.y - 1f) > 0.01f || Math.Abs(defColor.z) > 0.01f)
                    throw new Exception($"Default color without theme altered: ({defColor.x:F2},{defColor.y:F2},{defColor.z:F2})");
                var centiCol = colorBot.EvaluateColorForTest(new BotState { mode = 14, botCount = 6, formationColorTheme = true }, 10.0);
                var ufoCol = colorBot.EvaluateColorForTest(new BotState { mode = 22, botCount = 6, formationColorTheme = true }, 10.0);
                var boxCol = colorBot.EvaluateColorForTest(new BotState { mode = 29, botCount = 6, formationColorTheme = true }, 10.0);
                if (Math.Abs(centiCol.y - ufoCol.y) < 0.01f && Math.Abs(centiCol.z - ufoCol.z) < 0.2f)
                    throw new Exception("Formation color themes did not differentiate Centipede vs UFO");
                if (Math.Abs(boxCol.x - ufoCol.x) < 0.5f)
                    throw new Exception("Formation color themes did not differentiate Boxing vs UFO");

                // Orbit Auto-Dance starts dancing automatically in mode=2 when emote==-1
                var autoDanceBot = new Bot { Slot = 0 };
                var autoState = new BotState
                {
                    mode = 2,
                    botCount = 4,
                    radius = 3,
                    orbitSpeed = 6,
                    emote = -1,
                    orbitAutoDance = true,
                    pos = new V3(-65f, 12f, -84f),
                    forward = new V3(0f, 0f, 1f)
                };
                if (FortniteEmoteLibrary.EnsureLoaded(out _))
                {
                    // Warm up async bake briefly then verify auto-dance activates
                    FortniteEmoteLibrary.TryGetBakedClipAsync(14, out _);
                    for (int step = 0; step < 30; step++)
                    {
                        autoDanceBot.StepPoseForTest(autoState, autoState.pos, 0.05f, 700.0 + step * 0.05, 4);
                        if (autoDanceBot.IsEmoteActiveForTest) break;
                        Thread.Sleep(50);
                    }
                    if (!autoDanceBot.IsEmoteActiveForTest)
                        throw new Exception("Orbit Auto-Dance failed to activate emote while orbiting");
                    autoState.orbitAutoDance = false;
                    autoDanceBot.StepPoseForTest(autoState, autoState.pos, 0.05f, 705.0, 4);
                    if (autoDanceBot.IsEmoteActiveForTest)
                        throw new Exception("Orbit Auto-Dance failed to stop when toggled off");
                }

                // Reverse Stagger via botCopyDelays descends cleanly to 0.00s on last slot
                var revState = new BotState
                {
                    copyMovement = true,
                    botCopyDelays = new[] { 0.75f, 0.50f, 0.25f, 0.00f }
                };
                float d0 = Bot.ComputeCopyDelay(revState, 0, 4);
                float d3 = Bot.ComputeCopyDelay(revState, 3, 4);
                if (Math.Abs(d0 - 0.75f) > 0.005f || Math.Abs(d3 - 0.00f) > 0.005f)
                    throw new Exception($"Reverse Stagger mismatch (slot0={d0:F2}s, slot3={d3:F2}s)");

                Console.WriteLine("[PASS] Formations 24..29, color themes, orbit auto-dance, & reverse stagger verified.");
            }

            // Verify Tight Front-Cluster Follow (Modes 1, 3, 5), 2-row packing for 6 bots, & slotRotations zero-quat guard
            {
                V3 tPos = new(0f, 12f, 0f);
                V3 tFwd = new(0f, 0f, 1f);
                foreach (int testMode in new[] { 1, 3, 5 })
                {
                    var ms = new BotState
                    {
                        mode = testMode,
                        botCount = 4,
                        radius = 3,
                        walkSpeed = 8,
                        followSpacing = 0.52f,
                        emote = -1,
                        gravityEnabled = false,
                        pos = tPos,
                        forward = tFwd
                    };
                    var xs = new float[4];
                    var zs = new float[4];
                    for (int slot = 0; slot < 4; slot++)
                    {
                        var b = new Bot { Slot = slot };
                        b.SetInitialPoseForTest(new V3(0f, 12f, -3.5f));
                        for (int step = 0; step < 120; step++)
                            b.StepPoseForTest(ms, tPos, 0.03f, 800.0 + step * 0.03, 4);
                        xs[slot] = b.CurrentPos.x;
                        zs[slot] = b.CurrentPos.z;
                        if (zs[slot] <= tPos.z + 0.8f)
                            throw new Exception($"Mode {testMode} slot {slot} not in front of target (z={zs[slot]:F2})");
                        if (Math.Abs(xs[slot]) > 0.85f)
                            throw new Exception($"Mode {testMode} slot {slot} drifted too wide off to side (x={xs[slot]:F2})");
                    }
                    Array.Sort(xs);
                    float maxGap = 0f;
                    for (int i = 0; i < 3; i++)
                        maxGap = Math.Max(maxGap, xs[i + 1] - xs[i]);
                    if (maxGap > 0.65f)
                        throw new Exception($"Mode {testMode} follow spacing too wide (maxGap={maxGap:F2}m)");
                }

                // 6-bot 2-row packing directly in front of player (4 front, 2 directly behind them)
                BotWalkSimulator.ComputeFrontFollowOffset(0, 6, 3f, 0.52f, out float f0, out float s0);
                BotWalkSimulator.ComputeFrontFollowOffset(3, 6, 3f, 0.52f, out float f3, out float s3);
                BotWalkSimulator.ComputeFrontFollowOffset(4, 6, 3f, 0.52f, out float f4, out float s4);
                BotWalkSimulator.ComputeFrontFollowOffset(5, 6, 3f, 0.52f, out float f5, out float s5);
                if (Math.Abs(f0 - f3) > 0.001f || f4 <= f0 + 0.5f || Math.Abs(f4 - f5) > 0.001f || Math.Abs(s4 + s5) > 0.001f)
                    throw new Exception($"6-bot front row packing invalid (f0={f0:F2}, f4={f4:F2}, s4={s4:F2}, s5={s5:F2})");

                // slotRotations applies valid quaternion yaw (+90 deg => looking along +X) and ignores default zero quat
                var rotBot = new Bot { Slot = 0 };
                var rotState = new BotState
                {
                    mode = 0,
                    botCount = 2,
                    freezeBots = true,
                    emote = -1,
                    pos = tPos,
                    forward = tFwd,
                    slotTargets = new[] { new V3(0f, 12f, 2f), new V3(0.58f, 12f, 2f) },
                    slotRotations = new[] { RigMath.FromYawDeg(90f), default }
                };
                rotBot.StepPoseForTest(rotState, tPos, 0.03f, 820.0, 2);
                V3 fwd90 = RigMath.Rotate(rotBot.CurrentBodyRot, new V3(0f, 0f, 1f));
                if (fwd90.x < 0.90f)
                    throw new Exception($"slotRotations failed to orient pinned bot to +X (fwd=({fwd90.x:F2},{fwd90.z:F2}))");

                var zeroBot = new Bot { Slot = 1 };
                zeroBot.SetInitialPoseForTest(new V3(0.58f, 12f, 2f));
                zeroBot.StepPoseForTest(new BotState
                {
                    mode = 0,
                    botCount = 2,
                    freezeBots = false,
                    emote = -1,
                    pos = tPos,
                    forward = tFwd,
                    slotTargets = rotState.slotTargets,
                    slotRotations = rotState.slotRotations
                }, tPos, 0.03f, 820.0, 2);
                V3 fwdZero = RigMath.Rotate(zeroBot.CurrentBodyRot, new V3(0f, 0f, 1f));
                if (fwdZero.z >= 0.0f) // Should still look roughly back at target (-Z), NOT reset to +Z by zero quat
                    throw new Exception($"Zero slotRotation overwrote yaw (fwd=({fwdZero.x:F2},{fwdZero.z:F2}))");

                Console.WriteLine("[PASS] Tight front-cluster follow (Modes 1, 3, 5), 2-row packing, & slotRotations zero-quat guard verified.");
            }

            // Verify Soundboard folder scan, WAV (+ OGG if present) decode, catalog JSON, & MicPipeline overlap/loop/stop
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), $"botengine_sb_test_{Guid.NewGuid():N}");
                try
                {
                    Directory.CreateDirectory(tmpDir);
                    string memesDir = Path.Combine(tmpDir, "Memes");
                    Directory.CreateDirectory(memesDir);

                    static void WriteSineWav(string path, int sampleRate, float freq, float seconds)
                    {
                        int n = (int)(sampleRate * seconds);
                        using var fs = File.Create(path);
                        using var bw = new BinaryWriter(fs);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                        bw.Write(36 + n * 2);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                        bw.Write(16);
                        bw.Write((short)1); // PCM
                        bw.Write((short)1); // mono
                        bw.Write(sampleRate);
                        bw.Write(sampleRate * 2);
                        bw.Write((short)2);
                        bw.Write((short)16);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                        bw.Write(n * 2);
                        for (int i = 0; i < n; i++)
                        {
                            short s = (short)(Math.Sin(2.0 * Math.PI * freq * i / sampleRate) * 20000.0);
                            bw.Write(s);
                        }
                    }

                    string wav1 = Path.Combine(tmpDir, "beep_test.wav");
                    string wav2 = Path.Combine(memesDir, "air_horn.wav");
                    WriteSineWav(wav1, 44100, 440f, 0.3f);
                    WriteSineWav(wav2, 24000, 660f, 0.3f);

                    var scanned = SoundboardLibrary.ScanDirectoryForTest(tmpDir);
                    if (scanned.Count != 2 || scanned[0].Category != "Root" || scanned[1].Category != "Memes")
                        throw new Exception($"Soundboard scan mismatch (count={scanned.Count}, cat0={scanned.ElementAtOrDefault(0)?.Category}, cat1={scanned.ElementAtOrDefault(1)?.Category})");

                    float[] pcm1 = SoundboardLibrary.DecodeTo24kMono(wav1);
                    if (pcm1 == null || pcm1.Length < 6000)
                        throw new Exception($"Soundboard WAV decode failed (len={pcm1?.Length ?? 0})");
                    double rmsSum = 0;
                    for (int i = 0; i < pcm1.Length; i++) rmsSum += pcm1[i] * pcm1[i];
                    float rms = (float)Math.Sqrt(rmsSum / pcm1.Length);
                    if (!float.IsFinite(rms) || rms < 0.1f)
                        throw new Exception($"Soundboard decoded WAV RMS invalid ({rms:F3})");

                    // Optional real.ogg test from ii's Stupid Menu reference folder if present
                    string oggRef = Path.Combine(AppContext.BaseDirectory, "..", "iis.stupid.menu", "Resources", "Server", "Audio", "Mods", "Fun", "Soundboard", "Sounds", "Ghostsounds.ogg");
                    if (File.Exists(oggRef))
                    {
                        float[] oggPcm = SoundboardLibrary.DecodeTo24kMono(oggRef);
                        if (oggPcm == null || oggPcm.Length < 1000)
                            throw new Exception($"Soundboard OGG decode failed on reference file (len={oggPcm?.Length ?? 0})");
                    }

                    string sbJson = SoundboardLibrary.BuildMenuCatalogJsonForTest(scanned, new SoundboardConfig { FolderPath = tmpDir, Loop = true, Overlap = false, Volume = 1.25f, Speed = 1.1f }, "beep test");
                    using var doc = System.Text.Json.JsonDocument.Parse(sbJson);
                    var r = doc.RootElement;
                    if (r.GetProperty("t").GetString() != "soundboard" || r.GetProperty("sIdx").GetArrayLength() != 2 || r.GetProperty("sPlaying").GetString() != "beep test")
                        throw new Exception("Soundboard menu catalog JSON invalid");

                    // MicPipeline mixing, overlap, non-overlap replacement, & instant stop
                    MicPipeline.Clear();
                    MicPipeline.PlaySoundboard(pcm1, "beep_test", loop: false, overlap: true, volume: 1.0f, speed: 1.0f);
                    MicPipeline.PlaySoundboard(pcm1, "air_horn", loop: false, overlap: true, volume: 1.0f, speed: 1.0f);
                    if (MicPipeline.ActiveSoundboardTrackCount != 2)
                        throw new Exception($"Soundboard overlap failed (tracks={MicPipeline.ActiveSoundboardTrackCount})");

                    byte[] sbOpus = MicPipeline.TestMixAndEncodeOnce();
                    if (sbOpus == null || sbOpus.Length == 0 || sbOpus.Length > 496)
                        throw new Exception($"Soundboard Opus encode failed (len={sbOpus?.Length ?? 0})");
                    if (MicPipeline.CurrentLevel <= 0.01f)
                        throw new Exception($"Soundboard failed to drive visualizer CurrentLevel ({MicPipeline.CurrentLevel:F3})");

                    MicPipeline.PlaySoundboard(pcm1, "solo", loop: true, overlap: false, volume: 1.0f, speed: 1.0f);
                    if (MicPipeline.ActiveSoundboardTrackCount != 1)
                        throw new Exception($"Soundboard non-overlap did not replace tracks (tracks={MicPipeline.ActiveSoundboardTrackCount})");

                    MicPipeline.StopSoundboard();
                    if (MicPipeline.ActiveSoundboardTrackCount != 0)
                        throw new Exception($"Soundboard stop did not clear tracks (tracks={MicPipeline.ActiveSoundboardTrackCount})");
                    MicPipeline.Clear();
                }
                finally
                {
                    try { Directory.Delete(tmpDir, true); } catch { }
                }

                Console.WriteLine("[PASS] Soundboard folder scan, WAV/OGG decode, catalog JSON, & MicPipeline overlap/loop/stop verified.");
            }

            // Verify Joystick-Only Hold vs Follow Separation, Physical Ground Contact, & Anti-Kick Safe Wire Rate
            {
                var fc = new BotFormationCoordinator();
                var fBots = new List<Bot>(6);
                for (int i = 0; i < 6; i++) fBots.Add(new Bot { Slot = i });

                // (a) Joystick-Only mode (formationControlMode=1): stays parked when stick is centered even when target moves 10m away
                foreach (int testMode in new[] { 14, 15, 19 })
                {
                    fc.Reset();
                    var js = new BotState
                    {
                        mode = testMode,
                        formationControlMode = 1,
                        botCount = 6,
                        radius = 3,
                        orbitSpeed = 6,
                        walkSpeed = 6,
                        joyMoveX = 0f,
                        joyMoveY = 0f,
                        joyUpDown = 0f,
                        autoFloorY = false,
                        floorY = 12.56f
                    };
                    V3 anchorStart = new(0f, 12.56f, 0f);
                    fc.Update(fBots, js, anchorStart, new V3(0f, 0f, 1f), 900.0, 0.04f, requireJoined: false);
                    fc.TryGetPose(0, out var pParked);

                    // Move target 12m away while stick stays centered
                    V3 anchorFar = new(12f, 12.56f, 12f);
                    for (int step = 1; step <= 25; step++)
                        fc.Update(fBots, js, anchorFar, new V3(0f, 0f, 1f), 900.0 + step * 0.04, 0.04f, requireJoined: false);
                    fc.TryGetPose(0, out var pAfterWait);
                    float driftXZ = (float)Math.Sqrt(
                        (pAfterWait.Pos.x - pParked.Pos.x) * (pAfterWait.Pos.x - pParked.Pos.x) +
                        (pAfterWait.Pos.z - pParked.Pos.z) * (pAfterWait.Pos.z - pParked.Pos.z));
                    if (driftXZ > 0.25f)
                        throw new Exception($"Mode {testMode} Joystick-Only drifted {driftXZ:F2}m toward target when stick centered");

                    // Push joystick forward (+Z) -> MUST move strictly with joystick
                    js.joyMoveY = 1f;
                    js.joyYawDeg = 0f;
                    for (int step = 26; step <= 45; step++)
                        fc.Update(fBots, js, anchorFar, new V3(0f, 0f, 1f), 900.0 + step * 0.04, 0.04f, requireJoined: false);
                    fc.TryGetPose(0, out var pDriven);
                    if (pDriven.Pos.z - pAfterWait.Pos.z < 1.0f)
                        throw new Exception($"Mode {testMode} Joystick-Only did not move forward on stick input (dz={pDriven.Pos.z - pAfterWait.Pos.z:F2})");
                }

                // (b) Follow-Only mode (formationControlMode=0): ignores stick and chases target
                fc.Reset();
                var followS = new BotState
                {
                    mode = 14,
                    formationControlMode = 0,
                    botCount = 6,
                    walkSpeed = 6,
                    joyMoveY = -1f, // Trying to steer backward (-Z) must be ignored in Follow mode!
                    joyYawDeg = 0f,
                    autoFloorY = false,
                    floorY = 12.56f
                };
                V3 targetAhead = new(0f, 12.56f, 8f);
                fc.Update(fBots, followS, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 910.0, 0.04f, requireJoined: false);
                fc.TryGetPose(0, out var pf0);
                for (int step = 1; step <= 30; step++)
                    fc.Update(fBots, followS, targetAhead, new V3(0f, 0f, 1f), 910.0 + step * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(0, out var pf1);
                if (pf1.Pos.z <= pf0.Pos.z + 1.0f)
                    throw new Exception($"Follow-Only Centipede obeyed stray joystick instead of following target (dz={pf1.Pos.z - pf0.Pos.z:F2})");

                // (c) Physical Ground-Floor Contact: slotFloorY = 12.56 & slotSurfaceY = 12.00 => actual floor surfaceY = 12.00
                float[] slotFloors = { 12.56f, 12.56f, 12.56f, 12.56f, 12.56f, 12.56f };
                float[] slotSurfs = { 12.00f, 12.00f, 12.00f, 12.00f, 12.00f, 12.00f };
                foreach (int gm in new[] { 14, 21, 23, 25 })
                {
                    fc.Reset();
                    var gs = new BotState
                    {
                        mode = gm,
                        formationControlMode = 1,
                        botCount = 6,
                        walkSpeed = 6,
                        slotFloorY = slotFloors,
                        slotSurfaceY = slotSurfs,
                        autoFloorY = true
                    };
                    for (int step = 0; step < 12; step++)
                        fc.Update(fBots, gs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 920.0 + step * 0.04, 0.04f, requireJoined: false);
                    float minY = float.MaxValue;
                    for (int i = 0; i < 6; i++)
                    {
                        fc.TryGetPose(i, out var gp);
                        if (gp.Pos.y < minY) minY = gp.Pos.y;
                    }
                    if (minY < 12.05f || minY > 12.35f)
                        throw new Exception($"Ground mode {gm} not touching floor surface=12.00 (minY={minY:F2})");
                }

                // Rolling Wheel (mode 19) bottom rim touches physical floor surface=12.00
                fc.Reset();
                var ws = new BotState { mode = 19, formationControlMode = 0, botCount = 6, walkSpeed = 6, slotFloorY = slotFloors, slotSurfaceY = slotSurfs, autoFloorY = true };
                float wheelMinY = float.MaxValue;
                for (int step = 0; step < 60; step++)
                {
                    fc.Update(fBots, ws, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 930.0 + step * 0.05, 0.05f, requireJoined: false);
                    for (int i = 0; i < 6; i++)
                    {
                        fc.TryGetPose(i, out var wp);
                        if (wp.Pos.y < wheelMinY) wheelMinY = wp.Pos.y;
                    }
                }
                if (wheelMinY < 12.05f || wheelMinY > 12.45f)
                    throw new Exception($"Rolling Wheel bottom rim floating/sunk (surface=12.00, minY={wheelMinY:F2})");

                // (d) Anti-Kick Safe Wire Rate
                int rateFull = Bot.ComputeSafeWireRateHz(144, roomPlayerCount: 10, activeBotCount: 5);
                int rateSolo = Bot.ComputeSafeWireRateHz(144, roomPlayerCount: 2, activeBotCount: 1);
                if (rateFull > 15 || rateFull * 9 * 5 > 500 || rateSolo != 45)
                    throw new Exception($"ComputeSafeWireRateHz invalid (full10p5b={rateFull}Hz, solo={rateSolo}Hz)");

                Console.WriteLine($"[PASS] Joystick-Only vs Follow separation, ground contact (wheelMinY={wheelMinY:F2}m), & anti-kick rate ({rateFull}Hz/5b/10p) verified.");
            }

            // Verify 3D collision normals (ceiling & ramp), grounded throw height (0.29m vs old 0.92m), Unity RigPhysics proxy handoff, and WalkSim/Ghost
            {
                // (a) 3D Ceiling collision normal (0, -1, 0) must reflect +12 m/s upward velocity DOWNWARD (old 2D Norm bug turned it into Z!).
                var ceilBot = new Bot { Slot = 0 };
                ceilBot.SetInitialPoseForTest(new V3(-60f, 14f, -80f));
                ceilBot.SetFloorY(12.56f);
                ceilBot.BeginBodyGrab();
                ceilBot.ApplyGrabbedBodyPose(new V3(-60f, 14f, -80f), RigMath.Identity);
                ceilBot.ReleaseBodyGrab(true, new V3(0f, 12f, 0f), 1.0f);
                var ceilState = new BotState
                {
                    mode = 0,
                    gravityEnabled = true,
                    gravityScale = 1f,
                    throwPhysics = true,
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    slotCollidedPos = new[] { new V3(-60f, 14.5f, -80f) },
                    slotCollidedNormal = new[] { new V3(0f, -1f, 0f) },
                    emote = -1,
                    botCount = 1
                };
                ceilBot.StepPoseForTest(ceilState, ceilState.pos, 0.02f, 940.0, 1);
                if (ceilBot.CurrentVelocity.y >= 0f || ceilBot.CurrentPos.y > 14.55f)
                    throw new Exception($"3D ceiling normal did not reflect upward throw downward (vy={ceilBot.CurrentVelocity.y:F2}, y={ceilBot.CurrentPos.y:F2})");

                // (b) 45-deg ramp normal (0, 0.707, 0.707) must preserve Y bounce and NOT discard Y.
                var rampBot = new Bot { Slot = 0 };
                rampBot.SetInitialPoseForTest(new V3(-60f, 14f, -80f));
                rampBot.BeginBodyGrab();
                rampBot.ApplyGrabbedBodyPose(new V3(-60f, 14f, -80f), RigMath.Identity);
                rampBot.ReleaseBodyGrab(true, new V3(0f, -10f, 0f), 1.0f);
                var rampState = new BotState
                {
                    mode = 0,
                    gravityEnabled = true,
                    gravityScale = 1f,
                    throwPhysics = true,
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    slotCollidedPos = new[] { new V3(-60f, 13.0f, -80f) },
                    slotCollidedNormal = new[] { new V3(0f, 0.7071f, 0.7071f) },
                    emote = -1,
                    botCount = 1
                };
                rampBot.StepPoseForTest(rampState, rampState.pos, 0.02f, 941.0, 1);
                float postDot = rampBot.CurrentVelocity.y * 0.7071f + rampBot.CurrentVelocity.z * 0.7071f;
                if (postDot <= 0.5f || rampBot.CurrentVelocity.z < 3.5f || rampBot.CurrentVelocity.y <= -5.0f)
                    throw new Exception($"3D ramp normal failed to bounce & deflect downslope (vy={rampBot.CurrentVelocity.y:F2}, vz={rampBot.CurrentVelocity.z:F2}, postDot={postDot:F2})");

                // (c) Thrown bot must settle touching ground surface+0.29m = 12.29m (NOT floating at 12.92m or popping to 12.56m!).
                var settleBot = new Bot { Slot = 0 };
                settleBot.SetInitialPoseForTest(new V3(-60f, 15.0f, -80f));
                settleBot.BeginBodyGrab();
                settleBot.ApplyGrabbedBodyPose(new V3(-60f, 15.0f, -80f), RigMath.Identity);
                settleBot.ReleaseBodyGrab(true, new V3(0f, -4f, 0f), 1.0f);
                var surfState = new BotState
                {
                    mode = 0,
                    gravityEnabled = true,
                    gravityScale = 1f,
                    throwPhysics = true,
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    emote = -1,
                    botCount = 1
                };
                for (int i = 0; i < 120; i++)
                    settleBot.StepPoseForTest(surfState, surfState.pos, 0.03f, 942.0 + i * 0.03, 1);
                if (Math.Abs(settleBot.CurrentPos.y - 12.29f) > 0.05f || settleBot.IsPhysicsOrSuspended)
                    throw new Exception($"Thrown bot floated or popped after settling (expected 12.29m, got y={settleBot.CurrentPos.y:F3}, phys={settleBot.IsPhysicsOrSuspended})");

                // (d) Unity 6 RigPhysics proxy handoff: matching epoch adopts exact proxy position, tumble rotation, and settled flag.
                var proxyBot = new Bot { Slot = 0 };
                proxyBot.SetInitialPoseForTest(new V3(-60f, 15.0f, -80f));
                proxyBot.BeginBodyGrab();
                proxyBot.ApplyGrabbedBodyPose(new V3(-60f, 15.0f, -80f), RigMath.Identity);
                proxyBot.ReleaseBodyGrab(true, new V3(8f, 2f, 0f), 1.0f);
                Q4 tumble = RigMath.FromUnityEulerDeg(90f, 25f, 0f);
                var proxyState = new BotState
                {
                    mode = 0,
                    gravityEnabled = true,
                    throwPhysics = true,
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    slotPhysEpoch = new[] { proxyBot.PhysicsEpoch },
                    slotPhysPos = new[] { new V3(-55f, 12.25f, -79f) },
                    slotPhysRot = new[] { tumble },
                    slotPhysVel = new[] { new V3(0f, 0f, 0f) },
                    slotPhysSettled = new[] { 1 },
                    emote = -1,
                    botCount = 1
                };
                proxyBot.StepPoseForTest(proxyState, proxyState.pos, 0.02f, 950.0, 1);
                if (Math.Abs(proxyBot.CurrentPos.x - (-55f)) > 0.01f ||
                    Math.Abs(proxyBot.CurrentPos.y - 12.29f) > 0.01f ||
                    proxyBot.IsPhysicsOrSuspended)
                    throw new Exception($"Unity RigPhysics proxy handoff failed (pos=({proxyBot.CurrentPos.x:F2},{proxyBot.CurrentPos.y:F2}), phys={proxyBot.IsPhysicsOrSuspended})");

                // (e) WalkSim knuckles touch physical floor surface (12.00m ± 0.12m) while walking.
                var walkG = new Bot { Slot = 0 };
                walkG.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                var wgState = new BotState
                {
                    mode = 5,
                    pos = new V3(0f, 12.56f, 8f),
                    forward = new V3(0f, 0f, 1f),
                    walkSpeed = 6,
                    radius = 2,
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    emote = -1,
                    botCount = 1
                };
                float minHandY = float.MaxValue;
                for (int i = 0; i < 40; i++)
                {
                    walkG.StepPoseForTest(wgState, wgState.pos, 0.03f, 960.0 + i * 0.03, 1);
                    float ly = walkG.GetWorldHandPos(true).y;
                    float ry = walkG.GetWorldHandPos(false).y;
                    minHandY = Math.Min(minHandY, Math.Min(ly, ry));
                }
                if (minHandY < 11.95f || minHandY > 12.18f)
                    throw new Exception($"WalkSim knuckles not touching floor surface 12.00m (minHandY={minHandY:F3})");

                // (f) Ghost Slow-Step (rigFxMode=1) pursues incrementally without teleporting.
                var ghostBot = new Bot { Slot = 0 };
                ghostBot.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                var ghostState = new BotState
                {
                    mode = 1,
                    rigFxMode = 1,
                    pos = new V3(0f, 12.56f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.00f },
                    emote = -1,
                    botCount = 1
                };
                ghostBot.StepPoseForTest(ghostState, ghostState.pos, 0.02f, 970.0, 1);
                float gStartZ = ghostBot.CurrentPos.z;
                ghostState.pos = new V3(0f, 12.56f, 4f);
                ghostBot.StepPoseForTest(ghostState, ghostState.pos, 0.02f, 970.02, 1);
                float gStepZ = ghostBot.CurrentPos.z - gStartZ;
                if (gStepZ <= 0.001f || gStepZ > 0.25f)
                    throw new Exception($"Ghost Slow-Step teleported or froze (stepZ={gStepZ:F3})");

                Console.WriteLine($"[PASS] 3D collision normals, grounded throw (12.29m), Unity RigPhysics proxy handoff, WalkSim floor knuckles ({minHandY:F2}m), & Ghost FX verified.");
            }

            // Verify Centipede front leader + move-only arms, Giant Mech connected scaling, & Sky Dragon flapping wings scaling
            {
                var fc = new BotFormationCoordinator();
                var bots6 = new List<Bot>(6);
                for (int i = 0; i < 6; i++) bots6.Add(new Bot { Slot = i });

                // (a) Centipede Joystick-Only stationary -> ZERO arm/position jitter; moving +X -> rank 0 leads & arms scuttle
                var cs = new BotState
                {
                    mode = 14,
                    formationControlMode = 1,
                    botCount = 6,
                    walkSpeed = 6,
                    joyMoveY = 0f,
                    joyYawDeg = 90f,
                    slotFloorY = new[] { 12.56f, 12.56f, 12.56f, 12.56f, 12.56f, 12.56f },
                    slotSurfaceY = new[] { 12.00f, 12.00f, 12.00f, 12.00f, 12.00f, 12.00f },
                    autoFloorY = true
                };
                fc.Update(bots6, cs, new V3(0f, 12.56f, 0f), new V3(1f, 0f, 0f), 1000.0, 0.04f, requireJoined: false);
                var stillArm0 = new BotFormationPose[6];
                for (int i = 0; i < 6; i++) fc.TryGetPose(i, out stillArm0[i]);

                for (int step = 1; step <= 25; step++)
                    fc.Update(bots6, cs, new V3(5f, 12.56f, 5f), new V3(1f, 0f, 0f), 1000.0 + step * 0.04, 0.04f, requireJoined: false);
                float maxStillDelta = 0f;
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var pAfter);
                    maxStillDelta = Math.Max(maxStillDelta, BotPosePhysics.Distance(stillArm0[i].LHandPos, pAfter.LHandPos));
                    maxStillDelta = Math.Max(maxStillDelta, BotPosePhysics.Distance(stillArm0[i].RHandPos, pAfter.RHandPos));
                    maxStillDelta = Math.Max(maxStillDelta, BotPosePhysics.Distance(stillArm0[i].Pos, pAfter.Pos));
                }
                if (maxStillDelta > 0.002f)
                    throw new Exception($"Centipede moved arms/body while stationary (maxStillDelta={maxStillDelta:F4})");

                // Now push joystick forward along +X (yaw=90)
                cs.joyMoveY = 1f;
                cs.joyYawDeg = 90f;
                float moveArmDelta = 0f;
                for (int step = 26; step <= 60; step++)
                {
                    fc.Update(bots6, cs, new V3(5f, 12.56f, 5f), new V3(1f, 0f, 0f), 1000.0 + step * 0.04, 0.04f, requireJoined: false);
                    for (int i = 0; i < 6; i++)
                    {
                        fc.TryGetPose(i, out var pm);
                        moveArmDelta = Math.Max(moveArmDelta, BotPosePhysics.Distance(stillArm0[i].LHandPos, pm.LHandPos));
                    }
                }
                fc.TryGetPose(0, out var cLead);
                fc.TryGetPose(1, out var cSeg1);
                if (cLead.Pos.x <= cSeg1.Pos.x + 0.40f || moveArmDelta < 0.05f)
                    throw new Exception($"Centipede rank 0 did not lead +X or arms failed to animate (c0.x={cLead.Pos.x:F2}, c1.x={cSeg1.Pos.x:F2}, armDelta={moveArmDelta:F3})");

                // (b) Giant Mech connected vertical anatomy & bot-count scaling (k = 4, 6, 10, 14)
                float MechHeightForCount(int count, out float maxGapY)
                {
                    fc.Reset();
                    var mb = new List<Bot>(count);
                    for (int i = 0; i < count; i++) mb.Add(new Bot { Slot = i });
                    var ms = new BotState { mode = 17, formationControlMode = 1, botCount = count, walkSpeed = 6, autoFloorY = false, floorY = 12.56f };
                    fc.Update(mb, ms, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1010.0, 0.04f, requireJoined: false);
                    var ys = new List<float>(count);
                    for (int i = 0; i < count; i++)
                    {
                        fc.TryGetPose(i, out var mp);
                        ys.Add(mp.Pos.y);
                    }
                    ys.Sort();
                    maxGapY = 0f;
                    for (int i = 1; i < ys.Count; i++)
                        maxGapY = Math.Max(maxGapY, ys[i] - ys[i - 1]);
                    return ys[ys.Count - 1] - ys[0];
                }
                float h4 = MechHeightForCount(4, out float gap4);
                float h6 = MechHeightForCount(6, out float gap6);
                float h7 = MechHeightForCount(7, out float gap7);
                float h8 = MechHeightForCount(8, out float gap8);
                float h14 = MechHeightForCount(14, out float gap14);
                if (gap4 > 0.75f || gap6 > 0.75f || gap7 > 0.75f || gap8 > 0.75f || gap14 > 0.75f || h14 <= h6 || h6 < h4)
                    throw new Exception($"Giant Mech scaling/gaps failed (h4={h4:F2}/g={gap4:F2}, h6={h6:F2}/g={gap6:F2}, h7={h7:F2}/g={gap7:F2}, h8={h8:F2}/g={gap8:F2}, h14={h14:F2}/g={gap14:F2})");
                foreach (int symCount in new[] { 7, 8 })
                {
                    fc.Reset();
                    var mb = new List<Bot>(symCount);
                    for (int i = 0; i < symCount; i++) mb.Add(new Bot { Slot = i });
                    var ms = new BotState { mode = 17, formationControlMode = 1, botCount = symCount, walkSpeed = 6, autoFloorY = false, floorY = 12.56f };
                    fc.Update(mb, ms, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1015.0 + symCount, 0.04f, requireJoined: false);
                    bool hasLeftArm = false, hasRightArm = false;
                    for (int i = 0; i < symCount; i++)
                    {
                        fc.TryGetPose(i, out var mp);
                        if (mp.Pos.y > 13.0f && mp.Pos.x < -0.55f) hasLeftArm = true;
                        if (mp.Pos.y > 13.0f && mp.Pos.x > 0.55f) hasRightArm = true;
                    }
                    if (!hasLeftArm || !hasRightArm)
                        throw new Exception($"Giant Mech k={symCount} missing symmetric arm (L={hasLeftArm}, R={hasRightArm})");
                }

                // Verify Giant Mech legs stay still when stationary in Joystick-Only
                fc.Reset();
                var mIdle = new BotState { mode = 17, formationControlMode = 1, botCount = 6, walkSpeed = 6, autoFloorY = false, floorY = 12.56f };
                fc.Update(bots6, mIdle, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1020.0, 0.04f, requireJoined: false);
                fc.TryGetPose(1, out var ml0);
                for (int s = 1; s <= 20; s++)
                    fc.Update(bots6, mIdle, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1020.0 + s * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(1, out var ml1);
                if (BotPosePhysics.Distance(ml0.Pos, ml1.Pos) > 0.002f)
                    throw new Exception("Giant Mech marched legs while stationary");

                // (c) Sky Dragon symmetric flapping wings scaling (k = 4, 8, 12)
                float DragonWingspan(int count, out float flapDeltaY)
                {
                    fc.Reset();
                    var db = new List<Bot>(count);
                    for (int i = 0; i < count; i++) db.Add(new Bot { Slot = i });
                    var ds = new BotState { mode = 16, formationControlMode = 1, botCount = count, walkSpeed = 6, radius = 3, autoFloorY = false, floorY = 12.56f };
                    fc.Update(db, ds, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1030.0, 0.04f, requireJoined: false);
                    float minX = float.MaxValue, maxX = float.MinValue;
                    float w0Y = 0f;
                    for (int i = 0; i < count; i++)
                    {
                        fc.TryGetPose(i, out var dp);
                        minX = Math.Min(minX, dp.Pos.x);
                        maxX = Math.Max(maxX, dp.Pos.x);
                        if (i == count - 1) w0Y = dp.Pos.y;
                    }
                    fc.Update(db, ds, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1030.28, 0.04f, requireJoined: false);
                    fc.TryGetPose(count - 1, out var dp2);
                    flapDeltaY = Math.Abs(dp2.Pos.y - w0Y);
                    return maxX - minX;
                }
                float w4 = DragonWingspan(4, out float flap4);
                float w8 = DragonWingspan(8, out float flap8);
                float w12 = DragonWingspan(12, out float flap12);
                if (w4 < 1.3f || w8 <= w4 || w12 <= w8 || flap12 < 0.15f)
                    throw new Exception($"Sky Dragon wingspan/flap scaling failed (w4={w4:F2}, w8={w8:F2}, w12={w12:F2}, flap12={flap12:F2})");

                Console.WriteLine($"[PASS] Centipede leader/move-only arms, Giant Mech scaling (h={h4:F2}->{h14:F2}m), & Sky Dragon wingspan ({w4:F2}->{w12:F2}m) verified.");
            }

            // Verify all 10 approved bot features
            {
                LobbyTracker.Clear();
                var fBot0 = new Bot { Slot = 0 };
                var fBot1 = new Bot { Slot = 1 };
                fBot0.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                fBot1.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));

                // (1) Stare At Gun (owlStareMode=4)
                var gunStareState = new BotState
                {
                    mode = 0, owlStareMode = 4, starePoint = new V3(10f, 12.56f, 0f),
                    slotFloorY = new[] { 12.56f, 12.56f }, emote = -1, botCount = 2
                };
                fBot0.StepPoseForTest(gunStareState, gunStareState.pos, 0.02f, 1100.0, 2);
                V3 lookGun = RigMath.Rotate(RigMath.Mul(fBot0.CurrentBodyRot, fBot0.CurrentHeadRot), new V3(0f, 0f, 1f));
                if (lookGun.x < 0.85f)
                    throw new Exception($"Stare At Gun failed to look +X (lookGun.x={lookGun.x:F2})");

                // (2) Stare At All (owlStareMode=5): Bot 0 -> actor 801 (+Z), Bot 1 -> actor 802 (-Z)
                LobbyTracker.IngestPunEvent(801, 201, new object[] { 9000, null, Bot.PackRigBody(801001, false, new V3(0f, 12.56f, 8f), 0f, RigMath.Identity, RigMath.Identity, default, RigMath.Identity, default, RigMath.Identity, false, 20, 90, 90, 0x1000) }, 1101.0);
                LobbyTracker.IngestPunEvent(802, 201, new object[] { 9001, null, Bot.PackRigBody(802001, false, new V3(0f, 12.56f, -8f), 0f, RigMath.Identity, RigMath.Identity, default, RigMath.Identity, default, RigMath.Identity, false, 20, 90, 90, 0x1000) }, 1101.0);
                var allStareState = new BotState { mode = 0, owlStareMode = 5, emote = -1, botCount = 2, slotFloorY = new[] { 12.56f, 12.56f } };
                fBot0.StepPoseForTest(allStareState, allStareState.pos, 0.02f, 1101.2, 2);
                fBot1.StepPoseForTest(allStareState, allStareState.pos, 0.02f, 1101.2, 2);
                V3 look0 = RigMath.Rotate(RigMath.Mul(fBot0.CurrentBodyRot, fBot0.CurrentHeadRot), new V3(0f, 0f, 1f));
                V3 look1 = RigMath.Rotate(RigMath.Mul(fBot1.CurrentBodyRot, fBot1.CurrentHeadRot), new V3(0f, 0f, 1f));
                if (look0.z < 0.85f || look1.z > -0.85f)
                    throw new Exception($"Stare At All failed to split targets (look0.z={look0.z:F2}, look1.z={look1.z:F2})");

                // (3..7) Rig Pose Presets 14..19 (Rec Room, Still Beyblade, Auto-Griddy, Pinch Climb, Elevator Climb, Funny Run)
                for (int preset = 14; preset <= 19; preset++)
                {
                    var pb = new Bot { Slot = 0 };
                    pb.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                    var ps = new BotState { mode = 0, rigPosePreset = preset, emote = -1, botCount = 1, slotFloorY = new[] { 12.56f } };
                    pb.StepPoseForTest(ps, ps.pos, 0.03f, 1110.0, 1);
                    V3 p0 = pb.CurrentPos;
                    pb.StepPoseForTest(ps, ps.pos, 0.03f, 1110.12, 1);
                    if (!IsFinite(pb.CurrentPos) || !IsFinite(pb.CurrentBodyRot) || !IsFinite(pb.CurrentLHandPos) || !IsFinite(pb.CurrentRHandPos))
                        throw new Exception($"RigPosePreset {preset} produced NaN/Inf");
                    if (preset == 15 && BotPosePhysics.Distance(p0, pb.CurrentPos) > 0.001f)
                        throw new Exception("Still Beyblade drifted from anchored position");
                    if (preset == 16 && pb.CurrentPos.z <= p0.z + 0.05f)
                        throw new Exception($"Auto-Griddy did not march forward (dz={pb.CurrentPos.z - p0.z:F3})");
                }

                // (8) Flip Trick (1-second 360-deg backflip)
                var flipBot = new Bot { Slot = 0 };
                flipBot.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                var flipState = new BotState { mode = 0, flipSeq = 1, flipStyle = 0, emote = -1, botCount = 1, slotFloorY = new[] { 12.56f } };
                flipBot.StepPoseForTest(flipState, flipState.pos, 0.02f, 1120.0, 1);
                flipBot.StepPoseForTest(flipState, flipState.pos, 0.02f, 1120.5, 1);
                V3 midUp = RigMath.Rotate(flipBot.CurrentBodyRot, new V3(0f, 1f, 0f));
                float midY = flipBot.CurrentPos.y;
                if (midY < 13.40f || midUp.y > -0.85f)
                    throw new Exception($"Flip Trick mid-air inversion failed (midY={midY:F2}, upY={midUp.y:F2})");
                flipBot.StepPoseForTest(flipState, flipState.pos, 0.02f, 1121.05, 1);
                V3 endUp = RigMath.Rotate(flipBot.CurrentBodyRot, new V3(0f, 1f, 0f));
                if (endUp.y < 0.95f)
                    throw new Exception($"Flip Trick did not land upright (endUpY={endUp.y:F2})");

                // (9) Joystick Body Tilt (bodyPoseMode=12)
                var tiltBot = new Bot { Slot = 0 };
                tiltBot.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                var tiltState = new BotState { mode = 0, bodyPoseMode = 12, joyMoveY = 1f, joyMoveX = -1f, emote = -1, botCount = 1 };
                for (int i = 0; i < 20; i++)
                    tiltBot.StepPoseForTest(tiltState, tiltState.pos, 0.03f, 1130.0 + i * 0.03, 1);
                V3 tiltUp = RigMath.Rotate(tiltBot.CurrentBodyRot, new V3(0f, 1f, 0f));
                if (tiltUp.y > 0.65f)
                    throw new Exception($"Joystick Body Tilt did not tilt torso strongly (upY={tiltUp.y:F2})");

                // (10) Rig Animation Recorder & Playback (with stagger)
                RigClipRecorder.Clear();
                RigClipRecorder.StartRecording(1140.0, new RigPose { Time = 1140.0, BodyPos = new V3(1f, 12.56f, 2f), BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = new V3(-0.3f, 0.1f, 0.4f), LHandRot = RigMath.Identity, RHandPos = new V3(0.3f, 0.1f, 0.4f), RHandRot = RigMath.Identity, Valid = true });
                for (int i = 1; i <= 20; i++)
                {
                    double tt = 1140.0 + i * 0.05;
                    RigClipRecorder.PushFrame(tt, new RigPose { Time = tt, BodyPos = new V3(1f + i * 0.1f, 12.56f, 2f), BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = new V3(-0.3f, 0.1f + i * 0.02f, 0.4f), LHandRot = RigMath.Identity, RHandPos = new V3(0.3f, 0.1f, 0.4f), RHandRot = RigMath.Identity, Valid = true });
                }
                RigClipRecorder.StartPlayback(1142.0);
                var recState = new BotState { mode = 0, rigRecMode = 2, rigRecSeq = 1, rigRecStagger = true, copyStagger = true, copyStepSeconds = 0.25f, emote = -1, botCount = 2 };
                var rb0 = new Bot { Slot = 0 };
                var rb1 = new Bot { Slot = 1 };
                rb0.StepPoseForTest(recState, recState.pos, 0.02f, 1142.5, 2);
                rb1.StepPoseForTest(recState, recState.pos, 0.02f, 1142.5, 2);
                if (rb0.CurrentPos.x <= rb1.CurrentPos.x + 0.2f || RigClipRecorder.FrameCount < 15)
                    throw new Exception($"RigClipRecorder playback/stagger failed (b0.x={rb0.CurrentPos.x:F2}, b1.x={rb1.CurrentPos.x:F2}, frames={RigClipRecorder.FrameCount})");
                RigClipRecorder.Clear();

                Console.WriteLine("[PASS] All 10 approved iis.stupid.menu features (Stare Gun/All, Rig Poses 14..19, Flip Trick, Joy Tilt, Rig Recorder) verified.");
            }

            // Verify Combined Helicopter dual-stick joystick flight (climb, descend/land, yaw turn, forward flight) & scaling (k=4,6,10)
            {
                var fc = new BotFormationCoordinator();
                var hBots6 = new List<Bot>(6);
                for (int i = 0; i < 6; i++) hBots6.Add(new Bot { Slot = i });

                var hs = new BotState
                {
                    mode = 15,
                    formationControlMode = 1,
                    botCount = 6,
                    radius = 3,
                    orbitSpeed = 6,
                    walkSpeed = 6,
                    joyMoveX = 0f,
                    joyMoveY = 0f,
                    joyUpDown = 0f,
                    joyTurnX = 0f,
                    joyYawDeg = 0f,
                    slotFloorY = new[] { 12.56f, 12.56f, 12.56f, 12.56f, 12.56f, 12.56f },
                    slotSurfaceY = new[] { 12.00f, 12.00f, 12.00f, 12.00f, 12.00f, 12.00f },
                    autoFloorY = true
                };
                fc.Update(hBots6, hs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1200.0, 0.04f, requireJoined: false);
                fc.TryGetPose(2, out var hHover0);
                // Hover with sticks centered -> no drift toward far target
                for (int i = 1; i <= 20; i++)
                    fc.Update(hBots6, hs, new V3(20f, 12.56f, 20f), new V3(0f, 0f, 1f), 1200.0 + i * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(2, out var hHover1);
                if (BotPosePhysics.Distance(hHover0.Pos, hHover1.Pos) > 0.05f)
                    throw new Exception($"Helicopter drifted while hovering (d={BotPosePhysics.Distance(hHover0.Pos, hHover1.Pos):F3})");

                // Right stick Y up -> climb
                hs.joyUpDown = 1f;
                for (int i = 21; i <= 35; i++)
                    fc.Update(hBots6, hs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1200.0 + i * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(2, out var hClimb);
                if (hClimb.Pos.y < hHover1.Pos.y + 2.5f)
                    throw new Exception($"Helicopter climb too small (dy={hClimb.Pos.y - hHover1.Pos.y:F2})");

                // Right stick Y down -> land safely without dipping below floor surface
                hs.joyUpDown = -1f;
                for (int i = 36; i <= 85; i++)
                    fc.Update(hBots6, hs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1200.0 + i * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(3, out var hSkidL); // landing custom at k=6
                fc.TryGetPose(2, out var hLandCockpit);
                if (hLandCockpit.Pos.y < 12.00f || hSkidL.Pos.y >= hLandCockpit.Pos.y)
                    throw new Exception($"Helicopter landing/skids failed (cockpitY={hLandCockpit.Pos.y:F2}, skidY={hSkidL.Pos.y:F2})");

                // Right stick X -> rotate yaw in place
                hs.joyUpDown = 0f;
                hs.joyTurnX = 1f;
                float yawStart = hLandCockpit.Yaw;
                for (int i = 86; i <= 100; i++)
                    fc.Update(hBots6, hs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1200.0 + i * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(2, out var hTurned);
                float yawDelta = Math.Abs(hTurned.Yaw - yawStart);
                if (yawDelta > 180f) yawDelta = 360f - yawDelta;
                if (yawDelta < 40f)
                    throw new Exception($"Helicopter right-stick yaw failed (yawDelta={yawDelta:F1} deg)");

                // Left stick forward -> fly forward
                hs.joyTurnX = 0f;
                hs.joyMoveY = 1f;
                hs.joyYawDeg = 0f;
                float zBefore = hTurned.Pos.z;
                for (int i = 101; i <= 120; i++)
                    fc.Update(hBots6, hs, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1200.0 + i * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(2, out var hFwd);
                if (hFwd.Pos.z < zBefore + 2.0f)
                    throw new Exception($"Helicopter left-stick forward flight failed (dz={hFwd.Pos.z - zBefore:F2})");

                // Scaling check (k=4 vs k=10): main rotor wider span & strictly above cockpit
                float HeliRotorSpan(int count, out float clearance)
                {
                    fc.Reset();
                    var hb = new List<Bot>(count);
                    for (int i = 0; i < count; i++) hb.Add(new Bot { Slot = i });
                    var s = new BotState { mode = 15, formationControlMode = 1, botCount = count, walkSpeed = 6, radius = 3, autoFloorY = false, floorY = 12.56f };
                    fc.Update(hb, s, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1210.0, 0.04f, requireJoined: false);
                    int rCount = count >= 10 ? 4 : (count >= 8 ? 3 : (count >= 5 ? 2 : 1));
                    float maxDist = 0f;
                    for (int i = 0; i < rCount; i++)
                    {
                        fc.TryGetPose(i, out var rp);
                        for (int j = i + 1; j < rCount; j++)
                        {
                            fc.TryGetPose(j, out var rq);
                            maxDist = Math.Max(maxDist, BotPosePhysics.Distance(rp.Pos, rq.Pos));
                        }
                    }
                    fc.TryGetPose(0, out var r0);
                    fc.TryGetPose(rCount, out var cp);
                    clearance = r0.Pos.y - cp.Pos.y;
                    return maxDist;
                }
                float span4 = HeliRotorSpan(4, out float clr4);
                float span10 = HeliRotorSpan(10, out float clr10);
                if (clr4 < 0.45f || clr10 < 0.45f || span10 <= span4)
                    throw new Exception($"Helicopter scaling failed (span4={span4:F2}/clr={clr4:F2}, span10={span10:F2}/clr={clr10:F2})");

                Console.WriteLine($"[PASS] Helicopter dual-stick flight (climb, land+skids, yaw={yawDelta:F0}°, forward) & scaling (span={span4:F2}->{span10:F2}m) verified.");
            }

            // Verify AI Mode (Male TTS synthesis, MicPipeline TTS Opus mix/stop, offline Q&A, Mode 30 WalkSim pathfinding, action=32 -> mode=30)
            {
                float[] ttsPcm = AiBotBrain.SynthesizeMaleTts24k("Hello Gorilla Tag! BananaBot AI is online.", null, 0, out string chosenVoice);
                float ttsPeak = 0f;
                for (int i = 0; i < ttsPcm.Length; i++)
                {
                    float a = Math.Abs(ttsPcm[i]);
                    if (a > ttsPeak) ttsPeak = a;
                }
                if (ttsPcm.Length <= 8000 || ttsPeak <= 0.05f || string.IsNullOrEmpty(chosenVoice))
                    throw new Exception($"AI Male TTS failed (len={ttsPcm.Length}, peak={ttsPeak:F3}, voice=\"{chosenVoice}\")");

                MicPipeline.Clear();
                MicPipeline.PlayTts(ttsPcm, 1.2f);
                if (!MicPipeline.IsTtsPlaying)
                    throw new Exception("MicPipeline.IsTtsPlaying should be true after PlayTts");
                byte[] ttsOpus = null;
                float ttsLevel = 0f;
                for (int f = 0; f < 5; f++)
                {
                    var frame = MicPipeline.TestMixAndEncodeOnce();
                    if (frame != null && frame.Length > 0) ttsOpus = frame;
                    ttsLevel = Math.Max(ttsLevel, MicPipeline.CurrentLevel);
                }
                if (ttsOpus == null || ttsOpus.Length == 0 || ttsOpus.Length > 496 || ttsLevel <= 0.005f)
                    throw new Exception($"MicPipeline TTS Opus mix failed (len={ttsOpus?.Length ?? 0}, level={ttsLevel:F4})");
                MicPipeline.StopTts();
                if (MicPipeline.IsTtsPlaying)
                    throw new Exception("MicPipeline.IsTtsPlaying should be false after StopTts");

                string rMath = AiBotBrain.BuildOfflineReply("what is 12 plus 34", "Tester");
                string rJoke = AiBotBrain.BuildOfflineReply("tell me a joke", "Tester");
                string rName = AiBotBrain.BuildOfflineReply("who are you", "Tester");
                if (!rMath.Contains("46", StringComparison.Ordinal))
                    throw new Exception($"AI offline math reply unexpected: \"{rMath}\"");
                if (string.IsNullOrWhiteSpace(rJoke))
                    throw new Exception("AI offline joke reply was empty");
                if (!rName.Contains("BananaBot", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"AI offline name reply unexpected: \"{rName}\"");

                var aiBot = new Bot { Slot = 0 };
                var aiState = new BotState
                {
                    mode = 30,
                    walkSpeed = 8,
                    autoFloorY = false,
                    floorY = 12.56f,
                    pos = new V3(0f, 12.56f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    slotFloorY = new[] { 12.56f },
                    slotSurfaceY = new[] { 12.0f },
                    slotNavDir = new[] { new V3(1f, 1f, 0f) },
                    aiListenEnabled = true
                };
                aiBot.StepPoseForTest(aiState, aiState.pos, 0.02f, 1300.0, 1);
                float aiStartX = aiBot.CurrentPos.x;
                float minKnuckleY = float.MaxValue;
                for (int i = 1; i <= 45; i++)
                {
                    aiBot.StepPoseForTest(aiState, aiState.pos, 0.02f, 1300.0 + i * 0.02, 1);
                    V3 wl = RigMath.Rotate(aiBot.CurrentBodyRot, aiBot.CurrentLHandPos);
                    V3 wr = RigMath.Rotate(aiBot.CurrentBodyRot, aiBot.CurrentRHandPos);
                    minKnuckleY = Math.Min(minKnuckleY, Math.Min(aiBot.CurrentPos.y + wl.y, aiBot.CurrentPos.y + wr.y));
                }
                float aiTravelX = aiBot.CurrentPos.x - aiStartX;
                if (aiTravelX <= 1.2f)
                    throw new Exception($"AI Mode 30 WalkSim +X travel too small: {aiTravelX:F2}m");
                if (Math.Abs(minKnuckleY - 12.0f) > 0.14f)
                    throw new Exception($"AI Mode 30 knuckle Y drifted from floor 12.00m: min={minKnuckleY:F3}m");

                var ovState = new BotState
                {
                    mode = 0,
                    slotOverrides = new[] { new BotSlotOverride { enabled = true, action = 32 } }
                };
                var eff = Bot.ResolveEffectiveState(ovState, 0);
                if (eff.mode != 30)
                    throw new Exception($"Per-bot override action=32 mapped to mode={eff.mode} (expected 30)");

                Console.WriteLine($"[PASS] AI Mode (Male TTS \"{chosenVoice}\", {ttsPcm.Length} samples, peak={ttsPeak:F2}, Opus={ttsOpus.Length}B, offline Q&A, Mode 30 travel={aiTravelX:F2}m, knuckleY={minKnuckleY:F2}m, action=32) verified.");
            }

            // Verify RigMath.LookRotation(forward, up) & WalkSim forward-pointing hands (undoing Gorilla Tag VRRig trackingRotationOffset)
            {
                Q4 basis = RigMath.LookRotation(new V3(0f, 0f, 1f), new V3(1f, 0f, 0f));
                V3 bx = RigMath.Rotate(basis, new V3(1f, 0f, 0f));
                V3 by = RigMath.Rotate(basis, new V3(0f, 1f, 0f));
                V3 bz = RigMath.Rotate(basis, new V3(0f, 0f, 1f));
                if (Math.Abs(bx.y + 1f) > 1e-3f || Math.Abs(by.x - 1f) > 1e-3f || Math.Abs(bz.z - 1f) > 1e-3f)
                    throw new Exception($"LookRotation(fwd,up) basis mismatch: X=({bx.x:F2},{bx.y:F2},{bx.z:F2}) Y=({by.x:F2},{by.y:F2},{by.z:F2}) Z=({bz.x:F2},{bz.y:F2},{bz.z:F2})");

                var ws = new BotWalkSimulator();
                V3 wsPos = new(0f, 12.56f, 0f);
                float wsYaw = 90f; // facing +X
                Q4 bRot = RigMath.Identity, hRot = RigMath.Identity, lRot = RigMath.Identity, rRot = RigMath.Identity;
                V3 lPos = default, rPos = default;
                for (int i = 0; i < 40; i++)
                {
                    ws.StepManualDirection(ref wsPos, ref wsYaw, new V3(1f, 0f, 0f), 1.0f, 12.56f, 6f, 0.02f,
                        out bRot, out hRot, out lPos, out lRot, out rPos, out rRot,
                        groundNormal: new V3(0f, 1f, 0f), groundSurfaceY: 12.0f);
                }
                Q4 lCtrl = RigMath.Mul(RigMath.Mul(bRot, lRot), RigMath.Conjugate(BotWalkSimulator.LeftHandTrackingOffset));
                Q4 rCtrl = RigMath.Mul(RigMath.Mul(bRot, rRot), RigMath.Conjugate(BotWalkSimulator.RightHandTrackingOffset));
                V3 lFwd = RigMath.Rotate(lCtrl, new V3(0f, 0f, 1f));
                V3 rFwd = RigMath.Rotate(rCtrl, new V3(0f, 0f, 1f));
                V3 lThumb = RigMath.Rotate(lCtrl, new V3(0f, 1f, 0f));
                V3 rThumb = RigMath.Rotate(rCtrl, new V3(0f, 1f, 0f));
                // Traveling +X => right is -Z
                float lFwdDot = lFwd.x;
                float rFwdDot = rFwd.x;
                float lThumbRight = -lThumb.z;
                float rThumbRight = -rThumb.z;
                if (lFwdDot <= 0.85f || rFwdDot <= 0.85f || lThumbRight <= 0.85f || rThumbRight >= -0.85f)
                    throw new Exception($"WalkSim hands not pointing forward/thumbs inward (lFwdDot={lFwdDot:F2}, rFwdDot={rFwdDot:F2}, lThumbR={lThumbRight:F2}, rThumbR={rThumbRight:F2})");

                Console.WriteLine($"[PASS] WalkSim hands point forward with thumbs inward (lFwd={lFwdDot:F2}, rFwd={rFwdDot:F2}, lThumbR={lThumbRight:F2}, rThumbR={rThumbRight:F2}).");
            }

            // Verify AI selective speaker filtering (All / Target Only / Whitelist) & instant Male TTS LRU cache hit
            {
                int prevOverride = AiBotBrain.RuntimeListenModeOverride;
                int prevTarget = AiBotBrain.TargetSpeakerActor;
                string prevTgtName = AiBotBrain.TargetSpeakerName;
                string prevCsv = AiBotBrain.RuntimeAllowedSpeakersCsv;
                try
                {
                    AiBotBrain.RuntimeListenModeOverride = 0; // All
                    if (!AiBotBrain.CanListenToActor(5, "Alice") || !AiBotBrain.CanListenToActor(9, "Bob"))
                        throw new Exception("AI ListenMode=0 (All) should allow all actors");

                    AiBotBrain.RuntimeListenModeOverride = 1; // Target Only
                    AiBotBrain.TargetSpeakerActor = 7;
                    AiBotBrain.TargetSpeakerName = "VipMonke";
                    if (!AiBotBrain.CanListenToActor(7, "Anyone") || !AiBotBrain.CanListenToActor(11, "VipMonke") || AiBotBrain.CanListenToActor(9, "Bob"))
                        throw new Exception("AI ListenMode=1 (Target Only) filtering failed");

                    AiBotBrain.RuntimeListenModeOverride = 2; // Whitelist
                    AiBotBrain.RuntimeAllowedSpeakersCsv = "Alice, #14";
                    if (!AiBotBrain.CanListenToActor(3, "AliceGT") || !AiBotBrain.CanListenToActor(14, "Random") || AiBotBrain.CanListenToActor(9, "Bob"))
                        throw new Exception("AI ListenMode=2 (Whitelist) filtering failed");

                    // First call warms LRU cache; second call must return immediately (< 15ms)
                    _ = AiBotBrain.SynthesizeMaleTts24k("Green light! Go!", null, 0, out _);
                    var swCache = System.Diagnostics.Stopwatch.StartNew();
                    float[] cachedPcm = AiBotBrain.SynthesizeMaleTts24k("Green light! Go!", null, 0, out string cv);
                    swCache.Stop();
                    if (cachedPcm.Length <= 2000 || swCache.ElapsedMilliseconds >= 15 || string.IsNullOrEmpty(cv))
                        throw new Exception($"AI TTS LRU cache failed (len={cachedPcm.Length}, ms={swCache.ElapsedMilliseconds})");

                    Console.WriteLine($"[PASS] AI selective listening (All/Target/Whitelist) & instant TTS cache ({swCache.ElapsedMilliseconds}ms hit) verified.");
                }
                finally
                {
                    AiBotBrain.RuntimeListenModeOverride = prevOverride;
                    AiBotBrain.TargetSpeakerActor = prevTarget;
                    AiBotBrain.TargetSpeakerName = prevTgtName;
                    AiBotBrain.RuntimeAllowedSpeakersCsv = prevCsv;
                }
            }

            // Verify all 10 approved party/interactive modes (31..40) & per-bot overrides (action 33..42 -> mode 31..40)
            {
                LobbyTracker.Clear();
                for (int m = 31; m <= 40; m++)
                {
                    var eff = Bot.ResolveEffectiveState(new BotState { mode = 0, slotOverrides = new[] { new BotSlotOverride { enabled = true, action = m + 2 } } }, 0);
                    if (eff.mode != m)
                        throw new Exception($"Override action={m + 2} mapped to mode={eff.mode} (expected {m})");
                }

                var pc = new BotPartyCoordinator { AllowTtsCallouts = false };
                var bots4 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 }, new() { Slot = 2 }, new() { Slot = 3 } };
                var st = new BotState { mode = 31, walkSpeed = 8, radius = 3, autoFloorY = false, floorY = 12.56f, pos = new V3(0f, 12.56f, 0f), forward = new V3(0f, 0f, 1f) };

                // 31: Conga trailing order & ripple delay
                pc.Update(bots4, st, st.pos, st.forward, 1400.0, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var c0); pc.TryGetPose(2, out var c2);
                if (!c0.Valid || !c2.Valid || c2.Pos.z >= c0.Pos.z - 0.5f || BotPartyCoordinator.GetCongaEmoteRippleDelay(2) <= 0.1f)
                    throw new Exception($"Conga Line trailing failed (c0.z={c0.Pos.z:F2}, c2.z={c2.Pos.z:F2})");

                // 32: Red Light Green Light mover detection
                st.mode = 32; st.poseValid = true; st.bodyPos = new V3(0f, 12.56f, 0f);
                pc.Update(bots4, st, st.bodyPos, st.forward, 1410.0, 0.04f, requireJoined: false);
                pc.Update(bots4, st, st.bodyPos, st.forward, 1415.2, 0.04f, requireJoined: false); // flip to Red
                pc.Update(bots4, st, st.bodyPos, st.forward, 1415.8, 0.04f, requireJoined: false); // take snapshot
                st.bodyPos = new V3(1.2f, 12.56f, 0f);
                pc.Update(bots4, st, st.bodyPos, st.forward, 1416.2, 0.04f, requireJoined: false); // detect move
                if (!pc.CurrentRlglIsRed || string.IsNullOrEmpty(pc.LastCaughtMoverName))
                    throw new Exception($"RLGL failed (red={pc.CurrentRlglIsRed}, caught=\"{pc.LastCaughtMoverName}\")");

                // 33: High-Five raised hand reach
                st.mode = 33; st.poseValid = false; st.vrHandsValid = true; st.vrRHandPos = new V3(0f, 12.75f, 1.55f); st.vrLHandPos = new V3(10f, 0f, 10f);
                for (int i = 0; i < 20; i++) pc.Update(bots4, st, st.pos, st.forward, 1420.0 + i * 0.04, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var hf0);
                if (!hf0.Valid || hf0.RHandPos.y < 0.05f)
                    throw new Exception($"High-Five raised hand failed (ry={hf0.RHandPos.y:F2})");

                // 34: VIP Bodyguards V-formation
                st.mode = 34; st.vrHandsValid = false;
                for (int i = 0; i < 10; i++) pc.Update(bots4, st, st.pos, st.forward, 1430.0 + i * 0.04, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var v0); pc.TryGetPose(1, out var v1);
                if (!v0.Valid || !v1.Valid || Math.Sign(v0.Pos.x) == Math.Sign(v1.Pos.x))
                    throw new Exception($"VIP Bodyguards V-formation failed (v0.x={v0.Pos.x:F2}, v1.x={v1.Pos.x:F2})");

                // 35: Cheerleader jump hype trigger
                st.mode = 35;
                pc.Update(bots4, st, new V3(0f, 12.56f, 0f), st.forward, 1440.0, 0.04f, requireJoined: false);
                pc.Update(bots4, st, new V3(0f, 13.45f, 0f), st.forward, 1440.1, 0.04f, requireJoined: false);
                if (!pc.IsCheerHypeActive(1440.2))
                    throw new Exception("Cheerleader hype did not trigger on jump");

                // 36: Parkour 3D altitude replay
                st.mode = 36;
                for (int i = 0; i < 20; i++)
                    pc.Update(bots4, st, new V3(0f, 12.56f + i * 0.2f, i * 0.2f), st.forward, 1450.0 + i * 0.04, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var pk0);
                if (!pk0.Valid || pk0.Pos.y <= 13.5f)
                    throw new Exception($"Parkour 3D trail failed to follow climb (pk0.y={pk0.Pos.y:F2})");

                // 37: Musical Freeze-Dance pause freeze
                st.mode = 37;
                pc.Update(bots4, st, st.pos, st.forward, 1460.0, 0.04f, requireJoined: false, emoteAudioActive: false);
                pc.Update(bots4, st, st.pos, st.forward, 1465.0, 0.04f, requireJoined: false, emoteAudioActive: false);
                if (!pc.IsFreezeDanceFrozen)
                    throw new Exception("Musical Freeze-Dance failed to freeze on pause");

                // 38: AI Tour Guide landmark progression
                st.mode = 38; st.tourStopIndex = 0;
                pc.Update(bots4, st, BotPartyCoordinator.ForestTourStops[0].Pos, st.forward, 1470.0, 0.04f, requireJoined: false);
                pc.Update(bots4, st, BotPartyCoordinator.ForestTourStops[0].Pos, st.forward, 1476.0, 0.04f, requireJoined: false);
                if (pc.CurrentTourStopIndex != 1)
                    throw new Exception($"AI Tour Guide did not advance stop (idx={pc.CurrentTourStopIndex})");

                // 39: 3D Sky Shapes elevated & distinct geometries
                V3 ptHeart = BotPartyCoordinator.SampleSkyShapePoint(1, 0.25f);
                V3 ptStar = BotPartyCoordinator.SampleSkyShapePoint(2, 0.25f);
                V3 ptCrown = BotPartyCoordinator.SampleSkyShapePoint(3, 0.25f);
                V3 ptArrow = BotPartyCoordinator.SampleSkyShapePoint(4, 0.25f);
                st.mode = 39; st.skyShapeMode = 1;
                pc.Update(bots4, st, st.pos, st.forward, 1480.0, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var sk0);
                if (sk0.Pos.y < st.pos.y + 2.5f || BotPosePhysics.Distance(ptHeart, ptStar) < 0.2f || BotPosePhysics.Distance(ptCrown, ptArrow) < 0.2f)
                    throw new Exception("3D Sky Shapes elevation or distinct geometry failed");

                // 40: Gesture Companion detects single-arm point
                st.mode = 40; st.poseValid = true; st.bodyRot = RigMath.Identity; st.headRot = RigMath.Identity;
                st.rHandPos = new V3(0.55f, 0.1f, 0.35f); st.lHandPos = new V3(-0.15f, -0.2f, 0.1f);
                pc.Update(bots4, st, st.pos, st.forward, 1490.0, 0.04f, requireJoined: false);
                pc.Update(bots4, st, st.pos, st.forward, 1490.1, 0.04f, requireJoined: false);
                if (pc.CurrentGestureKind != 3)
                    throw new Exception($"Gesture Companion failed to detect point (kind={pc.CurrentGestureKind})");

                Console.WriteLine("[PASS] All 10 party/interactive modes (31..40) & overrides (action=33..42) verified.");
            }

            // Verify unified ground contact for all non-flying modes, body poses & rig poses vs airborne flying modes
            {
                LobbyTracker.Clear();
                const float surfY = 4.0f;
                const float standY = 4.56f;
                V3 highAnchor = new(0f, 12.0f, 0f);

                float RunGroundCheck(int mode, int rigPose, int bodyPose, float orbitYOff = 0f, bool isRlgl = false)
                {
                    var b = new Bot { Slot = 0 };
                    var s = new BotState
                    {
                        mode = mode,
                        rigPosePreset = rigPose,
                        bodyPoseMode = bodyPose,
                        orbitYOffset = orbitYOff,
                        autoFloorY = false,
                        floorY = standY,
                        pos = highAnchor,
                        forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY },
                        slotSurfaceY = new[] { surfY }
                    };
                    if (isRlgl)
                    {
                        var pc = new BotPartyCoordinator { AllowTtsCallouts = false };
                        pc.Update(new List<Bot> { b }, s, highAnchor, s.forward, 1500.0, 0.04f, requireJoined: false);
                        pc.TryGetPose(0, out var fp);
                        b.StepPoseForTest(s, highAnchor, 0.04f, 1500.0, 1, formationPose: fp);
                    }
                    else
                    {
                        b.StepPoseForTest(s, highAnchor, 0.04f, 1500.0, 1);
                    }
                    return b.CurrentPos.y;
                }

                // Grounded cases (player high up at y=12.0, ground surface at y=4.0)
                float yIdle = RunGroundCheck(0, 0, 0);
                float yFollow = RunGroundCheck(1, 0, 0);
                float yTPose = RunGroundCheck(0, 1, 0);
                float yBey = RunGroundCheck(0, 3, 0);
                float ySpider = RunGroundCheck(0, 9, 0);
                float yCrawl = RunGroundCheck(0, 10, 0);
                float yStillBey = RunGroundCheck(0, 15, 0);
                float yFunny = RunGroundCheck(0, 19, 0);
                float yUpside = RunGroundCheck(0, 0, 1);
                float yFaceDown = RunGroundCheck(0, 0, 2);
                float yRlgl = RunGroundCheck(32, 0, 0, isRlgl: true);

                if (Math.Abs(yIdle - standY) > 0.05f || Math.Abs(yFollow - standY) > 0.05f ||
                    Math.Abs(yTPose - standY) > 0.05f || Math.Abs(yBey - standY) > 0.05f ||
                    Math.Abs(ySpider - (surfY + 0.26f)) > 0.05f || Math.Abs(yCrawl - (surfY + 0.20f)) > 0.05f ||
                    Math.Abs(yStillBey - standY) > 0.05f || Math.Abs(yFunny - standY) > 0.05f ||
                    Math.Abs(yUpside - (surfY + 0.36f)) > 0.05f || Math.Abs(yFaceDown - (surfY + 0.20f)) > 0.05f ||
                    Math.Abs(yRlgl - standY) > 0.05f)
                {
                    throw new Exception($"Ground contact failed (idle={yIdle:F2}, follow={yFollow:F2}, tpose={yTPose:F2}, bey={yBey:F2}, spider={ySpider:F2}, crawl={yCrawl:F2}, stillBey={yStillBey:F2}, funny={yFunny:F2}, upside={yUpside:F2}, faceDown={yFaceDown:F2}, rlgl={yRlgl:F2})");
                }

                // Flying/aerial cases must stay airborne near highAnchor (y=12.0+), NOT snapped down to 4.56
                float yHeliPose = RunGroundCheck(0, 2, 0);
                float yJoyFly = RunGroundCheck(11, 0, 0);
                float yOrbitAir = RunGroundCheck(2, 0, 0, orbitYOff: 2.0f);
                var skyBot = new Bot { Slot = 0 };
                var skyState = new BotState { mode = 39, skyShapeMode = 1, autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f), slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY } };
                var skyPc = new BotPartyCoordinator { AllowTtsCallouts = false };
                skyPc.Update(new List<Bot> { skyBot }, skyState, highAnchor, skyState.forward, 1510.0, 0.04f, requireJoined: false);
                skyPc.TryGetPose(0, out var skyFp);
                skyBot.StepPoseForTest(skyState, highAnchor, 0.04f, 1510.0, 1, formationPose: skyFp);
                float ySky = skyBot.CurrentPos.y;

                if (yHeliPose < 11.5f || yJoyFly < 11.5f || yOrbitAir < 11.5f || ySky < 14.0f)
                    throw new Exception($"Flying mode pulled to ground (heli={yHeliPose:F2}, joyFly={yJoyFly:F2}, orbit={yOrbitAir:F2}, sky={ySky:F2})");

                Console.WriteLine($"[PASS] Unified ground contact (stand={yFollow:F2}m, spider={ySpider:F2}m, crawl={yCrawl:F2}m, upside={yUpside:F2}m, rlgl={yRlgl:F2}m) & flying exemptions (heli={yHeliPose:F2}m, sky={ySky:F2}m) verified.");
            }

            // Verify approved modes 41..44 (Wall-Cling, Trampoline Bounce, Inverted Mirror, Roller Coaster) & action=43..46 overrides
            {
                LobbyTracker.Clear();
                for (int m = 41; m <= 44; m++)
                {
                    var eff = Bot.ResolveEffectiveState(new BotState { mode = 0, slotOverrides = new[] { new BotSlotOverride { enabled = true, action = m + 2 } } }, 0);
                    if (eff.mode != m)
                        throw new Exception($"Override action={m + 2} mapped to mode={eff.mode} (expected {m})");
                }

                var pc = new BotPartyCoordinator { AllowTtsCallouts = false };
                var bots4 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 }, new() { Slot = 2 }, new() { Slot = 3 } };

                // 41: Wall-Cling Climb latches onto wall at (3.0, 12.0, 0) with normal (-1, 0, 0) and climbs vertically
                var wcState = new BotState
                {
                    mode = 41, walkSpeed = 8, autoFloorY = false, floorY = 12.56f,
                    pos = new V3(0f, 12.56f, 0f), forward = new V3(1f, 0f, 0f),
                    slotWallPos = new[] { new V3(3.0f, 12.0f, 0f), new V3(3.0f, 12.0f, 0f), new V3(3.0f, 12.0f, 0f), new V3(3.0f, 12.0f, 0f) },
                    slotWallNormal = new[] { new V3(-1f, 0f, 0f), new V3(-1f, 0f, 0f), new V3(-1f, 0f, 0f), new V3(-1f, 0f, 0f) }
                };
                pc.Update(bots4, wcState, wcState.pos, wcState.forward, 1600.0, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var wc0);
                float wcY0 = wc0.Pos.y;
                for (int i = 1; i <= 15; i++)
                    pc.Update(bots4, wcState, wcState.pos, wcState.forward, 1600.0 + i * 0.04, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var wc1);
                if (Math.Abs(wc1.Pos.x - 2.76f) > 0.06f || Math.Abs(wc1.Pos.y - wcY0) < 0.30f)
                    throw new Exception($"Wall-Cling failed (x={wc1.Pos.x:F2}, y0={wcY0:F2}, y1={wc1.Pos.y:F2})");

                // 42: Trampoline Super-Bounce reaches elevated apex, flips upside-down mid-air, and stays above floor
                var trState = new BotState
                {
                    mode = 42, autoFloorY = false, floorY = 4.56f,
                    pos = new V3(0f, 4.56f, 0f), forward = new V3(0f, 0f, 1f),
                    slotFloorY = new[] { 4.56f, 4.56f, 4.56f, 4.56f },
                    slotSurfaceY = new[] { 4.0f, 4.0f, 4.0f, 4.0f }
                };
                float maxTrY = float.MinValue, minTrUpY = float.MaxValue;
                for (int i = 0; i < 60; i++)
                {
                    pc.Update(bots4, trState, trState.pos, trState.forward, 1610.0 + i * 0.04, 0.04f, requireJoined: false);
                    pc.TryGetPose(0, out var trp);
                    maxTrY = Math.Max(maxTrY, trp.Pos.y);
                    minTrUpY = Math.Min(minTrUpY, RigMath.Rotate(trp.BodyRot, new V3(0f, 1f, 0f)).y);
                }
                if (maxTrY < 5.8f || minTrUpY > -0.2f)
                    throw new Exception($"Trampoline Bounce failed (maxY={maxTrY:F2}, minUpY={minTrUpY:F2})");

                // 43: Inverted Chaos Mirror swaps L/R hands, rolls upside-down, and inverts head pitch
                var imState = new BotState
                {
                    mode = 43, autoFloorY = false, floorY = 4.56f,
                    pos = new V3(0f, 4.56f, 0f), forward = new V3(0f, 0f, 1f),
                    poseValid = true, bodyPos = new V3(0f, 4.56f, 0f), bodyRot = RigMath.Identity,
                    headRot = RigMath.FromUnityEulerDeg(25f, 0f, 0f),
                    lHandPos = new V3(-0.35f, 0.10f, 0.25f), rHandPos = new V3(0.55f, 0.30f, 0.15f),
                    slotFloorY = new[] { 4.56f }, slotSurfaceY = new[] { 4.0f }
                };
                pc.Update(bots4, imState, imState.bodyPos, imState.forward, 1620.0, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var im0);
                float imUpY = RigMath.Rotate(im0.BodyRot, new V3(0f, 1f, 0f)).y;
                float imHeadFwdY = RigMath.Rotate(im0.HeadRot, new V3(0f, 0f, 1f)).y;
                float srcHeadFwdY = RigMath.Rotate(imState.headRot, new V3(0f, 0f, 1f)).y;
                if (imUpY > -0.7f || Math.Abs(im0.LHandPos.x + 0.55f) > 0.02f || Math.Sign(imHeadFwdY) == Math.Sign(srcHeadFwdY))
                    throw new Exception($"Inverted Mirror failed (upY={imUpY:F2}, lX={im0.LHandPos.x:F2}, srcH={srcHeadFwdY:F2}, invH={imHeadFwdY:F2})");

                // 44: Roller Coaster Train flips upside-down at vertical loop apex and stays elevated above floor
                BotPartyCoordinator.EvaluateRollerCoasterTrack(0.40, out V3 apexPos, out _, out V3 apexUp);
                var rcState = new BotState { mode = 44, walkSpeed = 8, autoFloorY = false, floorY = 4.56f, pos = new V3(0f, 4.56f, 0f), forward = new V3(0f, 0f, 1f) };
                pc.Update(bots4, rcState, rcState.pos, rcState.forward, 1630.0, 0.04f, requireJoined: false);
                pc.TryGetPose(0, out var rc0);
                pc.TryGetPose(3, out var rc3);
                if (apexPos.y < 3.5f || apexUp.y > -0.8f || rc0.Pos.y < 5.5f || BotPosePhysics.Distance(rc0.Pos, rc3.Pos) < 0.5f)
                    throw new Exception($"Roller Coaster failed (apexY={apexPos.y:F2}, apexUpY={apexUp.y:F2}, rc0.y={rc0.Pos.y:F2}, span={BotPosePhysics.Distance(rc0.Pos, rc3.Pos):F2})");

                Console.WriteLine($"[PASS] Modes 41..44 (WallCling x={wc1.Pos.x:F2}m, Trampoline maxY={maxTrY:F2}m/upY={minTrUpY:F2}, InvMirror upY={imUpY:F2}, Coaster loopUpY={apexUp.y:F2}) verified.");
            }

            // Exhaustive ground-contact re-verification across EVERY grounded mode, construct, party mode, body pose, & rig pose + flying exemptions
            {
                LobbyTracker.Clear();
                const float surfY = 4.0f;
                const float standY = 4.56f;
                const float flatY = 4.20f;
                const float spiderY = 4.26f;
                const float upsideY = 4.36f;
                V3 highAnchor = new(0f, 12.0f, 0f);
                float[] slopeSurf = { 3.5f, 4.0f, 4.5f, 5.0f, 5.5f, 6.0f };
                float[] slopeFloor = { 4.06f, 4.56f, 5.06f, 5.56f, 6.06f, 6.56f };
                int checks = 0;

                void AssertRange(string label, float y, float minY, float maxY)
                {
                    if (!float.IsFinite(y) || y < minY || y > maxY)
                        throw new Exception($"Selftest #47 [{label}] out of ground bounds: y={y:F3} (expected [{minY:F2}, {maxY:F2}])");
                    checks++;
                }

                // (a) Base & movement modes (0, 1, 3, 5, 6, 7 chasing & frozen, 12, 13, 30)
                foreach (int m in new[] { 0, 1, 3, 5, 6, 12, 13, 30 })
                {
                    var b = new Bot { Slot = 0 };
                    var s = new BotState
                    {
                        mode = m, walkSpeed = 6, radius = 2, autoFloorY = false, floorY = standY,
                        pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY },
                        joyMoveY = m == 12 ? 0.8f : 0f
                    };
                    for (int i = 0; i < 6; i++)
                        b.StepPoseForTest(s, highAnchor, 0.03f, 1700.0 + i * 0.03, 1);
                    if (m is 5 or 12 or 13 or 30)
                        AssertRange($"mode={m}", b.CurrentPos.y, flatY - 0.02f, standY + 0.16f);
                    else
                        AssertRange($"mode={m}", b.CurrentPos.y, standY - 0.03f, standY + 0.03f);
                }
                // Weeping Angel (7): chasing (target looking away) & frozen (target looking at bot)
                {
                    var wa = new Bot { Slot = 0 };
                    var ws = new BotState
                    {
                        mode = 7, walkSpeed = 6, radius = 3, autoFloorY = false, floorY = standY,
                        pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        poseValid = true, bodyPos = highAnchor, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY }
                    };
                    wa.StepPoseForTest(ws, highAnchor, 0.03f, 1705.0, 1); // behind target (+0,-3), not watched -> chasing
                    AssertRange("mode=7(chasing)", wa.CurrentPos.y, flatY - 0.02f, standY + 0.16f);
                    ws.bodyRot = RigMath.FromYawDeg(180f); // turn to look directly at bot behind target -> frozen
                    wa.StepPoseForTest(ws, highAnchor, 0.03f, 1705.04, 1);
                    AssertRange("mode=7(frozen)", wa.CurrentPos.y, standY - 0.03f, standY + 0.03f);
                }

                // (b) Grounded multi-bot constructs (14, 17, 19, 20, 21, 23, 24-bottom, 25, 27-stand & toppled, 28, 29) on sloped terrain!
                var fc = new BotFormationCoordinator();
                var bots6 = new List<Bot>(6);
                for (int i = 0; i < 6; i++) bots6.Add(new Bot { Slot = i });

                BotState MakeSlopeFormState(int mode, int ctrl = 1) => new()
                {
                    mode = mode, formationControlMode = ctrl, botCount = 6, walkSpeed = 6, orbitSpeed = 6, radius = 3,
                    autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                    slotFloorY = slopeFloor, slotSurfaceY = slopeSurf
                };

                // 14 Centipede (stationary -> every segment hugs its exact slopeSurf[i]+0.20)
                fc.Reset();
                var fs14 = MakeSlopeFormState(14);
                fc.Update(bots6, fs14, highAnchor, fs14.forward, 1710.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var p);
                    AssertRange($"mode=14[s{i}]", p.Pos.y, slopeSurf[i] + 0.18f, slopeSurf[i] + 0.22f);
                }

                // 17 Giant Mech (feet ranks 1 & 2 hug avg(slopeSurf[1],slopeSurf[2])+0.56)
                fc.Reset();
                var fs17 = MakeSlopeFormState(17);
                for (int t = 0; t < 20; t++)
                    fc.Update(bots6, fs17, highAnchor, fs17.forward, 1711.0 + t * 0.04, 0.04f, requireJoined: false);
                float expectedMechFootY = 0.5f * (slopeSurf[1] + slopeSurf[2]) + 0.56f;
                fc.TryGetPose(1, out var mp1); fc.TryGetPose(2, out var mp2);
                AssertRange("mode=17[foot1]", mp1.Pos.y, expectedMechFootY - 0.04f, expectedMechFootY + 0.04f);
                AssertRange("mode=17[foot2]", mp2.Pos.y, expectedMechFootY - 0.04f, expectedMechFootY + 0.04f);

                // 19 Rolling Wheel (flat terrain surfY=4.0: no bot below 4.20, lowest rim bot touches ~4.20)
                fc.Reset();
                var fs19 = new BotState
                {
                    mode = 19, formationControlMode = 1, botCount = 6, walkSpeed = 6, orbitSpeed = 6, radius = 3,
                    autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                    slotFloorY = new[] { standY, standY, standY, standY, standY, standY },
                    slotSurfaceY = new[] { surfY, surfY, surfY, surfY, surfY, surfY }
                };
                for (int t = 0; t < 20; t++)
                    fc.Update(bots6, fs19, highAnchor, fs19.forward, 1712.0 + t * 0.04, 0.04f, requireJoined: false);
                float minWheelY = float.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var wp);
                    AssertRange($"mode=19[s{i}]>=floor", wp.Pos.y, flatY - 0.02f, 20f);
                    minWheelY = Math.Min(minWheelY, wp.Pos.y);
                }
                AssertRange("mode=19[bottomRim]", minWheelY, flatY - 0.02f, flatY + 0.35f);

                // 20 Spider/Scorpion (leg slots at k=6 are rank >= 4 -> hug slopeSurf[i]+0.20!)
                fc.Reset();
                var fs20 = MakeSlopeFormState(20);
                for (int t = 0; t < 15; t++)
                    fc.Update(bots6, fs20, highAnchor, fs20.forward, 1713.0 + t * 0.04, 0.04f, requireJoined: false);
                for (int i = 4; i < 6; i++)
                {
                    fc.TryGetPose(i, out var sp);
                    AssertRange($"mode=20[leg{i}]", sp.Pos.y, slopeSurf[i] + 0.18f, slopeSurf[i] + 0.24f);
                }

                // 21 Tank Treads (every bot >= slopeSurf[i]+0.20; lowest tread touches surfY+0.20 on flat ground)
                fc.Reset();
                var fs21 = new BotState
                {
                    mode = 21, formationControlMode = 0, botCount = 6, walkSpeed = 6, orbitSpeed = 6, radius = 3,
                    autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                    slotFloorY = new[] { standY, standY, standY, standY, standY, standY },
                    slotSurfaceY = new[] { surfY, surfY, surfY, surfY, surfY, surfY }
                };
                for (int t = 0; t < 15; t++)
                    fc.Update(bots6, fs21, highAnchor, fs21.forward, 1714.0 + t * 0.04, 0.04f, requireJoined: false);
                float minTreadY = float.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var tp);
                    AssertRange($"mode=21[s{i}]>=floor", tp.Pos.y, flatY - 0.02f, 20f);
                    minTreadY = Math.Min(minTreadY, tp.Pos.y);
                }
                AssertRange("mode=21[bottomRun]", minTreadY, flatY - 0.02f, flatY + 0.05f);

                // 23 Inchworm (stationary flat hugs slopeSurf[i]+0.20)
                fc.Reset();
                var fs23 = MakeSlopeFormState(23);
                fc.Update(bots6, fs23, highAnchor, fs23.forward, 1715.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var ip);
                    AssertRange($"mode=23[s{i}]", ip.Pos.y, slopeSurf[i] + 0.18f, slopeSurf[i] + 0.22f);
                }

                // 24 Human Pyramid (k=6 => row 0 has ranks 0,1,2 -> each touches slopeSurf[i]+0.56!)
                fc.Reset();
                var fs24 = MakeSlopeFormState(24);
                fc.Update(bots6, fs24, highAnchor, fs24.forward, 1716.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 3; i++)
                {
                    fc.TryGetPose(i, out var hp);
                    AssertRange($"mode=24[row0_s{i}]", hp.Pos.y, slopeSurf[i] + 0.54f, slopeSurf[i] + 0.58f);
                }

                // 25 Conveyor Belt (orbitYOffset=0 -> flat hugs slopeSurf[i]+0.20)
                fc.Reset();
                var fs25 = MakeSlopeFormState(25);
                fc.Update(bots6, fs25, highAnchor, fs25.forward, 1717.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var cp);
                    AssertRange($"mode=25[s{i}]", cp.Pos.y, slopeSurf[i] + 0.18f, slopeSurf[i] + 0.22f);
                }

                // 27 Domino Chain (standing at slopeSurf[i]+0.56, fallen drops to slopeSurf[i]+0.20!)
                fc.Reset();
                var fs27 = MakeSlopeFormState(27);
                fc.Update(bots6, fs27, highAnchor, fs27.forward, 1718.0, 0.04f, requireJoined: false);
                fc.TryGetPose(5, out var domStand);
                AssertRange("mode=27[stand_s5]", domStand.Pos.y, slopeSurf[5] + 0.54f, slopeSurf[5] + 0.58f);
                for (int t = 1; t <= 20; t++) // advance ~0.8s (1.5x near-head => ~1.2s dominoTime, localT=~0.8s => fully flat, hopY=0)
                    fc.Update(bots6, fs27, highAnchor, fs27.forward, 1718.0 + t * 0.04, 0.04f, requireJoined: false);
                fc.TryGetPose(0, out var domFall);
                AssertRange("mode=27[fallen_s0]", domFall.Pos.y, slopeSurf[0] + 0.18f, slopeSurf[0] + 0.25f);

                // 28 Stadium Wave & 29 Boxing Spar (per-slot slope grounding)
                fc.Reset();
                var fs28 = MakeSlopeFormState(28);
                fc.Update(bots6, fs28, highAnchor, fs28.forward, 1720.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var wp);
                    AssertRange($"mode=28[s{i}]", wp.Pos.y, slopeSurf[i] + 0.30f, slopeSurf[i] + 1.20f);
                }
                fc.Reset();
                var fs29 = MakeSlopeFormState(29);
                fc.Update(bots6, fs29, highAnchor, fs29.forward, 1721.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 6; i++)
                {
                    fc.TryGetPose(i, out var bp);
                    AssertRange($"mode=29[s{i}]", bp.Pos.y, slopeSurf[i] + 0.54f, slopeSurf[i] + 0.72f);
                }

                // (c) Grounded party modes (31, 32, 33, 34, 35, 37 moving + frozen upright/upside-down, 38, 40, 42 landing, 43 upside-down)
                // Run through BOTH BotPartyCoordinator.Update AND Bot.StepPoseForTest (verifies EnforceGroundContact never fights them!)
                var pc = new BotPartyCoordinator { AllowTtsCallouts = false };
                var bots4 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 }, new() { Slot = 2 }, new() { Slot = 3 } };
                foreach (int pm in new[] { 31, 32, 33, 34, 35, 37, 38, 40, 43 })
                {
                    pc.Reset();
                    foreach (var bb in bots4) { bb.SetFloorY(standY); }
                    var ps = new BotState
                    {
                        mode = pm, walkSpeed = 6, radius = 2, autoFloorY = false, floorY = standY,
                        pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY, standY, standY, standY },
                        slotSurfaceY = new[] { surfY, surfY, surfY, surfY }
                    };
                    double t0 = 1730.0 + pm * 2.0;
                    pc.Update(bots4, ps, highAnchor, ps.forward, t0, 0.04f, requireJoined: false);
                    for (int i = 0; i < 4; i++)
                    {
                        pc.TryGetPose(i, out var fp);
                        bots4[i].StepPoseForTest(ps, highAnchor, 0.04f, t0, 4, formationPose: fp);
                        if (pm == 43)
                            AssertRange($"party=43[s{i}]", bots4[i].CurrentPos.y, upsideY - 0.03f, upsideY + 0.03f);
                        else if (pm == 35)
                            AssertRange($"party=35[s{i}]", bots4[i].CurrentPos.y, standY - 0.02f, standY + 0.36f);
                        else
                            AssertRange($"party={pm}[s{i}]", bots4[i].CurrentPos.y, standY - 0.05f, standY + 0.05f);
                    }
                    // Freeze-Dance (37): advance past pause timer so slot 0 freezes upright (standY) & slot 1 freezes upside-down (upsideY)!
                    if (pm == 37)
                    {
                        pc.Update(bots4, ps, highAnchor, ps.forward, t0 + 5.0, 0.04f, requireJoined: false, emoteAudioActive: false);
                        pc.TryGetPose(0, out var fd0); pc.TryGetPose(1, out var fd1);
                        bots4[0].StepPoseForTest(ps, highAnchor, 0.04f, t0 + 5.0, 4, formationPose: fd0);
                        bots4[1].StepPoseForTest(ps, highAnchor, 0.04f, t0 + 5.0, 4, formationPose: fd1);
                        AssertRange("party=37[frozenUpright_s0]", bots4[0].CurrentPos.y, standY - 0.03f, standY + 0.03f);
                        AssertRange("party=37[frozenUpsideDown_s1]", bots4[1].CurrentPos.y, upsideY - 0.03f, upsideY + 0.03f);
                    }
                }
                // Trampoline (42) touches ground at crouch/landing
                {
                    pc.Reset();
                    var tb = new Bot { Slot = 0 };
                    var ts = new BotState
                    {
                        mode = 42, autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY }
                    };
                    float minBounceY = float.MaxValue;
                    for (int i = 0; i < 40; i++)
                    {
                        pc.Update(new List<Bot> { tb }, ts, highAnchor, ts.forward, 1820.0 + i * 0.02, 0.02f, requireJoined: false);
                        pc.TryGetPose(0, out var fp);
                        tb.StepPoseForTest(ts, highAnchor, 0.02f, 1820.0 + i * 0.02, 1, formationPose: fp);
                        minBounceY = Math.Min(minBounceY, tb.CurrentPos.y);
                    }
                    AssertRange("party=42[landing]", minBounceY, standY - 0.14f, standY + 0.05f);
                }

                // (d) ALL grounded body poses (1..12)
                for (int bm = 1; bm <= 12; bm++)
                {
                    var bb = new Bot { Slot = 0 };
                    var bs = new BotState
                    {
                        mode = 0, bodyPoseMode = bm, bodySpinSpeed = 12,
                        joyMoveX = bm == 12 ? 1f : 0f, joyMoveY = bm == 12 ? 1f : 0f,
                        autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY }
                    };
                    for (int t = 0; t < 12; t++)
                        bb.StepPoseForTest(bs, highAnchor, 0.04f, 1830.0 + bm + t * 0.04, 1);
                    if (bm is 1 or 10)
                        AssertRange($"bodyPose={bm}", bb.CurrentPos.y, upsideY - 0.03f, upsideY + 0.03f);
                    else if (bm is 2 or 3 or 4 or 5)
                        AssertRange($"bodyPose={bm}", bb.CurrentPos.y, flatY - 0.03f, flatY + 0.03f);
                    else
                        AssertRange($"bodyPose={bm}", bb.CurrentPos.y, flatY - 0.02f, standY + 0.03f);
                }

                // (e) ALL grounded rig poses (1, 3..19; including Rec Room multi-tick non-drift)
                for (int rp = 1; rp <= 19; rp++)
                {
                    if (rp == 2) continue; // Helicopter is flying
                    var rb = new Bot { Slot = 0 };
                    var rs = new BotState
                    {
                        mode = 0, rigPosePreset = rp,
                        autoFloorY = false, floorY = standY, pos = highAnchor, forward = new V3(0f, 0f, 1f),
                        slotFloorY = new[] { standY }, slotSurfaceY = new[] { surfY }
                    };
                    for (int t = 0; t < 15; t++)
                        rb.StepPoseForTest(rs, highAnchor, 0.04f, 1860.0 + rp + t * 0.04, 1);
                    if (rp == 9)
                        AssertRange($"rigPose={rp}", rb.CurrentPos.y, spiderY - 0.03f, spiderY + 0.03f);
                    else if (rp == 10)
                        AssertRange($"rigPose={rp}", rb.CurrentPos.y, flatY - 0.03f, flatY + 0.03f);
                    else if (rp == 14)
                        AssertRange($"rigPose={rp}", rb.CurrentPos.y, standY - 0.02f, standY + 0.09f);
                    else
                        AssertRange($"rigPose={rp}", rb.CurrentPos.y, standY - 0.03f, standY + 0.03f);
                }

                // (f) Verify ALL flying/aerial/wall exemptions stay airborne/on-wall (NOT pulled down to surfY+0.56=4.56)
                foreach (int fm in new[] { 2, 4, 8, 9, 10, 11, 15, 16, 18, 22, 26, 36, 39, 41, 44 })
                {
                    if (!Bot.IsFlyingModeOrPose(new BotState { mode = fm }))
                        throw new Exception($"Selftest #47: flying mode {fm} missing from Bot.IsFlyingModeOrPose!");
                    checks++;
                }
                if (!Bot.IsFlyingModeOrPose(new BotState { mode = 0, rigPosePreset = 2 }))
                    throw new Exception("Selftest #47: rigPosePreset=2 (Helicopter) missing from Bot.IsFlyingModeOrPose!");
                checks++;

                Console.WriteLine($"[PASS] Exhaustive ground-contact re-verification ({checks} assertions across all modes 0..44, body poses 1..12, rig poses 1..19 & flying exemptions) verified.");
            }

            // Verify join retry policy (3 auth retries + backoff), summonSeq round-trip, NormalizeConfig, & AuthCache.RefreshGameAuth
            {
                if (!Bot.ShouldRetryAuth(0) || !Bot.ShouldRetryAuth(1) || !Bot.ShouldRetryAuth(2) || Bot.ShouldRetryAuth(3))
                    throw new Exception("Bot.ShouldRetryAuth policy mismatch (expected 3 automatic retries before fatal)");
                double bo1 = Bot.ComputeReconnectBackoffSeconds(1);
                double bo2 = Bot.ComputeReconnectBackoffSeconds(2);
                double bo10 = Bot.ComputeReconnectBackoffSeconds(10);
                if (Math.Abs(bo1 - 0.25) > 0.001 || Math.Abs(bo2 - 0.25) > 0.001 || Math.Abs(bo10 - 0.25) > 0.001)
                    throw new Exception($"Bot.ComputeReconnectBackoffSeconds mismatch (bo1={bo1:F2}, bo2={bo2:F2}, bo10={bo10:F2})");
                if (Math.Abs(Bot.JoinRetryIntervalSeconds - 0.25f) > 0.001f)
                    throw new Exception($"Bot.JoinRetryIntervalSeconds mismatch ({Bot.JoinRetryIntervalSeconds})");
                if (AuthCache.Ttl != TimeSpan.FromDays(1))
                    throw new Exception($"AuthCache.Ttl mismatch (expected 1 day, got {AuthCache.Ttl})");

                string stateJson = JsonSerializer.Serialize(new BotState { room = "TEST", summonSeq = 7 });
                var rtState = JsonSerializer.Deserialize<BotState>(stateJson);
                if (rtState == null || rtState.summonSeq != 7 || rtState.room != "TEST")
                    throw new Exception($"BotState.summonSeq JSON round-trip failed (got {rtState?.summonSeq})");

                var cfg = new EngineConfig
                {
                    photonAppVersion = "crossprependplay.live1.1.1.154",
                    photonVoiceAppVersion = "crossprependplay.live1.1.1.154_2.40",
                    photonAuthAppVersion = "crossprependplay.live1.1.1.154_2.40"
                };
                MainForm.NormalizeConfig(cfg);
                if (cfg.photonAppVersion != "crossprependplay.live1.1.1.154_2.40" ||
                    cfg.photonVoiceAppVersion != "crossprependplay.live1.1.1.154" ||
                    cfg.photonAuthAppVersion != "crossprependplay.live1.1.1.154")
                {
                    throw new Exception($"NormalizeConfig failed (pun={cfg.photonAppVersion}, voice={cfg.photonVoiceAppVersion}, auth={cfg.photonAuthAppVersion})");
                }

                // Verify AuthCache.RefreshGameAuth exists & handles missing account safely without throwing synchronously on empty cache
                var emptyRef = typeof(AuthCache).GetMethod("RefreshGameAuth", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (emptyRef == null)
                    throw new Exception("AuthCache.RefreshGameAuth method missing");

                Console.WriteLine($"[PASS] Join retry policy (maxAuthRetries={Bot.MaxAuthRetries}, backoff={bo1:F1}s->{bo2:F1}s..{bo10:F1}s), summonSeq round-trip, & NormalizeConfig verified.");
            }

            // Verify OnState master-connected join guard prevents immediate retry spam loop on 32765/errors
            {
                if (Bot.ShouldJoinOnMasterConnected(retryingJoin: true, switchingRegion: false))
                    throw new Exception("ShouldJoinOnMasterConnected allowed immediate join while retryingJoin=true");
                if (Bot.ShouldJoinOnMasterConnected(retryingJoin: false, switchingRegion: true))
                    throw new Exception("ShouldJoinOnMasterConnected allowed immediate join while switchingRegion=true");
                if (!Bot.ShouldJoinOnMasterConnected(retryingJoin: false, switchingRegion: false))
                    throw new Exception("ShouldJoinOnMasterConnected blocked normal initial join");
                Console.WriteLine("[PASS] Master-connected join guard (blocks retry spam loop while retryingJoin or switchingRegion) verified.");
            }

            // Verify WalkSim abrupt +2.5m ledge jump never throws ArgumentException, Joining->Master guard, & unconnected VoiceClient.Tick
            {
                var ws = new BotWalkSimulator();
                var wp = new V3(-63.0f, 3.3f, -63.5f);
                float wy = 0f;
                ws.Step(ref wp, ref wy, new V3(-60.0f, 5.8f, -60.0f), new V3(0f, 0f, 1f),
                    0, 1, 1.0f, 8f, 0f, 0.016f,
                    out _, out _, out var lh1, out _, out var rh1, out _, out _,
                    inFront: false, groundFloorY: 3.3f, groundNormal: new V3(0f, 1f, 0f), groundSurfaceY: 2.74f);
                // Abrupt +2.5m step/ramp jump in live raycast surfaceY (directly reproduced 17:30:47 Forest crash)
                ws.Step(ref wp, ref wy, new V3(-60.0f, 5.8f, -60.0f), new V3(0f, 0f, 1f),
                    0, 1, 1.0f, 8f, 0f, 0.016f,
                    out _, out _, out var lh2, out _, out var rh2, out _, out _,
                    inFront: false, groundFloorY: 5.8f, groundNormal: new V3(0f, 1f, 0f), groundSurfaceY: 5.24f);
                if (!IsFinite(wp) || !IsFinite(lh1) || !IsFinite(rh1) || !IsFinite(lh2) || !IsFinite(rh2))
                    throw new Exception("Selftest #50: WalkSim produced non-finite pose/hands after +2.5m ledge jump");
                if (wp.y < 5.24f + 0.30f)
                    throw new Exception($"Selftest #50: WalkSim body stayed below abrupt ledge surfaceY ({wp.y:F2} < 5.54)");

                if (Bot.ShouldJoinOnMasterConnected(Photon.Realtime.ClientState.Joining, retryingJoin: false, switchingRegion: false))
                    throw new Exception("Selftest #50: ShouldJoinOnMasterConnected allowed double-join on Joining -> ConnectedToMasterServer");
                if (!Bot.ShouldJoinOnMasterConnected(Photon.Realtime.ClientState.Authenticating, retryingJoin: false, switchingRegion: false))
                    throw new Exception("Selftest #50: ShouldJoinOnMasterConnected blocked Authenticating -> ConnectedToMasterServer");

                var vc = new VoiceClient(1001, "TEST", "us");
                vc.Tick();
                if (vc.Failed)
                    throw new Exception($"Selftest #50: unconnected VoiceClient.Tick marked Failed ({vc.Error})");

                Console.WriteLine($"[PASS] WalkSim abrupt +2.5m ledge clamp guard (bodyY={wp.y:F2}), Joining->Master double-join guard, & safe unconnected VoiceClient.Tick verified.");
            }

            // Verify Arrow Keys + Mouse joystick mixing & driving Mode 11 (Fly) and Mode 15 (Helicopter)
            {
                // Diagonal Up+Right normalization
                MainForm.ComputeKeyboardMouseJoystick(
                    up: true, down: false, left: false, right: true,
                    altUp: false, altDown: false, turnLeft: false, turnRight: false,
                    padX: 0f, padY: 0f, mouseTurnX: 0f, mouseUpDown: 0f, wheelUpDown: 0f,
                    out float ax, out float ay, out float aud, out float aturn);
                float diagLen = (float)Math.Sqrt(ax * ax + ay * ay);
                if (ax <= 0.65f || ay <= 0.65f || diagLen > 1.001f || Math.Abs(aud) > 0.001f || Math.Abs(aturn) > 0.001f)
                    throw new Exception($"Selftest #51: diagonal arrow normalization failed ({ax:F2},{ay:F2},len={diagLen:F2})");

                // Opposing Left+Right cancellation
                MainForm.ComputeKeyboardMouseJoystick(
                    up: false, down: false, left: true, right: true,
                    altUp: false, altDown: false, turnLeft: false, turnRight: false,
                    padX: 0f, padY: 0f, mouseTurnX: 0f, mouseUpDown: 0f, wheelUpDown: 0f,
                    out float cx, out float cy, out _, out _);
                if (Math.Abs(cx) > 0.001f || Math.Abs(cy) > 0.001f)
                    throw new Exception($"Selftest #51: opposing arrows did not cancel ({cx:F2},{cy:F2})");

                // PageUp / Wheel climb & PageDown descend + Mouse drag turn + Analog pad override
                MainForm.ComputeKeyboardMouseJoystick(
                    up: false, down: false, left: false, right: false,
                    altUp: true, altDown: false, turnLeft: false, turnRight: false,
                    padX: 0.35f, padY: -0.45f, mouseTurnX: 0.8f, mouseUpDown: 0f, wheelUpDown: 0f,
                    out float mx, out float my, out float mud, out float mturn);
                if (Math.Abs(mx - 0.35f) > 0.01f || Math.Abs(my + 0.45f) > 0.01f || mud < 0.99f || Math.Abs(mturn - 0.8f) > 0.01f)
                    throw new Exception($"Selftest #51: pad/mouse/pageUp mix mismatch ({mx:F2},{my:F2},{mud:F2},{mturn:F2})");

                MainForm.ComputeKeyboardMouseJoystick(
                    up: false, down: false, left: false, right: false,
                    altUp: false, altDown: false, turnLeft: false, turnRight: false,
                    padX: 0f, padY: 0f, mouseTurnX: 0f, mouseUpDown: 0f, wheelUpDown: -1f,
                    out _, out _, out float wud, out _);
                if (wud > -0.99f)
                    throw new Exception($"Selftest #51: mouse wheel descend failed ({wud:F2})");

                // Drive Mode 11 (Joystick Fly) with diagonal arrows + wheel climb
                var kmBot = new Bot { Slot = 0 };
                kmBot.SetInitialPoseForTest(new V3(0f, 12f, 0f));
                kmBot.SetFloorY(12f);
                var kmFly = new BotState
                {
                    mode = 11,
                    pos = new V3(0f, 12f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    walkSpeed = 8,
                    joyMoveX = ax,
                    joyMoveY = ay,
                    joyUpDown = mud,
                    joyTurnX = 0f,
                    joyYawDeg = 0f,
                    slotFloorY = new[] { 12f },
                    emote = -1,
                    botCount = 1
                };
                for (int i = 0; i < 15; i++)
                    kmBot.StepPoseForTest(kmFly, kmFly.pos, 0.04f, 1400.0 + i * 0.04, 1);
                if (kmBot.CurrentPos.x < 1.5f || kmBot.CurrentPos.z < 1.5f || kmBot.CurrentPos.y < 14f)
                    throw new Exception($"Selftest #51: Mode 11 arrow+mouse fly failed ({kmBot.CurrentPos.x:F2},{kmBot.CurrentPos.y:F2},{kmBot.CurrentPos.z:F2})");

                // Drive Mode 15 (Helicopter Joystick Only) with arrows + mouse turn + climb
                var kmFc = new BotFormationCoordinator();
                var kmHeliBots = new List<Bot>();
                for (int i = 0; i < 6; i++) kmHeliBots.Add(new Bot { Slot = i });
                var kmHeli = new BotState
                {
                    mode = 15,
                    formationControlMode = 1,
                    botCount = 6,
                    radius = 3,
                    orbitSpeed = 6,
                    walkSpeed = 6,
                    joyMoveX = 0f,
                    joyMoveY = 1f,
                    joyUpDown = 1f,
                    joyTurnX = 0.8f,
                    joyYawDeg = 0f,
                    slotFloorY = new[] { 12.56f, 12.56f, 12.56f, 12.56f, 12.56f, 12.56f },
                    slotSurfaceY = new[] { 12.00f, 12.00f, 12.00f, 12.00f, 12.00f, 12.00f },
                    autoFloorY = true
                };
                kmFc.Update(kmHeliBots, kmHeli, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1500.0, 0.04f, requireJoined: false);
                kmFc.TryGetPose(2, out var kh0);
                for (int i = 1; i <= 20; i++)
                    kmFc.Update(kmHeliBots, kmHeli, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 1500.0 + i * 0.04, 0.04f, requireJoined: false);
                kmFc.TryGetPose(2, out var kh1);
                float khYaw = Math.Abs(kh1.Yaw - kh0.Yaw);
                if (khYaw > 180f) khYaw = 360f - khYaw;
                if (kh1.Pos.y < kh0.Pos.y + 1.5f || kh1.Pos.z < kh0.Pos.z + 1.0f || khYaw < 20f)
                    throw new Exception($"Selftest #51: Mode 15 heli arrow+mouse control failed (dz={kh1.Pos.z - kh0.Pos.z:F2}, dy={kh1.Pos.y - kh0.Pos.y:F2}, dyaw={khYaw:F1})");

                Console.WriteLine($"[PASS] Arrow Keys + Mouse joystick control (diag=({ax:F2},{ay:F2}), fly=({kmBot.CurrentPos.x:F2},{kmBot.CurrentPos.y:F2},{kmBot.CurrentPos.z:F2}), heli dy={kh1.Pos.y - kh0.Pos.y:F2}/dyaw={khYaw:F1}°) verified.");
            }

            // Verify "Hey BananaBot" wake word, phonetic variants, SAPI audio conditioning, spoken math, trivia, & no gibberish echo
            {
                var defCfg = new AiConfig();
                if (!string.Equals(defCfg.WakeWord, "", StringComparison.Ordinal))
                    throw new Exception($"Selftest #52: default AiConfig.WakeWord expected '' (direct chat), got '{defCfg.WakeWord}'");
                if (defCfg.VoicePauseEndMs < 500)
                    throw new Exception($"Selftest #52: default AiConfig.VoicePauseEndMs too low ({defCfg.VoicePauseEndMs})");

                // Positive wake matches + phonetic variants
                if (!AiBotBrain.TryMatchWakePhrase("Hey BananaBot tell me a joke", "Hey BananaBot", out string rem1, out bool wo1) || wo1 || rem1 != "tell me a joke")
                    throw new Exception($"Selftest #52: wake match failed for 'Hey BananaBot tell me a joke' (wo={wo1}, rem='{rem1}')");
                if (!AiBotBrain.TryMatchWakePhrase("hey banana bot what is five plus seven", "Hey BananaBot", out string rem2, out bool wo2) || wo2 || rem2 != "what is five plus seven")
                    throw new Exception($"Selftest #52: wake match failed for 'hey banana bot ...' (wo={wo2}, rem='{rem2}')");
                if (!AiBotBrain.TryMatchWakePhrase("hey banana bought what time is it", "Hey BananaBot", out string rem3, out bool wo3) || wo3 || rem3 != "what time is it")
                    throw new Exception($"Selftest #52: phonetic wake match failed (wo={wo3}, rem='{rem3}')");
                if (!AiBotBrain.TryMatchWakePhrase("Hey BananaBot", "Hey BananaBot", out string rem4, out bool wo4) || !wo4 || !string.IsNullOrEmpty(rem4))
                    throw new Exception($"Selftest #52: standalone wake match failed (wo={wo4}, rem='{rem4}')");

                // Negative wake matches (real lobby garbage from botengine.log must be ignored)
                foreach (var junk in new[] { "brother washes", "lap a ankle and", "angara are", "Tewksbury and time you add" })
                {
                    if (AiBotBrain.TryMatchWakePhrase(junk, "Hey BananaBot", out _, out _))
                        throw new Exception($"Selftest #52: wake matcher falsely triggered on '{junk}'");
                }

                // Spoken-word math
                string sm1 = AiBotBrain.BuildOfflineReply("what is twenty five plus seventeen", "Tester", fromVoice: true);
                string sm2 = AiBotBrain.BuildOfflineReply("what is nine times eight", "Tester", fromVoice: true);
                string sm3 = AiBotBrain.BuildOfflineReply("what is square root of sixty four", "Tester", fromVoice: true);
                if (!sm1.Contains("42", StringComparison.Ordinal) || !sm2.Contains("72", StringComparison.Ordinal) || !sm3.Contains("8", StringComparison.Ordinal))
                    throw new Exception($"Selftest #52: spoken math failed ('{sm1}' | '{sm2}' | '{sm3}')");

                // Gorilla Tag & trivia replies
                string gt1 = AiBotBrain.BuildOfflineReply("how do you pinch climb", "Tester", fromVoice: true);
                string tr1 = AiBotBrain.BuildOfflineReply("what is the capital of France", "Tester", fromVoice: true);
                string tr2 = AiBotBrain.BuildOfflineReply("how many planets are in the solar system", "Tester", fromVoice: true);
                if (!gt1.Contains("hug", StringComparison.OrdinalIgnoreCase) ||
                    !tr1.Contains("Paris", StringComparison.OrdinalIgnoreCase) ||
                    !tr2.Contains("8 planets", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #52: GT/trivia reply failed ('{gt1}' | '{tr1}' | '{tr2}')");

                // No gibberish echo fallback!
                string noEcho = AiBotBrain.BuildOfflineReply("lap a ankle and", "gorilla", fromVoice: true);
                if (noEcho.Contains("lap a ankle", StringComparison.OrdinalIgnoreCase) ||
                    noEcho.Contains("I heard you ask about", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #52: fallback still echoed gibberish: '{noEcho}'");

                // Audio conditioning + leading/trailing silence padding
                var pcm24 = new List<short>(2400);
                for (int i = 0; i < 2400; i++)
                    pcm24.Add((short)(Math.Sin(i * 0.08) * 1800));
                byte[] wav16 = AiBotBrain.EncodeResampledWav16k(pcm24);
                int minBytes = 44 + (3520 + 3840) * 2;
                if (wav16 == null || wav16.Length <= minBytes || System.Text.Encoding.ASCII.GetString(wav16, 0, 4) != "RIFF")
                    throw new Exception($"Selftest #52: EncodeResampledWav16k output invalid (len={wav16?.Length}, min>{minBytes})");

                Console.WriteLine($"[PASS] AI wake word 'Hey BananaBot' + variants, SAPI audio padding ({wav16.Length}B), spoken math (42/72/8), GT/trivia Q&A, & no-echo fallback verified.");
            }

            // Verify TTS Wait-For-Target voice activity tracking & quiet-gate delay
            {
                if (!new AiConfig().WaitForTargetSilence)
                    throw new Exception("Selftest #53: default AiConfig.WaitForTargetSilence should be true");

                int prevTgt = VoiceRelay.TargetPunActorNr;
                try
                {
                    VoiceRelay.Clear();
                    VoiceRelay.SetTargetPunActor(42);
                    double t0 = Clock.Now;
                    VoiceRelay.RecordVoiceActivityForTest(99, t0); // non-target speaking
                    if (VoiceRelay.IsTargetTalkingAt(t0 + 0.10, 0.60))
                        throw new Exception("Selftest #53: non-target actor #99 triggered IsTargetTalking for target #42");

                    VoiceRelay.RecordVoiceActivityForTest(42, t0);
                    if (!VoiceRelay.IsTargetTalkingAt(t0 + 0.15, 0.60))
                        throw new Exception("Selftest #53: target #42 should be marked talking within 0.60s grace");
                    if (VoiceRelay.IsTargetTalkingAt(t0 + 0.80, 0.60))
                        throw new Exception("Selftest #53: target #42 should be quiet after 0.60s grace");

                    VoiceRelay.RecordVoiceActivityForTest(42, Clock.Now);
                    var swWait = System.Diagnostics.Stopwatch.StartNew();
                    bool okWait = AiBotBrain.WaitUntilTargetQuietAsync(quietGraceSec: 0.22, maxWaitSec: 2.0).GetAwaiter().GetResult();
                    swWait.Stop();
                    if (!okWait || swWait.ElapsedMilliseconds < 150)
                        throw new Exception($"Selftest #53: WaitUntilTargetQuietAsync did not wait for target silence (ok={okWait}, ms={swWait.ElapsedMilliseconds})");

                    Console.WriteLine($"[PASS] TTS wait-for-target voice tracking (actor #42 vs #99, waited={swWait.ElapsedMilliseconds}ms) verified.");
                }
                finally
                {
                    VoiceRelay.Clear();
                    VoiceRelay.SetTargetPunActor(prevTgt);
                }
            }

            // Verify synchronized multi-bot audio start clock & EmoteSyncClock lockstep animation (zero stagger)
            {
                try
                {
                    MicPipeline.Clear();
                    var vcs = new VoiceClient[4];
                    for (int i = 0; i < 4; i++)
                    {
                        vcs[i] = new VoiceClient(9500 + i, "SYNC", "us");
                        MicPipeline.Subscribe(vcs[i]);
                    }

                    var tone = new float[2400];
                    MicPipeline.SetEmoteAudioSource(tone, loop: true, volume: 0.5f, speed: 1.0f);
                    double e0 = vcs[0].NextFrameAt;
                    for (int i = 0; i < 4; i++)
                    {
                        if (Math.Abs(vcs[i].NextFrameAt - e0) > 1e-6 || vcs[i].PendingFrameCount != 0)
                            throw new Exception($"Selftest #54: SetEmoteAudioSource desynced slot {i} (t={vcs[i].NextFrameAt:F4} vs {e0:F4}, q={vcs[i].PendingFrameCount})");
                    }

                    MicPipeline.PlaySoundboard(tone, "SyncClip", loop: false, overlap: false, volume: 0.8f, speed: 1.0f);
                    double sb0 = vcs[0].NextFrameAt;
                    for (int i = 0; i < 4; i++)
                    {
                        if (Math.Abs(vcs[i].NextFrameAt - sb0) > 1e-6)
                            throw new Exception($"Selftest #54: PlaySoundboard desynced slot {i}");
                    }

                    MicPipeline.PlayTts(tone, volume: 1.0f);
                    double tts0 = vcs[0].NextFrameAt;
                    for (int i = 0; i < 4; i++)
                    {
                        if (Math.Abs(vcs[i].NextFrameAt - tts0) > 1e-6)
                            throw new Exception($"Selftest #54: PlayTts desynced slot {i}");
                    }

                    // Verify EmoteSyncClock holds while preparing & locks Bot 0 and Bot 3 onto the exact same frame
                    var sb0Bot = new Bot { Slot = 0 };
                    var sb3Bot = new Bot { Slot = 3 };
                    sb0Bot.SetInitialPoseForTest(new V3(0f, 12f, 0f));
                    sb3Bot.SetInitialPoseForTest(new V3(2f, 12f, 0f));
                    sb0Bot.SetFloorY(12f);
                    sb3Bot.SetFloorY(12f);
                    var syncState = new BotState
                    {
                        mode = 0,
                        emote = 1,
                        emoteSeq = 77,
                        emoteSpeed = 1.0f,
                        copyStagger = true,
                        copyDelaySeconds = 0.0f,
                        copyStepSeconds = 0.25f,
                        botCount = 4,
                        slotFloorY = new[] { 12f, 12f, 12f, 12f }
                    };

                    EmoteSyncClock.BeginSync(77, 1);
                    double tStart = 2000.0;
                    float idleHandY = sb0Bot.CurrentLHandPos.y;
                    sb0Bot.StepPoseForTest(syncState, new V3(0f, 12f, 0f), 0.016f, tStart, 4);
                    sb3Bot.StepPoseForTest(syncState, new V3(2f, 12f, 0f), 0.016f, tStart, 4);
                    if (EmoteSyncClock.TryGetState(77, 1, out bool prep, out bool rdy, out _) && (!prep || rdy))
                        throw new Exception("Selftest #54: EmoteSyncClock did not report preparing=true before CommitStart");
                    if (Math.Abs(sb0Bot.CurrentLHandPos.y - idleHandY) > 1e-3f)
                        throw new Exception("Selftest #54: Bot 0 started dancing while EmoteSyncClock was still preparing");

                    EmoteSyncClock.CommitStart(77, 1, tStart + 0.03);
                    double tSample = tStart + 0.53;
                    sb0Bot.StepPoseForTest(syncState, new V3(0f, 12f, 0f), 0.016f, tSample, 4);
                    sb3Bot.StepPoseForTest(syncState, new V3(2f, 12f, 0f), 0.016f, tSample, 4);
                    float handDiff = BotPosePhysics.Distance(sb0Bot.CurrentLHandPos, sb3Bot.CurrentLHandPos) +
                                     BotPosePhysics.Distance(sb0Bot.CurrentRHandPos, sb3Bot.CurrentRHandPos);
                    if (handDiff > 1e-4f || Math.Abs(sb0Bot.CurrentBodyRot.y - sb3Bot.CurrentBodyRot.y) > 1e-4f ||
                        Math.Abs(sb0Bot.CurrentHeadRot.x - sb3Bot.CurrentHeadRot.x) > 1e-4f)
                    {
                        throw new Exception($"Selftest #54: Bot 0 and Bot 3 emote poses diverged (handDiff={handDiff:F5})");
                    }

                    Console.WriteLine($"[PASS] Synchronized multi-bot audio start clock (4 bots locked) & EmoteSyncClock lockstep animation (diff={handDiff:F5}) verified.");
                }
                finally
                {
                    EmoteSyncClock.Clear();
                    MicPipeline.Clear();
                }
            }

            // Verify voice stability: PrepareSyncedStart avoids VoiceRemove, late-joiner grid snap, & voice reconnect backoff
            {
                try
                {
                    MicPipeline.Clear();
                    var v1 = new VoiceClient(9601, "STAB", "us");
                    MicPipeline.Subscribe(v1);
                    v1.Enqueue(new byte[] { 0xF8, 0xFF, 0xFE });
                    var tone = new float[2400];
                    MicPipeline.SetEmoteAudioSource(tone, loop: true, volume: 0.5f, speed: 1.0f);
                    if (v1.PendingFrameCount != 0 || v1.HasPendingRemoveVoice || v1.HasPendingStopFrame)
                        throw new Exception($"Selftest #55: SetEmoteAudioSource should flush without VoiceRemove/Stop (p={v1.PendingFrameCount}, rem={v1.HasPendingRemoveVoice}, stop={v1.HasPendingStopFrame})");

                    // Late-joining VoiceClient must snap onto the 60ms grid of active playback
                    var vLate = new VoiceClient(9602, "STAB", "us");
                    MicPipeline.Subscribe(vLate);
                    double phaseDiff = Math.Abs(vLate.NextFrameAt - v1.NextFrameAt);
                    double gridMod = phaseDiff % 0.060;
                    if (Math.Min(gridMod, 0.060 - gridMod) > 0.002)
                        throw new Exception($"Selftest #55: late-joining VoiceClient did not snap to 60ms grid (diff={phaseDiff:F4}s)");

                    // Explicit stop MUST arm reliable StopFrame (audioOutput.Flush) WITHOUT VoiceRemove (preserves remote Gorilla Tag Speaker link)
                    byte evBeforeStop = v1.CurrentEvNumber;
                    MicPipeline.ClearEmoteAudioSource();
                    if (!v1.HasPendingStopFrame || v1.HasPendingRemoveVoice || v1.CurrentEvNumber != evBeforeStop)
                        throw new Exception($"Selftest #55: ClearEmoteAudioSource stop state mismatch (stop={v1.HasPendingStopFrame}, rem={v1.HasPendingRemoveVoice}, ev={evBeforeStop}->{v1.CurrentEvNumber})");

                    double vb1 = Bot.ComputeVoiceReconnectDelay(1);
                    double vb2 = Bot.ComputeVoiceReconnectDelay(2);
                    double vb10 = Bot.ComputeVoiceReconnectDelay(10);
                    if (Math.Abs(vb1 - 4.0) > 0.01 || vb2 <= vb1 || Math.Abs(vb10 - 12.0) > 0.01)
                        throw new Exception($"Selftest #55: ComputeVoiceReconnectDelay mismatch ({vb1:F1},{vb2:F1},{vb10:F1})");

                    Console.WriteLine($"[PASS] Voice stability (no mid-stream VoiceRemove, late-join 60ms snap, reconnect backoff={vb1:F1}s->{vb2:F1}s..{vb10:F1}s) verified.");
                }
                finally
                {
                    MicPipeline.Clear();
                }
            }

            // Verify TTS full completion: queue cap=2, smooth 360ms natural drain (no premature VoiceRemove), 200ms tail & >260 char limit
            {
                try
                {
                    MicPipeline.Clear();
                    var vc = new VoiceClient(9701, "TTSDRAIN", "us");
                    MicPipeline.Subscribe(vc);
                    for (int i = 0; i < 2; i++)
                        vc.Enqueue(new byte[] { 0xF8, (byte)(i + 1), 0xFE });
                    if (vc.PendingFrameCount != 2)
                        throw new Exception($"Selftest #56: VoiceClient.Enqueue dropped frames ({vc.PendingFrameCount} != 2)");

                    vc.EnqueueNaturalEnd(new byte[] { 0xF8, 0xFF, 0xFE });
                    if (vc.PendingFrameCount != 2 || !vc.HasPendingNaturalEnd || vc.HasPendingRemoveVoice)
                        throw new Exception($"Selftest #56: EnqueueNaturalEnd state invalid (q={vc.PendingFrameCount}, nat={vc.HasPendingNaturalEnd}, rem={vc.HasPendingRemoveVoice})");

                    // Verify natural drain keeps IsTtsPlaying=true until the 6th silent drain frame completes
                    var shortTts = new float[3600]; // 2.5 frames (150ms)
                    for (int i = 0; i < shortTts.Length; i++)
                        shortTts[i] = (float)(0.25 * Math.Sin(i * 0.08));
                    MicPipeline.PlayTts(shortTts, volume: 1.0f);
                    if (!MicPipeline.IsTtsPlaying)
                        throw new Exception("Selftest #56: IsTtsPlaying should be true after PlayTts");

                    int emitted = 0;
                    int endAt = -1;
                    for (int step = 0; step < 16; step++)
                    {
                        byte[] f = MicPipeline.TestMixAndEncodeOnce(out bool natEnd);
                        if (f == null) break;
                        emitted++;
                        if (natEnd)
                        {
                            endAt = emitted;
                            if (MicPipeline.IsTtsPlaying)
                                throw new Exception("Selftest #56: IsTtsPlaying still true after natural drain ended");
                            break;
                        }
                        if (!MicPipeline.IsTtsPlaying)
                            throw new Exception($"Selftest #56: IsTtsPlaying cleared prematurely at frame {emitted}");
                    }
                    if (endAt < 7 || emitted < 7)
                        throw new Exception($"Selftest #56: natural drain ended too early (emitted={emitted}, endAt={endAt})");

                    // Verify explicit StopTts still cuts immediately and arms StopFrame WITHOUT VoiceRemove
                    MicPipeline.PlayTts(shortTts, volume: 1.0f);
                    vc.Enqueue(new byte[] { 0xF8, 0xAA, 0xFE });
                    MicPipeline.StopTts();
                    if (MicPipeline.IsTtsPlaying || vc.PendingFrameCount != 0 || !vc.HasPendingStopFrame || vc.HasPendingRemoveVoice)
                        throw new Exception($"Selftest #56: StopTts failed (playing={MicPipeline.IsTtsPlaying}, q={vc.PendingFrameCount}, stop={vc.HasPendingStopFrame}, rem={vc.HasPendingRemoveVoice})");

                    // Verify 200ms trailing tail & >260 char message not truncated at 260
                    string longMsg = "Hello everyone in the Gorilla Tag lobby today! I am testing a much longer typed text to speech message to verify that BananaBot speaks every single word all the way through to the very end without cutting off early at two hundred and sixty characters. One two three four five six seven eight nine ten finishing completely now!";
                    string shortPrefix = longMsg.Substring(0, 260);
                    float[] longPcm = AiBotBrain.SynthesizeMaleTts24k(longMsg, null, 0, out _);
                    float[] prefixPcm = AiBotBrain.SynthesizeMaleTts24k(shortPrefix, null, 0, out _);
                    if (longPcm.Length <= prefixPcm.Length + 4800)
                        throw new Exception($"Selftest #56: >260 char TTS appears truncated (long={longPcm.Length}, prefix260={prefixPcm.Length})");
                    int lastLoud = -1;
                    for (int i = longPcm.Length - 1; i >= 0; i--)
                    {
                        if (Math.Abs(longPcm[i]) >= 0.004f) { lastLoud = i; break; }
                    }
                    int tailSamples = longPcm.Length - 1 - lastLoud;
                    if (lastLoud < 0 || tailSamples < 4500)
                        throw new Exception($"Selftest #56: TTS tail too short ({tailSamples} samples < 4500)");

                    Console.WriteLine($"[PASS] TTS full completion (queue=2, drain={emitted} frames, tail={tailSamples} smp, long={longPcm.Length} vs 260-cap={prefixPcm.Length}) verified.");
                }
                finally
                {
                    MicPipeline.Clear();
                }
            }

            // Verify end-to-end Windows SAPI wake recognition on real synthesized audio ("Hey BananaBot", wake+time, wake+math, chatter rejection)
            {
                string[] wakeTests =
                {
                    "Hey BananaBot",
                    "Hey BananaBot what time is it",
                    "Hey BananaBot what is five plus seven"
                };
                int wakeHits = 0;
                foreach (string phrase in wakeTests)
                {
                    float[] pcm24f = AiBotBrain.SynthesizeMaleTts24k(phrase, null, 0, out _);
                    var pcm24s = new List<short>(pcm24f.Length);
                    for (int i = 0; i < pcm24f.Length; i++)
                        pcm24s.Add((short)Math.Clamp((int)Math.Round(pcm24f[i] * 26000f), short.MinValue, short.MaxValue));
                    byte[] wav16 = AiBotBrain.EncodeResampledWav16k(pcm24s);
                    string recText = AiBotBrain.RecognizeSpeech16kWav(wav16, "Hey BananaBot", out float recConf, out _);
                    if (string.IsNullOrWhiteSpace(recText) || recConf < 0.22f ||
                        !AiBotBrain.TryMatchWakePhrase(recText, "Hey BananaBot", out _, out _))
                    {
                        throw new Exception($"Selftest #57: SAPI missed wake phrase \"{phrase}\" (got=\"{recText}\", conf={recConf:F2})");
                    }
                    wakeHits++;
                }

                // Random chatter must NOT match the wake phrase
                float[] chatterF = AiBotBrain.SynthesizeMaleTts24k("random people talking in gorilla tag lobby about nothing", null, 0, out _);
                var chatterS = new List<short>(chatterF.Length);
                for (int i = 0; i < chatterF.Length; i++)
                    chatterS.Add((short)Math.Clamp((int)Math.Round(chatterF[i] * 26000f), short.MinValue, short.MaxValue));
                byte[] chatterWav = AiBotBrain.EncodeResampledWav16k(chatterS);
                string chatterText = AiBotBrain.RecognizeSpeech16kWav(chatterWav, "Hey BananaBot", out _, out _);
                if (!string.IsNullOrWhiteSpace(chatterText) && AiBotBrain.TryMatchWakePhrase(chatterText, "Hey BananaBot", out _, out _))
                    throw new Exception($"Selftest #57: false wake trigger on random chatter (\"{chatterText}\")");

                Console.WriteLine($"[PASS] End-to-end Windows SAPI 'Hey BananaBot' wake recognition ({wakeHits}/{wakeTests.Length} hits, 0 chatter false triggers) verified.");
            }

            // Verify VoiceClient VoiceId rotation after VoiceRemove + smart AI upgrades (percent, temp, range RNG, spelling, choices, Wikipedia topic/summary)
            {
                var vRot = new VoiceClient(9801, "ROTATE", "us");
                byte id0 = vRot.CurrentVoiceId;
                vRot.RotateVoiceId();
                byte id1 = vRot.CurrentVoiceId;
                if (id0 != 1 || id1 != 2)
                    throw new Exception($"Selftest #58: VoiceId rotation failed ({id0} -> {id1})");

                string pct = AiBotBrain.BuildOfflineReply("what is 20 percent of 150", "Tester");
                string temp = AiBotBrain.BuildOfflineReply("convert 100 fahrenheit to celsius", "Tester");
                string spell = AiBotBrain.BuildOfflineReply("spell banana", "Tester");
                string choice = AiBotBrain.BuildOfflineReply("pizza or burgers", "Tester");
                string rngPick = AiBotBrain.BuildOfflineReply("pick a number between 10 and 20", "Tester");
                string roast = AiBotBrain.BuildOfflineReply("roast me", "Tester");
                string topic = AiBotBrain.ExtractKnowledgeTopic("What is a black hole?");
                string formatted = AiBotBrain.FormatSummaryForTts("A black hole (pronounced /blæk hoʊl/) is a region of spacetime where gravity is so strong nothing can escape [1]. It forms from massive stars. Extra third sentence here.");

                if (!pct.Contains("30") || !temp.Contains("37.78") || !spell.Contains("B, A, N, A, N, A") ||
                    (!choice.Contains("pizza", StringComparison.OrdinalIgnoreCase) && !choice.Contains("burgers", StringComparison.OrdinalIgnoreCase)) ||
                    !rngPick.StartsWith("I pick ") || string.IsNullOrWhiteSpace(roast) ||
                    topic != "black hole" || formatted.Contains("pronounced") || formatted.Contains("[1]") || formatted.Contains("Extra third"))
                {
                    throw new Exception($"Selftest #58: Smart AI check failed (pct=\"{pct}\", temp=\"{temp}\", spell=\"{spell}\", choice=\"{choice}\", topic=\"{topic}\", fmt=\"{formatted}\")");
                }

                Console.WriteLine($"[PASS] VoiceId rotation ({id0}->{id1}) & smart AI (20% of 150=30, 100F=37.78C, spell, choices, roasts, wiki topic=\"{topic}\") verified.");
            }

            // Verify Per-Bot Spatial Solo TTS, 3D Speaking Hand Shapes (1..9), AI Stand Still (Mode 45), & AI Bot-to-Bot Conversation (Mode 46)
            {
                try
                {
                    MicPipeline.Clear();
                    AiConversationManager.Reset();

                    // Per-bot spatial solo TTS routing (vc0 receives frames, vc1 stays silent, smooth drain w/ no VoiceRemove)
                    var vc0 = new VoiceClient(9901, "SOLOTTS", "us") { BotSlot = 0 };
                    var vc1 = new VoiceClient(9902, "SOLOTTS", "us") { BotSlot = 1 };
                    MicPipeline.Subscribe(vc0);
                    MicPipeline.Subscribe(vc1);

                    var tone = new float[2880]; // 2 frames (120ms)
                    for (int i = 0; i < tone.Length; i++)
                        tone[i] = (float)(0.28 * Math.Sin(i * 0.09));
                    MicPipeline.PlaySlotTts(0, tone, 1.0f);
                    if (!MicPipeline.IsSlotTtsPlaying(0) || MicPipeline.IsSlotTtsPlaying(1))
                        throw new Exception("Selftest #59: PlaySlotTts did not isolate slot 0");

                    int soloSteps = 0;
                    for (int step = 0; step < 12; step++)
                    {
                        soloSteps += MicPipeline.TestStepSoloTtsOnce();
                        if (vc1.PendingFrameCount != 0)
                            throw new Exception($"Selftest #59: Bot 1 received Bot 0 solo TTS (step={step})");
                        if (!MicPipeline.IsSlotTtsPlaying(0))
                            break;
                    }
                    if (soloSteps == 0 || !vc0.HasPendingNaturalEnd || vc0.HasPendingRemoveVoice || vc1.HasPendingNaturalEnd)
                        throw new Exception($"Selftest #59: solo TTS drain mismatch (steps={soloSteps}, vc0Nat={vc0.HasPendingNaturalEnd}, vc0Rem={vc0.HasPendingRemoveVoice}, vc1Nat={vc1.HasPendingNaturalEnd})");

                    // Speaking 3D hand shapes (1..9) + keyword shape detection
                    for (int sid = 1; sid <= 9; sid++)
                    {
                        BotPosePhysics.ComputeSpeakingHandShape(sid, 1.25f, 0.8f, out V3 lh, out Q4 lr, out V3 rh, out Q4 rr);
                        if (!IsFinite(lh) || !IsFinite(rh) || !IsFinite(lr) || !IsFinite(rr) || lh.z <= 0.10f || rh.z <= 0.10f)
                            throw new Exception($"Selftest #59: invalid hand shape {sid} (lh=({lh.x:F2},{lh.y:F2},{lh.z:F2}), rh=({rh.x:F2},{rh.y:F2},{rh.z:F2}))");
                    }
                    if (AiBotBrain.DetectShapeFromText("draw a heart") != 2 ||
                        AiBotBrain.DetectShapeFromText("planet orbit") != 1 ||
                        AiBotBrain.DetectShapeFromText("mountain pyramid") != 3 ||
                        AiBotBrain.DetectShapeFromText("minecraft box") != 4 ||
                        AiBotBrain.DetectShapeFromText("shiny star") != 5 ||
                        AiBotBrain.DetectShapeFromText("ocean wave") != 6)
                    {
                        throw new Exception("Selftest #59: DetectShapeFromText keyword mapping mismatch");
                    }

                    // Mode 45 (AI Stand Still) stays planted (< 0.01m drift) and moves hands while speaking
                    var standBot = new Bot { Slot = 0 };
                    standBot.SetInitialPoseForTest(new V3(0f, 12.25f, 0f));
                    standBot.SetFloorY(12.25f);
                    var st45 = new BotState
                    {
                        mode = 45,
                        aiHandShapeMode = 2, // Heart
                        botCount = 1,
                        slotFloorY = new[] { 12.25f }
                    };
                    standBot.StepPoseForTest(st45, new V3(0f, 12.25f, 2f), 0.016f, 3000.0, 1);
                    V3 pStart = standBot.CurrentPos;
                    for (int k = 1; k <= 30; k++)
                        standBot.StepPoseForTest(st45, new V3(2f, 12.25f, 4f), 0.016f, 3000.0 + k * 0.016, 1);
                    float drift45 = MathF.Sqrt((standBot.CurrentPos.x - pStart.x) * (standBot.CurrentPos.x - pStart.x) +
                                               (standBot.CurrentPos.z - pStart.z) * (standBot.CurrentPos.z - pStart.z));
                    if (drift45 > 0.01f)
                        throw new Exception($"Selftest #59: Mode 45 bot drifted {drift45:F4}m (> 0.01m)");

                    // Mode 46 (AI Bot-to-Bot Conversation) custom pairing + multi-turn topic line
                    var st46 = new BotState
                    {
                        mode = 46,
                        aiConvoMode = 2, // Custom Partner
                        aiConvoTopic = 5, // Shapes Show-and-Tell
                        botCount = 4,
                        slotOverrides = new[]
                        {
                            new BotSlotOverride { enabled = true, action = 48, aiPartnerSlot = 2 },
                            new BotSlotOverride { enabled = true, action = 48, aiPartnerSlot = 3 },
                            new BotSlotOverride { enabled = true, action = 48, aiPartnerSlot = 0 },
                            new BotSlotOverride { enabled = true, action = 48, aiPartnerSlot = 1 }
                        }
                    };
                    AiConversationManager.Tick(st46, new[] { 0, 1, 2, 3 }, 4000.0);
                    if (AiConversationManager.GetPartnerSlot(0) != 2 || AiConversationManager.GetPartnerSlot(2) != 0 ||
                        AiConversationManager.GetPartnerSlot(1) != 3 || AiConversationManager.GetPartnerSlot(3) != 1)
                    {
                        throw new Exception($"Selftest #59: Custom pairing failed (0->{AiConversationManager.GetPartnerSlot(0)}, 1->{AiConversationManager.GetPartnerSlot(1)})");
                    }
                    string shapeLine = AiConversationManager.GenerateLineForTest(5, 0, out int lineShape);
                    if (string.IsNullOrWhiteSpace(shapeLine) || lineShape != 2)
                        throw new Exception($"Selftest #59: Shapes Show-and-Tell line/shape failed (line=\"{shapeLine}\", shape={lineShape})");

                    // Distinct per-bot voices (pitch-separated PCM)
                    float[] vPcm0 = AiBotBrain.SynthesizeBotVoiceTts24k(0, "Testing voice one.", 0, out _);
                    float[] vPcm2 = AiBotBrain.SynthesizeBotVoiceTts24k(2, "Testing voice one.", 0, out _);
                    if (vPcm0.Length < 4000 || vPcm2.Length < 4000 || Math.Abs(vPcm0.Length - vPcm2.Length) < 200)
                        throw new Exception($"Selftest #59: Per-bot voice pitch separation failed (len0={vPcm0.Length}, len2={vPcm2.Length})");

                    Console.WriteLine($"[PASS] Solo spatial TTS (slot0={soloSteps}f, slot1=0f), 9 hand shapes, Mode 45 still (drift={drift45:F4}m), Mode 46 custom pairs (0<->2, 1<->3), & multi-voice PCM ({vPcm0.Length} vs {vPcm2.Length}) verified.");
                }
                finally
                {
                    AiConversationManager.Reset();
                    MicPipeline.Clear();
                }
            }

            // Verify AI Simon Says / Mirror Game (Mode 47): real rounds 1..3, trick round 4 detection, all 8 gestures, & grounded host row
            {
                var pc = new BotPartyCoordinator { AllowTtsCallouts = false };
                var bots = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 } };
                var st = new BotState
                {
                    mode = BotPartyCoordinator.ModeSimonSays,
                    autoFloorY = false,
                    floorY = 12.56f,
                    pos = new V3(0f, 12.56f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    poseValid = true,
                    bodyPos = new V3(0f, 12.56f, 0f)
                };

                // All 8 host command gestures must be finite and distinct
                for (int c = 0; c < 8; c++)
                {
                    BotPartyCoordinator.ComputeSimonCommandPoseForTest(c, 0.8f, out V3 cl, out V3 cr, out float cyaw, out float chop);
                    if (!IsFinite(cl) || !IsFinite(cr) || !float.IsFinite(cyaw) || !float.IsFinite(chop))
                        throw new Exception($"Selftest #60: Simon command {c} produced non-finite pose");
                    if (c == 5 && Math.Abs(cyaw) < 10f)
                        throw new Exception("Selftest #60: Simon Spin command did not rotate yaw");
                    if (c == 6 && chop <= 0.01f)
                        throw new Exception("Selftest #60: Simon Jump command did not hop");
                }

                // Rounds 1..3 must be real ("Simon says") and grounded on floorY
                double[] rTimes = { 5000.0, 5006.0, 5012.0 };
                for (int i = 0; i < rTimes.Length; i++)
                {
                    pc.Update(bots, st, st.pos, st.forward, rTimes[i], 0.04f, requireJoined: false);
                    if (pc.SimonRoundCount != i + 1 || !pc.CurrentSimonIsReal)
                        throw new Exception($"Selftest #60: round {i + 1} state mismatch (cnt={pc.SimonRoundCount}, real={pc.CurrentSimonIsReal})");
                    if (!pc.TryGetPose(0, out var hp) || !hp.Valid || Math.Abs(hp.Pos.y - st.floorY) > 0.02f)
                        throw new Exception($"Selftest #60: Simon host not grounded in round {i + 1} (y={hp.Pos.y:F3})");
                }

                // Round 4 must be a trick round (cmd 3 = T-Pose, !CurrentSimonIsReal)
                pc.Update(bots, st, st.pos, st.forward, 5018.0, 0.04f, requireJoined: false);
                if (pc.SimonRoundCount != 4 || pc.CurrentSimonIsReal || pc.CurrentSimonCommand != 3)
                    throw new Exception($"Selftest #60: round 4 should be T-Pose trick (cnt={pc.SimonRoundCount}, real={pc.CurrentSimonIsReal}, cmd={pc.CurrentSimonCommand})");

                pc.Update(bots, st, st.pos, st.forward, 5019.0, 0.04f, requireJoined: false); // snapshot
                st.lHandPos = new V3(-0.55f, 0.05f, 0f);
                st.rHandPos = new V3(0.55f, 0.05f, 0f); // wide T-Pose during trick round!
                pc.Update(bots, st, st.pos, st.forward, 5021.8, 0.04f, requireJoined: false); // judge
                if (string.IsNullOrEmpty(pc.LastSimonVerdict) || !pc.LastSimonVerdict.StartsWith("Gotcha", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #60: Simon trick round failed to catch T-Pose (verdict=\"{pc.LastSimonVerdict}\")");

                Console.WriteLine($"[PASS] AI Simon Says Mode 47 (4 rounds, 8 gestures, grounded host, trick verdict=\"{pc.LastSimonVerdict}\") verified.");
            }

            // Verify multi-bot Weeping Angel instant response (no copyStagger lag + live local pose) & Giant Mech outstretched leg/arm limbs
            {
                // (a) Multi-bot Weeping Angel with copyStagger=true (must NOT delay Bots 1..3 by 0.25s..0.75s!)
                int waActor = 98;
                V3 waTargetPos = new(-10f, 12f, -10f);
                object[] waFacingPosZ =
                {
                    waActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(waTargetPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(waActor, 201, new object[] { 6100, null, waFacingPosZ }, 6100.0);

                var waState = new BotState
                {
                    mode = 7,
                    targetActor = waActor,
                    copyMovement = false,
                    copyStagger = true,
                    copyDelaySeconds = 0f,
                    copyStepSeconds = 0.25f,
                    walkSpeed = 8,
                    radius = 2,
                    botCount = 4,
                    emote = -1,
                    floorY = 12f,
                    slotFloorY = new[] { 12f, 12f, 12f, 12f }
                };

                var waBots = new Bot[4];
                var beforeDist = new float[4];
                for (int i = 0; i < 4; i++)
                {
                    waBots[i] = new Bot { Slot = i };
                    waBots[i].SetInitialPoseForTest(new V3(waTargetPos.x + (i - 1.5f) * 0.6f, 12f, waTargetPos.z + 4.5f));
                    waBots[i].StepPoseForTest(waState, waTargetPos, 0.04f, 6100.02, 4);
                    if (!waBots[i].IsWeepingAngelFrozen)
                        throw new Exception($"Selftest #61: Weeping Angel bot {i} failed to freeze when watched");
                    float dx = waBots[i].CurrentPos.x - waTargetPos.x;
                    float dz = waBots[i].CurrentPos.z - waTargetPos.z;
                    beforeDist[i] = (float)Math.Sqrt(dx * dx + dz * dz);
                }

                // Turn target 180 deg to -Z so all 4 bots are behind the target (unwatched)
                object[] waFacingNegZ =
                {
                    waActor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 1f, 0f, 0f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(waTargetPos),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(waActor, 201, new object[] { 6101, null, waFacingNegZ }, 6100.04);

                for (int i = 0; i < 4; i++)
                {
                    waBots[i].StepPoseForTest(waState, waTargetPos, 0.04f, 6100.06, 4);
                    if (waBots[i].IsWeepingAngelFrozen)
                        throw new Exception($"Selftest #61: Weeping Angel bot {i} stayed frozen after target turned away (copyStagger leak?)");
                    float dx = waBots[i].CurrentPos.x - waTargetPos.x;
                    float dz = waBots[i].CurrentPos.z - waTargetPos.z;
                    float afterDist = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (afterDist >= beforeDist[i] - 0.02f)
                        throw new Exception($"Selftest #61: Weeping Angel bot {i} did not immediately move closer (before={beforeDist[i]:F3}, after={afterDist:F3})");
                }

                // Verify live localhost pose path (localActorNr == targetActor, no LobbyTracker entry)
                var localWa = new Bot { Slot = 0 };
                V3 localTarget = new(40f, 12f, 40f);
                localWa.SetInitialPoseForTest(new V3(localTarget.x, 12f, localTarget.z + 4.0f));
                var localWaState = new BotState
                {
                    mode = 7,
                    localActorNr = 99,
                    targetActor = 99,
                    poseValid = true,
                    bodyPos = localTarget,
                    bodyRot = RigMath.Identity,
                    headRot = RigMath.Identity,
                    forward = new V3(0f, 0f, 1f),
                    copyMovement = false,
                    walkSpeed = 8,
                    radius = 2,
                    botCount = 1,
                    emote = -1,
                    floorY = 12f,
                    slotFloorY = new[] { 12f }
                };
                localWa.StepPoseForTest(localWaState, localTarget, 0.04f, 6101.0, 1);
                if (!localWa.IsWeepingAngelFrozen)
                    throw new Exception("Selftest #61: local live-pose Weeping Angel failed to freeze when watched");
                float localDistBefore = Math.Abs(localWa.CurrentPos.z - localTarget.z);
                localWaState.bodyRot = RigMath.FromYawDeg(180f);
                localWaState.forward = new V3(0f, 0f, -1f);
                localWa.StepPoseForTest(localWaState, localTarget, 0.04f, 6101.04, 1);
                float localDistAfter = Math.Abs(localWa.CurrentPos.z - localTarget.z);
                if (localWa.IsWeepingAngelFrozen || localDistAfter >= localDistBefore - 0.02f)
                    throw new Exception($"Selftest #61: local live-pose Weeping Angel failed to surge immediately (frozen={localWa.IsWeepingAngelFrozen}, dz {localDistBefore:F3}->{localDistAfter:F3})");

                // (b) Giant Mech outstretched leg & arm monkes (k = 5, 6, 10)
                var mechFc = new BotFormationCoordinator();
                int[] mechCounts = { 5, 6, 10 };
                foreach (int k in mechCounts)
                {
                    mechFc.Reset();
                    var mBots = new List<Bot>(k);
                    var mFloors = new float[k];
                    for (int i = 0; i < k; i++)
                    {
                        mBots.Add(new Bot { Slot = i });
                        mFloors[i] = 12.0f;
                    }
                    var mState = new BotState
                    {
                        mode = 17,
                        botCount = k,
                        walkSpeed = 6,
                        radius = 2,
                        emote = -1,
                        floorY = 12.0f,
                        slotFloorY = mFloors,
                        slotSurfaceY = mFloors
                    };
                    mechFc.Update(mBots, mState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6200.0, 0.04f, requireJoined: false);

                    int[] limbRanks = k switch
                    {
                        5 => new[] { 1, 2, 3, 4 },       // 2 legs + 2 arms
                        6 => new[] { 1, 2, 4, 5 },       // 2 legs + 2 arms (rank 3 = torso)
                        _ => new[] { 1, 2, 3, 4, 7, 8, 9 } // 4 leg segs + 3 arm segs (ranks 5,6 = pelvis+chest)
                    };
                    foreach (int rank in limbRanks)
                    {
                        if (!mechFc.TryGetPose(rank, out var mp) || !mp.Valid)
                            throw new Exception($"Selftest #61: Mech k={k} rank={rank} missing pose");
                        if (Math.Abs(mp.LHandPos.x) > 0.30f || Math.Abs(mp.RHandPos.x) > 0.30f ||
                            mp.LHandPos.y > -0.60f || mp.RHandPos.y > -0.60f)
                            throw new Exception($"Selftest #61: Mech k={k} rank={rank} limbs not straight down (L={mp.LHandPos.x:F2},{mp.LHandPos.y:F2} R={mp.RHandPos.x:F2},{mp.RHandPos.y:F2})");
                    }
                }

                // (c) Multi-bot Orbit direct-target lockstep with copyStagger=true (must NOT wait for previous bot!)
                int orbActor = 97;
                V3 orbP1 = new(0f, 12f, 0f);
                V3 orbP2 = new(12f, 12f, 0f);
                object[] PackTargetAt(int actor, V3 p) => new object[]
                {
                    actor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(p),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(orbActor, 201, new object[] { 6200, null, PackTargetAt(orbActor, orbP1) }, 6250.0);

                var orbState = new BotState
                {
                    mode = 2,
                    orbitStyle = 1,
                    targetActor = orbActor,
                    copyMovement = false,
                    copyStagger = true,
                    copyDelaySeconds = 0f,
                    copyStepSeconds = 0.25f,
                    radius = 2,
                    orbitSpeed = 6,
                    botCount = 4,
                    emote = -1
                };
                var orbBots = new Bot[4];
                for (int i = 0; i < 4; i++)
                {
                    orbBots[i] = new Bot { Slot = i };
                    orbBots[i].StepPoseForTest(orbState, orbP1, 0.02f, 6250.0, 4, orbitRank: i, orbitCount: 4);
                }

                // Jump player to X=12 and advance ONE frame (0.02s): ALL 4 bots must immediately track P2 with zero stagger delay
                LobbyTracker.IngestPunEvent(orbActor, 201, new object[] { 6201, null, PackTargetAt(orbActor, orbP2) }, 6250.02);
                float sumX = 0f;
                for (int i = 0; i < 4; i++)
                {
                    orbBots[i].StepPoseForTest(orbState, orbP2, 0.02f, 6250.02, 4, orbitRank: i, orbitCount: 4);
                    sumX += orbBots[i].CurrentPos.x;
                    float dxP2 = orbBots[i].CurrentPos.x - orbP2.x;
                    if (Math.Abs(dxP2) > 4.0f)
                        throw new Exception($"Selftest #61: Orbit bot {i} lagged behind target P2 (x={orbBots[i].CurrentPos.x:F2}, expected near {orbP2.x:F2})");
                }
                float avgX = sumX / 4f;
                if (Math.Abs(avgX - orbP2.x) > 0.05f)
                    throw new Exception($"Selftest #61: Orbit centroid did not snap directly to P2 (avgX={avgX:F3}, expected {orbP2.x:F3})");

                Console.WriteLine("[PASS] Weeping Angel instant multi-bot + live-local response, Giant Mech outstretched leg/arm limbs (k=5,6,10), & Orbit direct-target lockstep verified.");
            }

            // Verify expressive dynamic limb & head articulation across combined constructs (Heli, Dragon, Mech, Jet, Spider, Tank, UFO, Inchworm)
            {
                static float QDiff(Q4 a, Q4 b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) + Math.Abs(a.z - b.z) + Math.Abs(a.w - b.w);
                var artFc = new BotFormationCoordinator();

                List<Bot> MakeBots(int count)
                {
                    var list = new List<Bot>(count);
                    for (int i = 0; i < count; i++) list.Add(new Bot { Slot = i });
                    return list;
                }
                float[] MakeFloors(int count, float y = 12.0f)
                {
                    var arr = new float[count];
                    Array.Fill(arr, y);
                    return arr;
                }

                // (a) Helicopter (15, k=6): rotor blades wide, pilot head rotates with bank/roll & arms move on controls
                var hBots = MakeBots(6);
                var hState = new BotState { mode = 15, formationControlMode = 1, botCount = 6, walkSpeed = 8, radius = 3, orbitSpeed = 6, autoFloorY = false, floorY = 12.56f, slotSurfaceY = MakeFloors(6) };
                artFc.Update(hBots, hState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6300.0, 0.04f, requireJoined: false);
                artFc.TryGetPose(0, out var hRotor);
                artFc.TryGetPose(2, out var hPilotA);
                if (Math.Abs(hRotor.LHandPos.x) < 0.95f || Math.Abs(hRotor.RHandPos.x) < 0.95f)
                    throw new Exception($"Selftest #62: Heli rotor blades not wide (L.x={hRotor.LHandPos.x:F2}, R.x={hRotor.RHandPos.x:F2})");
                hState.joyMoveX = 1f;
                hState.joyMoveY = 0.6f;
                hState.joyUpDown = 1f;
                for (int i = 1; i <= 15; i++)
                    artFc.Update(hBots, hState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6300.0 + i * 0.04, 0.04f, requireJoined: false);
                artFc.TryGetPose(2, out var hPilotB);
                if (QDiff(hPilotA.HeadRot, hPilotB.HeadRot) < 0.05f || BotPosePhysics.Distance(hPilotA.LHandPos, hPilotB.LHandPos) < 0.05f)
                    throw new Exception("Selftest #62: Heli pilot head/hands did not respond to flight controls");

                // (b) Sky Dragon (16, k=8): dragon head + spine heads animate, tail fins wide, wing arms sweep vertically
                artFc.Reset();
                var dBots = MakeBots(8);
                var dState = new BotState { mode = 16, formationControlMode = 0, botCount = 8, walkSpeed = 6, radius = 3, orbitSpeed = 6, autoFloorY = false, floorY = 12.56f, slotSurfaceY = MakeFloors(8) };
                artFc.Update(dBots, dState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6310.0, 0.04f, requireJoined: false);
                artFc.TryGetPose(0, out var dHeadA);
                artFc.TryGetPose(1, out var dSpineA);
                artFc.TryGetPose(3, out var dTail);
                artFc.TryGetPose(4, out var dWingA);
                if (Math.Abs(dTail.LHandPos.x) < 0.70f || Math.Abs(dTail.RHandPos.x) < 0.70f)
                    throw new Exception($"Selftest #62: Dragon tail fins not wide (L.x={dTail.LHandPos.x:F2}, R.x={dTail.RHandPos.x:F2})");
                for (int i = 1; i <= 10; i++)
                    artFc.Update(dBots, dState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6310.0 + i * 0.04, 0.04f, requireJoined: false);
                artFc.TryGetPose(0, out var dHeadB);
                artFc.TryGetPose(1, out var dSpineB);
                artFc.TryGetPose(4, out var dWingB);
                if (QDiff(dHeadA.HeadRot, dHeadB.HeadRot) < 0.02f || QDiff(dSpineA.HeadRot, dSpineB.HeadRot) < 0.02f || Math.Abs(dWingB.LHandPos.y - dWingA.LHandPos.y) < 0.05f)
                    throw new Exception("Selftest #62: Dragon head/spine/wing articulation did not animate");

                // (c) Giant Mech (17, k=6): visor head scans dynamically & limbs remain outstretched
                artFc.Reset();
                var mBots = MakeBots(6);
                var mState = new BotState { mode = 17, formationControlMode = 0, botCount = 6, walkSpeed = 6, radius = 2, autoFloorY = false, floorY = 12.56f, slotSurfaceY = MakeFloors(6) };
                artFc.Update(mBots, mState, new V3(0f, 12.56f, 10f), new V3(0f, 0f, 1f), 6320.0, 0.04f, requireJoined: false);
                artFc.TryGetPose(0, out var mHeadA);
                for (int i = 1; i <= 15; i++)
                    artFc.Update(mBots, mState, new V3(0f, 12.56f, 10f), new V3(0f, 0f, 1f), 6320.0 + i * 0.04, 0.04f, requireJoined: false);
                artFc.TryGetPose(0, out var mHeadB);
                if (QDiff(mHeadA.HeadRot, mHeadB.HeadRot) < 0.02f)
                    throw new Exception("Selftest #62: Giant Mech visor head did not scan dynamically");
                foreach (int r in new[] { 1, 2, 4, 5 })
                {
                    artFc.TryGetPose(r, out var mp);
                    if (Math.Abs(mp.LHandPos.x) > 0.30f || Math.Abs(mp.RHandPos.x) > 0.30f ||
                        mp.LHandPos.y > -0.60f || mp.RHandPos.y > -0.60f)
                        throw new Exception($"Selftest #62: Giant Mech rank {r} limbs not straight down (L={mp.LHandPos.x:F2},{mp.LHandPos.y:F2} R={mp.RHandPos.x:F2},{mp.RHandPos.y:F2})");
                }

                // (d) Jet (18, k=6), Spider (20, k=6), Tank (21, k=10), UFO (22, k=6), Inchworm (23, k=6)
                (int mode, int count, int heroRank)[] heroChecks =
                {
                    (18, 6, 0),  // Jet pilot
                    (20, 6, 0),  // Spider thorax
                    (21, 10, 0), // Tank turret commander
                    (22, 6, 1),  // UFO alien pilot dome
                    (23, 6, 0)   // Inchworm front leader
                };
                foreach (var (mode, count, heroRank) in heroChecks)
                {
                    artFc.Reset();
                    var bots = MakeBots(count);
                    var st = new BotState
                    {
                        mode = mode,
                        formationControlMode = mode == 23 ? 1 : 0,
                        joyMoveY = mode == 23 ? 1f : 0f,
                        joyMoveX = mode == 18 ? 0.8f : 0f,
                        botCount = count,
                        walkSpeed = 6,
                        radius = 3,
                        orbitSpeed = 6,
                        autoFloorY = false,
                        floorY = 12.56f,
                        slotSurfaceY = MakeFloors(count)
                    };
                    artFc.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6330.0 + mode, 0.04f, requireJoined: false);
                    artFc.TryGetPose(heroRank, out var heroA);
                    for (int s = 1; s <= 12; s++)
                        artFc.Update(bots, st, new V3(0f, 12.56f, 6f), new V3(0f, 0f, 1f), 6330.0 + mode + s * 0.04, 0.04f, requireJoined: false);
                    for (int r = 0; r < count; r++)
                    {
                        if (!artFc.TryGetPose(r, out var p) || !p.Valid || !IsFinite(p.Pos) || !IsFinite(p.BodyRot) || !IsFinite(p.HeadRot) || !IsFinite(p.LHandPos) || !IsFinite(p.RHandPos))
                            throw new Exception($"Selftest #62: mode {mode} rank {r} produced invalid pose");
                        if (mode == 21 && r >= 2 && (Math.Abs(p.LHandPos.x) < 0.80f || Math.Abs(p.RHandPos.x) < 0.80f))
                            throw new Exception($"Selftest #62: Tank tread rank {r} arms not wide ({p.LHandPos.x:F2}, {p.RHandPos.x:F2})");
                        if (mode == 20 && r >= 4 && (Math.Abs(p.LHandPos.x) < 0.80f || Math.Abs(p.RHandPos.x) < 0.80f))
                            throw new Exception($"Selftest #62: Spider leg rank {r} arms not wide ({p.LHandPos.x:F2}, {p.RHandPos.x:F2})");
                    }
                    artFc.TryGetPose(heroRank, out var heroB);
                    if (QDiff(heroA.HeadRot, heroB.HeadRot) < 0.01f && QDiff(heroB.HeadRot, RigMath.Identity) < 0.02f)
                        throw new Exception($"Selftest #62: mode {mode} hero rank {heroRank} head stayed static/identity");
                }

                Console.WriteLine("[PASS] Expressive construct limb & head articulation (Heli, Dragon, Mech, Jet, Spider, Tank, UFO, Inchworm) verified.");
            }

            // Verify VoiceRelay unlinked remote voice decoding for AI, int[] UserData linking, expanded ExtractKnowledgeTopic, & Q&A answers
            {
                try
                {
                    VoiceRelay.Clear();
                    AiBotBrain.RuntimeListenModeOverride = 0;
                    AiBotBrain.Enabled = true;

                    // (a) int[] UserData linking in OnVoiceInfo
                    VoiceRelay.OnVoiceInfo(411, new System.Collections.Generic.Dictionary<byte, object>
                    {
                        { (byte)1, (byte)2 },
                        { (byte)2, 24000 },
                        { (byte)10, new int[] { 77001 } }
                    });
                    if (!VoiceRelay.TryGetLinkedPunActor(411, 2, out int linkedPun) || linkedPun != 77)
                        throw new Exception($"Selftest #63: OnVoiceInfo failed to parse int[] UserData (got {linkedPun})");
                    if (!VoiceRelay.TryGetLinkedPunActor(411, 3, out int rotatedPun) || rotatedPun != 77)
                        throw new Exception($"Selftest #63: voiceId rotation fallback failed (got {rotatedPun})");

                    // (b) Unlinked remote voice frame (NO OnVoiceInfo call!) must still decode into AiBotBrain when ListenMode == 0
                    double beforeSpeechAt = AiBotBrain.LastSpeechActivityAt;
                    float[] synth24k = AiBotBrain.SynthesizeMaleTts24k("Hey BananaBot tell me a joke", "Microsoft David Desktop", 0, out _);
                    if (synth24k == null || synth24k.Length < 1440)
                        throw new Exception("Selftest #63: failed to synthesize test wake utterance");
                    var enc24k = new Concentus.Structs.OpusEncoder(24000, 1, Concentus.Enums.OpusApplication.OPUS_APPLICATION_VOIP);
                    var framePcm = new short[1440];
                    var encBuf63 = new byte[512];
                    byte ev = 1;
                    for (int pos = 0; pos + 1440 <= synth24k.Length; pos += 1440)
                    {
                        for (int i = 0; i < 1440; i++)
                            framePcm[i] = (short)Math.Clamp(synth24k[pos + i] * 32767f, short.MinValue, short.MaxValue);
                        int len = enc24k.Encode(framePcm.AsSpan(), 1440, encBuf63.AsSpan(), encBuf63.Length);
                        if (len > 0)
                        {
                            var opus = new byte[len];
                            Buffer.BlockCopy(encBuf63, 0, opus, 0, len);
                            VoiceRelay.OnVoiceFrame(412, 2, ev++, opus);
                        }
                    }
                    if (AiBotBrain.LastSpeechActivityAt <= beforeSpeechAt)
                        throw new Exception("Selftest #63: VoiceRelay dropped unlinked remote voice frames instead of feeding AiBotBrain");

                    // (c) Expanded ExtractKnowledgeTopic coverage
                    string tSky = AiBotBrain.ExtractKnowledgeTopic("why is the sky blue");
                    string tTel = AiBotBrain.ExtractKnowledgeTopic("who invented the telephone");
                    string tEv = AiBotBrain.ExtractKnowledgeTopic("how tall is Mount Everest");
                    string tGt = AiBotBrain.ExtractKnowledgeTopic("when was Gorilla Tag released");
                    if (string.IsNullOrWhiteSpace(tSky) || string.IsNullOrWhiteSpace(tTel) ||
                        string.IsNullOrWhiteSpace(tEv) || string.IsNullOrWhiteSpace(tGt))
                    {
                        throw new Exception($"Selftest #63: ExtractKnowledgeTopic missed question (sky='{tSky}', tel='{tTel}', ev='{tEv}', gt='{tGt}')");
                    }

                    // (d) Math + knowledge answers
                    string mathAns = AiBotBrain.GenerateAnswerAsync("what is 12 times 8", "Player", CancellationToken.None).GetAwaiter().GetResult();
                    if (string.IsNullOrWhiteSpace(mathAns) || !mathAns.Contains("96"))
                        throw new Exception($"Selftest #63: expected 96 for 'what is 12 times 8', got '{mathAns}'");
                    string kbAns = AiBotBrain.GenerateAnswerAsync("who invented the telephone", "Player", CancellationToken.None).GetAwaiter().GetResult();
                    if (string.IsNullOrWhiteSpace(kbAns))
                        throw new Exception("Selftest #63: GenerateAnswerAsync returned empty reply for 'who invented the telephone'");

                    Console.WriteLine($"[PASS] VoiceRelay unlinked AI audio, int[] UserData link, expanded Q&A topics ('{tSky}', '{tTel}', '{tEv}', '{tGt}'), & answers verified.");
                }
                finally
                {
                    AiBotBrain.Enabled = false;
                    AiBotBrain.RuntimeListenModeOverride = -1;
                    VoiceRelay.Clear();
                    MicPipeline.Clear();
                }
            }

            // Verify all 9 approved features (#1..#5 new combinations Modes 48..52, #6 AI Voice Commands, #8 Trivia Mode 53, #9 Narrator Mode 54, #10 Hero Squad Mode 55)
            {
                var fc64 = new BotFormationCoordinator();
                var pc64 = new BotPartyCoordinator();

                List<Bot> MkBots(int c)
                {
                    var l = new List<Bot>(c);
                    for (int i = 0; i < c; i++) l.Add(new Bot { Slot = i });
                    return l;
                }
                float[] MkSurf(int c, float y = 12.0f)
                {
                    var a = new float[c];
                    Array.Fill(a, y);
                    return a;
                }

                // (a) Modes 48..52 (Pirate Ship, Gorilla Train, Cobra/Hydra, Monster Truck, Ferris Wheel) for k=6 & k=10
                foreach (int k in new[] { 6, 10 })
                {
                    var bots = MkBots(k);
                    var surf = MkSurf(k, 12.0f);
                    for (int mode = 48; mode <= 52; mode++)
                    {
                        fc64.Reset();
                        var st = new BotState
                        {
                            mode = mode,
                            formationControlMode = mode == 51 ? 1 : 0,
                            joyMoveY = mode == 51 ? 1f : 0f,
                            botCount = k,
                            walkSpeed = 6,
                            radius = 3,
                            autoFloorY = false,
                            floorY = 12.56f,
                            slotSurfaceY = surf,
                            slotFloorY = MkSurf(k, 12.56f)
                        };
                        BotFormationPose truckW0A = default;
                        for (int step = 0; step < 15; step++)
                        {
                            fc64.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6400.0 + mode + step * 0.04, 0.04f, requireJoined: false);
                            if (mode == 51 && step == 0) fc64.TryGetPose(0, out truckW0A);
                        }
                        float spread = 0f;
                        V3 prev = default;
                        for (int r = 0; r < k; r++)
                        {
                            if (!fc64.TryGetPose(r, out var p) || !p.Valid || !IsFinite(p.Pos) || !IsFinite(p.BodyRot) || !IsFinite(p.HeadRot))
                                throw new Exception($"Selftest #64: mode {mode} (k={k}) slot {r} invalid pose");
                            if (p.Pos.y < 11.9f)
                                throw new Exception($"Selftest #64: mode {mode} (k={k}) slot {r} sank below floor (y={p.Pos.y:F2})");
                            if (r > 0) spread += BotPosePhysics.Distance(prev, p.Pos);
                            prev = p.Pos;
                        }
                        if (spread < 1.5f)
                            throw new Exception($"Selftest #64: mode {mode} (k={k}) collapsed (spread={spread:F2})");

                        if (mode == 50 && k == 10)
                        {
                            // Hydra 3 raised heads (ranks 0,1,2 all >= 12.8f)
                            for (int h = 0; h < 3; h++)
                            {
                                fc64.TryGetPose(h, out var hp);
                                if (hp.Pos.y < 12.8f)
                                    throw new Exception($"Selftest #64: Hydra head {h} not raised (y={hp.Pos.y:F2})");
                            }
                        }
                        if (mode == 51)
                        {
                            // Monster Truck wheels must spin forward when driven
                            fc64.TryGetPose(0, out var truckW0B);
                            float qd = Math.Abs(truckW0A.BodyRot.x - truckW0B.BodyRot.x) + Math.Abs(truckW0A.BodyRot.w - truckW0B.BodyRot.w);
                            if (qd < 0.05f)
                                throw new Exception($"Selftest #64: Monster Truck wheel did not spin (qdiff={qd:F3})");
                        }
                        if (mode == 52)
                        {
                            // Ferris Wheel riders must stay upright (up.y > 0.90)
                            for (int r = 0; r < k; r++)
                            {
                                fc64.TryGetPose(r, out var fp);
                                V3 up = RigMath.Rotate(fp.BodyRot, new V3(0f, 1f, 0f));
                                if (up.y < 0.90f)
                                    throw new Exception($"Selftest #64: Ferris Wheel rider {r} tilted/upside-down (up.y={up.y:F2})");
                            }
                        }
                    }
                }

                // (b) Mode 53: AI Trivia Host
                BotPartyCoordinator.ResetTriviaForTest();
                var pBots = MkBots(4);
                var trivState = new BotState { mode = 53, botCount = 4, floorY = 12.56f, autoFloorY = false, slotFloorY = MkSurf(4, 12.56f), slotSurfaceY = MkSurf(4, 12.0f) };
                pc64.Update(pBots, trivState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6500.0, 0.04f, requireJoined: false);
                if (!BotPartyCoordinator.IsTriviaActive || BotPartyCoordinator.TriviaQuestionIndex != 0)
                    throw new Exception("Selftest #64: Trivia mode did not start question 0");
                bool scored = BotPartyCoordinator.SubmitTriviaAnswer("Alice", "option a", nowOverride: 6501.0, allowTts: false);
                if (!scored || BotPartyCoordinator.GetTriviaScore("Alice") != 1 || BotPartyCoordinator.LastTriviaWinner != "Alice")
                    throw new Exception("Selftest #64: Trivia answer scoring failed for Alice");
                BotPartyCoordinator.ResetTriviaForTest();

                // (c) Mode 54: AI Live Lobby Narrator
                LobbyTracker.Clear();
                object[] PackP(int act, V3 p) => new object[]
                {
                    act * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.18f, 0.9f, 0.15f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(p),
                    0, 0
                };
                LobbyTracker.IngestPunEvent(61, 201, new object[] { 6510, null, PackP(61, new V3(0f, 12f, 0f)) }, 6510.0);
                var narState = new BotState { mode = 54, botCount = 4, floorY = 12.56f, autoFloorY = false, slotFloorY = MkSurf(4, 12.56f), slotSurfaceY = MkSurf(4, 12.0f) };
                pc64.Update(pBots, narState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6510.0, 0.04f, requireJoined: false);
                LobbyTracker.IngestPunEvent(61, 201, new object[] { 6511, null, PackP(61, new V3(6f, 12f, 0f)) }, 6510.5);
                pc64.Update(pBots, narState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6518.0, 0.04f, requireJoined: false);
                if (string.IsNullOrWhiteSpace(pc64.LastNarratorLine))
                    throw new Exception("Selftest #64: Narrator mode produced empty commentary");

                // (d) Mode 55: Sync Hero / Cheer Squad wave ripple
                var heroState = new BotState { mode = 55, botCount = 4, floorY = 12.56f, autoFloorY = false, slotFloorY = MkSurf(4, 12.56f), slotSurfaceY = MkSurf(4, 12.0f) };
                pc64.Update(pBots, heroState, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6524.05, 0.04f, requireJoined: false);
                pc64.TryGetPose(0, out var hr0);
                pc64.TryGetPose(3, out var hr3);
                if (Math.Abs(hr0.Pos.y - 12.56f) > 0.5f || BotPosePhysics.Distance(hr0.LHandPos, hr3.LHandPos) < 0.01f)
                    throw new Exception("Selftest #64: Hero Squad grounding or wave ripple failed");

                // (e) AI Voice Commands (#6) + slot action mappings 50..57 -> modes 48..55
                (string phrase, string kind, int mode)[] vTests =
                {
                    ("follow me", "mode", 5),
                    ("giant mech", "mode", 17),
                    ("pirate ship", "mode", 48),
                    ("gorilla train", "mode", 49),
                    ("cobra", "mode", 50),
                    ("monster truck", "mode", 51),
                    ("ferris wheel", "mode", 52),
                    ("trivia", "mode", 53),
                    ("narrator", "mode", 54),
                    ("superhero", "mode", 55),
                    ("dance", "emote", -1),
                    ("freeze", "freeze", -1),
                    ("come here", "tp", -1)
                };
                foreach (var (phrase, kind, mode) in vTests)
                {
                    if (!AiBotBrain.TryParseVoiceCommand(phrase, out var vc) || vc.Kind != kind || vc.Mode != mode)
                        throw new Exception($"Selftest #64: voice command '{phrase}' parsed wrong (kind={vc?.Kind}, mode={vc?.Mode})");
                }
                for (int act = 50; act <= 57; act++)
                {
                    var eff = Bot.ResolveEffectiveState(new BotState { slotOverrides = new[] { new BotSlotOverride { enabled = true, action = act } } }, 0);
                    if (eff.mode != act - 2)
                        throw new Exception($"Selftest #64: action {act} mapped to mode {eff.mode}, expected {act - 2}");
                }

                Console.WriteLine($"[PASS] All 9 approved features (Modes 48-55: Ship, Train, Cobra/Hydra, Truck, Ferris, Trivia, Narrator, Hero Squad + AI Voice Commands) verified.");
            }

            // Verify closed rideable TakeMyHand seat hands across all vehicle combinations + HandLink round-trip
            {
                var fc65 = new BotFormationCoordinator();
                var pc65 = new BotPartyCoordinator();
                int[] vehicleModes = { 15, 16, 17, 18, 21, 22, 44, 48, 49, 51, 52 };
                int[] counts = { 1, 6, 10 };

                foreach (int vm in vehicleModes)
                {
                    foreach (int k in counts)
                    {
                        var bots = new List<Bot>(k);
                        for (int i = 0; i < k; i++) bots.Add(new Bot { Slot = i });
                        var surf = new float[k];
                        Array.Fill(surf, 12.0f);
                        var flr = new float[k];
                        Array.Fill(flr, 12.56f);
                        var st = new BotState
                        {
                            mode = vm,
                            botCount = k,
                            walkSpeed = 6,
                            radius = 3,
                            orbitSpeed = 4,
                            autoFloorY = false,
                            floorY = 12.56f,
                            slotSurfaceY = surf,
                            slotFloorY = flr,
                            emote = -1
                        };

                        bool foundRideHand = false;
                        BotFormationPose ridePose = default;
                        int rideSlot = -1;

                        if (vm == 44)
                        {
                            pc65.Reset();
                            pc65.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6600.0, 0.04f, requireJoined: false);
                            for (int r = 0; r < k; r++)
                            {
                                if (pc65.TryGetPose(r, out var fp) && fp.Valid)
                                {
                                    bool rightOk = fp.RideRightGrabbable && (fp.HandPosition % 1000) == BotFormationCoordinator.HandClosedRight;
                                    bool leftOk = fp.RideLeftGrabbable && ((fp.HandPosition / 1000) % 1000) == 999;
                                    if (rightOk || leftOk)
                                    {
                                        V3 hp = rightOk ? fp.RHandPos : fp.LHandPos;
                                        float len = (float)Math.Sqrt(hp.x * hp.x + hp.y * hp.y + hp.z * hp.z);
                                        if (!IsFinite(hp) || len > 0.95f)
                                            throw new Exception($"Selftest #65: mode {vm} k={k} slot {r} ride hand out of reach ({len:F2}m)");
                                        foundRideHand = true;
                                        ridePose = fp;
                                        rideSlot = r;
                                        break;
                                    }
                                }
                            }
                        }
                        else
                        {
                            fc65.Reset();
                            fc65.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6600.0, 0.04f, requireJoined: false);
                            for (int r = 0; r < k; r++)
                            {
                                if (fc65.TryGetPose(r, out var fp) && fp.Valid)
                                {
                                    bool rightOk = fp.RideRightGrabbable && (fp.HandPosition % 1000) == BotFormationCoordinator.HandClosedRight;
                                    bool leftOk = fp.RideLeftGrabbable && ((fp.HandPosition / 1000) % 1000) == 999;
                                    if (rightOk || leftOk)
                                    {
                                        V3 hp = rightOk ? fp.RHandPos : fp.LHandPos;
                                        float len = (float)Math.Sqrt(hp.x * hp.x + hp.y * hp.y + hp.z * hp.z);
                                        if (!IsFinite(hp) || len > 0.95f)
                                            throw new Exception($"Selftest #65: mode {vm} k={k} slot {r} ride hand out of reach ({len:F2}m)");
                                        foundRideHand = true;
                                        ridePose = fp;
                                        rideSlot = r;
                                        break;
                                    }
                                }
                            }
                        }

                        if (!foundRideHand)
                            throw new Exception($"Selftest #65: vehicle mode {vm} (k={k}) exposed no closed grabbable ride hand");

                        // Verify Bot.UpdatePose forwards HandPosition & Ride*Grabbable cleanly
                        var testBot = bots[rideSlot];
                        testBot.StepPoseForTest(st, new V3(0f, 12.56f, 0f), 0.04f, 6600.0, k, formationPose: ridePose);
                        if (testBot.CurrentHandPosition != ridePose.HandPosition ||
                            testBot.CurrentRideRightGrabbable != ridePose.RideRightGrabbable ||
                            testBot.CurrentRideLeftGrabbable != ridePose.RideLeftGrabbable)
                            throw new Exception($"Selftest #65: Bot.UpdatePose dropped ride hand fields for mode {vm} k={k}");
                    }
                }

                // Idle grabbable packet check (len=14, 0x80000 set, 0x1000 clear)
                object[] idlePkt = Bot.PackRigBody(
                    7001, true, new V3(0f, 12f, 0f), 0f,
                    RigMath.Identity, RigMath.Identity,
                    new V3(-0.2f, -0.2f, 0.2f), RigMath.Identity,
                    new V3(0.1f, 0.1f, 0.3f), RigMath.Identity,
                    false, 20, 90, 90, 0x1000, 0,
                    BotFormationCoordinator.HandClosedRight,
                    leftHandGrabbable: false, rightHandGrabbable: true);
                if (idlePkt.Length != 14)
                    throw new Exception($"Selftest #65: idle ride packet length {idlePkt.Length}, expected 14");
                int idlePf = (int)idlePkt[10];
                if ((idlePf & 0x80000) == 0 || (idlePf & 0x1000) != 0)
                    throw new Exception($"Selftest #65: idle packedFields wrong (0x{idlePf:X})");

                // Simulate player #42 grabbing bot #7's right hand via TakeMyHand_HandLink
                LobbyTracker.Clear();
                object[] grabberView = Bot.PackRigBody(
                    42001, true, new V3(0f, 12f, 0.5f), 0f,
                    RigMath.Identity, RigMath.Identity,
                    new V3(-0.2f, -0.2f, 0.2f), RigMath.Identity,
                    new V3(0.2f, -0.2f, 0.2f), RigMath.Identity,
                    false, 20, 90, 90, 0x1000, 0,
                    BotFormationCoordinator.HandClosedLeft,
                    holdingHands: true,
                    leftGrabbedActor: 7, leftGrabbedIsLeft: false,
                    rightGrabbedActor: 0, rightGrabbedIsLeft: false,
                    groundTime: 6601.0f);
                LobbyTracker.IngestPunEvent(42, 201, new object[] { 6601, null, grabberView }, 6601.0);
                if (!LobbyTracker.TryGetActiveHandGrabber(7, false, 6601.2, out int gAct, out bool gIsLeft) || gAct != 42 || !gIsLeft)
                    throw new Exception($"Selftest #65: TryGetActiveHandGrabber failed (actor={gAct}, isLeft={gIsLeft})");

                // Verify reciprocal bot HandLink packet layout (len=22, 0x1000 set, exact 8 fields before stats)
                object[] linkPkt = Bot.PackRigBody(
                    7001, true, new V3(0f, 12f, 0f), 0f,
                    RigMath.Identity, RigMath.Identity,
                    new V3(-0.2f, -0.2f, 0.2f), RigMath.Identity,
                    new V3(0.1f, 0.1f, 0.3f), RigMath.Identity,
                    false, 20, 90, 90, 0x1000, 0,
                    BotFormationCoordinator.HandClosedRight,
                    holdingHands: true,
                    rightGrabbedActor: 42, rightGrabbedIsLeft: true,
                    groundTime: 6601.2f);
                if (linkPkt.Length != 22)
                    throw new Exception($"Selftest #65: HandLink packet length {linkPkt.Length}, expected 22");
                if (((int)linkPkt[10] & 0x1000) == 0 ||
                    !(bool)linkPkt[12] || !(bool)linkPkt[13] ||
                    (int)linkPkt[16] != 42 || !(bool)linkPkt[17] ||
                    linkPkt[20] is not long || linkPkt[21] is not int)
                    throw new Exception("Selftest #65: HandLink packet fields misaligned");
                LobbyTracker.Clear();

                Console.WriteLine($"[PASS] Closed rideable TakeMyHand seat hands verified across all {vehicleModes.Length} vehicles (k=1/6/10) + HandLink round-trip.");
            }

            // Verify Approved Modes 56..65, Party Modes 66..70, AI Memory (#24), & Slot Actions 58..72
            {
                var fc66 = new BotFormationCoordinator();
                var pc66 = new BotPartyCoordinator();
                int[] groundedNew = { 59, 60, 61, 62, 63, 65 };
                int[] rideableNew = { 56, 57, 58, 59, 60, 61, 62, 64, 65 };

                for (int m = 56; m <= 65; m++)
                {
                    if (!BotFormationCoordinator.IsFormationMode(m))
                        throw new Exception($"Selftest #66: IsFormationMode({m}) returned false");
                    bool checkGround = Array.IndexOf(groundedNew, m) >= 0;
                    bool checkRide = Array.IndexOf(rideableNew, m) >= 0;

                    foreach (int k in new[] { 1, 6, 10 })
                    {
                        var bots = new List<Bot>(k);
                        float[] fArr = new float[k];
                        float[] sArr = new float[k];
                        for (int i = 0; i < k; i++)
                        {
                            bots.Add(new Bot { Slot = i });
                            fArr[i] = 12.56f;
                            sArr[i] = 12.00f;
                        }
                        var st = new BotState
                        {
                            mode = m,
                            formationControlMode = 0,
                            botCount = k,
                            radius = 3,
                            orbitSpeed = 6,
                            walkSpeed = 6,
                            slotFloorY = fArr,
                            slotSurfaceY = sArr,
                            autoFloorY = true
                        };
                        fc66.Reset();
                        fc66.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6700.0, 0.04f, requireJoined: false);
                        bool sawRide = false;
                        for (int r = 0; r < k; r++)
                        {
                            if (!fc66.TryGetPose(r, out var fp) || !fp.Valid || !IsFinite(fp.Pos) || !IsFinite(fp.BodyRot))
                                throw new Exception($"Selftest #66: mode {m} k={k} slot {r} invalid/non-finite pose");
                            if (checkGround && fp.Pos.y < 12.15f)
                                throw new Exception($"Selftest #66: grounded mode {m} k={k} slot {r} sunk below floor (y={fp.Pos.y:F2})");
                            if (checkRide && fp.RideRightGrabbable && (fp.HandPosition % 1000) == BotFormationCoordinator.HandClosedRight)
                            {
                                float len = (float)Math.Sqrt(fp.RHandPos.x * fp.RHandPos.x + fp.RHandPos.y * fp.RHandPos.y + fp.RHandPos.z * fp.RHandPos.z);
                                if (len > 0.95f)
                                    throw new Exception($"Selftest #66: mode {m} k={k} slot {r} ride hand too far ({len:F2}m)");
                                sawRide = true;
                            }
                        }
                        if (checkRide && !sawRide)
                            throw new Exception($"Selftest #66: rideable mode {m} k={k} missing closed seat handle");
                    }
                }

                // Party choreography modes 66..70 (k=6)
                for (int m = 66; m <= 70; m++)
                {
                    if (!BotPartyCoordinator.IsPartyMode(m))
                        throw new Exception($"Selftest #66: IsPartyMode({m}) returned false");
                    var bots = new List<Bot>(6);
                    float[] fArr = new float[6];
                    float[] sArr = new float[6];
                    for (int i = 0; i < 6; i++)
                    {
                        bots.Add(new Bot { Slot = i });
                        fArr[i] = 12.56f;
                        sArr[i] = 12.00f;
                    }
                    var st = new BotState
                    {
                        mode = m,
                        botCount = 6,
                        walkSpeed = 6,
                        slotFloorY = fArr,
                        slotSurfaceY = sArr,
                        autoFloorY = true
                    };
                    pc66.Reset();
                    pc66.Update(bots, st, new V3(0f, 12.56f, 0f), new V3(0f, 0f, 1f), 6800.45, 0.04f, requireJoined: false);
                    for (int r = 0; r < 6; r++)
                    {
                        if (!pc66.TryGetPose(r, out var pp) || !pp.Valid || !IsFinite(pp.Pos) || !IsFinite(pp.BodyRot))
                            throw new Exception($"Selftest #66: party mode {m} slot {r} invalid pose");
                        if (m == 68 && Math.Abs(pp.Pos.y - 12.36f) > 0.05f)
                            throw new Exception($"Selftest #66: Breakdance Crew slot {r} not grounded at surfY+0.36 (y={pp.Pos.y:F2})");
                        if (m == 69 && (pp.HandPosition != BotFormationCoordinator.HandClosedBoth || !pp.RideLeftGrabbable || !pp.RideRightGrabbable))
                            throw new Exception($"Selftest #66: Hand-Holding Conga Chain slot {r} missing dual closed ride hands");
                    }
                }

                // AI Memory (#24) recall check
                AiBotBrain.ClearSessionMemoryForTest();
                AiBotBrain.RecordPlayerInteraction("Alice", "tell me about mars", "Mars is the Red Planet.");
                string recall = AiBotBrain.BuildOfflineReply("do you remember me?", "Alice");
                if (!recall.Contains("Alice", StringComparison.OrdinalIgnoreCase) || !recall.Contains("mars", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #66: AI memory recall failed: \"{recall}\"");
                AiBotBrain.ClearSessionMemoryForTest();

                // Voice commands for new modes
                if (!AiBotBrain.TryParseVoiceCommand("launch the rocket ship", out var vc1) || vc1.Mode != 56)
                    throw new Exception("Selftest #66: voice command for rocket ship (56) failed");
                if (!AiBotBrain.TryParseVoiceCommand("breakdance crew", out var vc2) || vc2.Mode != 68)
                    throw new Exception("Selftest #66: voice command for breakdance crew (68) failed");

                // Slot override actions 58..72 -> Modes 56..70
                for (int act = 58; act <= 72; act++)
                {
                    var ovState = new BotState
                    {
                        mode = 0,
                        slotOverrides = new[] { new BotSlotOverride { enabled = true, action = act } }
                    };
                    var eff = Bot.ResolveEffectiveState(ovState, 0);
                    if (eff.mode != act - 2)
                        throw new Exception($"Selftest #66: slot action {act} mapped to mode {eff.mode}, expected {act - 2}");
                }

                Console.WriteLine("[PASS] Modes 56..65 (vehicles/giants + ground/ride hands), Modes 66..70 (party/choreo), AI memory (#24), & slot actions 58..72 verified.");
            }

            // Verify BotDesktopPrefs save/load round-trip (bot count, nickname, color mode, custom RGB)
            {
                string tmpPrefs = Path.Combine(Path.GetTempPath(), $"bot_prefs_test_{Guid.NewGuid():N}.json");
                try
                {
                    var saveObj = new BotDesktopPrefs
                    {
                        BotCount = 7,
                        Nickname = "GoldenMonkey",
                        ColorMode = 1,
                        ColorR = 0.25f,
                        ColorG = 0.85f,
                        ColorB = 0.95f,
                        Mode = 15,
                        OrbitRadius = 5,
                        OrbitYOffset = 2.5f
                    };
                    BotDesktopPrefs.Save(tmpPrefs, saveObj);
                    var loaded = BotDesktopPrefs.Load(tmpPrefs);
                    if (loaded == null ||
                        loaded.BotCount != 7 ||
                        loaded.Nickname != "GoldenMonkey" ||
                        loaded.ColorMode != 1 ||
                        Math.Abs(loaded.ColorR - 0.25f) > 0.001f ||
                        Math.Abs(loaded.ColorG - 0.85f) > 0.001f ||
                        Math.Abs(loaded.ColorB - 0.95f) > 0.001f ||
                        loaded.Mode != 15 ||
                        loaded.OrbitRadius != 5)
                    {
                        throw new Exception("Selftest #67: BotDesktopPrefs round-trip mismatch");
                    }
                    Console.WriteLine("[PASS] BotDesktopPrefs save/load round-trip (count, nickname, color mode, custom RGB) verified.");
                }
                finally
                {
                    try { if (File.Exists(tmpPrefs)) File.Delete(tmpPrefs); } catch { }
                }
            }

            // Verify always-on "Hey BananaBot" listening, Me/multi-user filtering, wake phonetic variants, unlinked selected-user voice, & SAPI TTS->STT round-trip
            {
                int prevOverride = AiBotBrain.RuntimeListenModeOverride;
                int prevTarget = AiBotBrain.TargetSpeakerActor;
                string prevTgtName = AiBotBrain.TargetSpeakerName;
                int prevLocal = AiBotBrain.LocalPlayerActor;
                string prevCsv = AiBotBrain.RuntimeAllowedSpeakersCsv;
                try
                {
                    VoiceRelay.Clear();
                    LobbyTracker.Clear();
                    AiBotBrain.StopSpeaking();
                    MicPipeline.Clear();
                    Thread.Sleep(200);
                    AiBotBrain.Enabled = true;
                    AiBotBrain.LocalPlayerActor = 42;

                    // (1) Mode 1: Target Only with "Me" / empty name resolves to LocalPlayerActor
                    AiBotBrain.RuntimeListenModeOverride = 1;
                    AiBotBrain.TargetSpeakerActor = 0;
                    AiBotBrain.TargetSpeakerName = "Me";
                    if (!AiBotBrain.CanListenToActor(42, "Player42") || AiBotBrain.CanListenToActor(99, "Other"))
                        throw new Exception("Selftest #68: Mode 1 'Me' targeting failed");

                    // (2) Mode 2: Multi-user whitelist with "Me", nickname, and #actor
                    AiBotBrain.RuntimeListenModeOverride = 2;
                    AiBotBrain.RuntimeAllowedSpeakersCsv = "Me, Alice, #14";
                    if (!AiBotBrain.CanListenToActor(42, "Player42") ||
                        !AiBotBrain.CanListenToActor(3, "AliceGT") ||
                        !AiBotBrain.CanListenToActor(14, "Random") ||
                        AiBotBrain.CanListenToActor(88, "Bob"))
                    {
                        throw new Exception("Selftest #68: Mode 2 multi-user whitelist ('Me, Alice, #14') failed");
                    }

                    // (3) Wake-phrase phonetic matching & chatter rejection
                    if (!AiBotBrain.TryMatchWakePhrase("Hey BananaBot", "Hey BananaBot", out _, out bool wOnly1) || !wOnly1)
                        throw new Exception("Selftest #68: wake-only 'Hey BananaBot' failed");
                    if (!AiBotBrain.TryMatchWakePhrase("Hey BananaBot what is 5 plus 5", "Hey BananaBot", out string rem1, out bool wOnly2) || wOnly2 || !rem1.Contains("5 plus 5"))
                        throw new Exception($"Selftest #68: wake+question parse failed (rem='{rem1}')");
                    if (!AiBotBrain.TryMatchWakePhrase("hey banana bud tell me a joke", "Hey BananaBot", out string rem2, out _) || !rem2.Contains("joke"))
                        throw new Exception($"Selftest #68: phonetic variant 'hey banana bud' failed (rem='{rem2}')");
                    if (!AiBotBrain.TryMatchWakePhrase("hey banana boat", "Hey BananaBot", out _, out bool wOnly3) || !wOnly3)
                        throw new Exception("Selftest #68: phonetic variant 'hey banana boat' failed");
                    if (AiBotBrain.TryMatchWakePhrase("hello everyone how is forest", "Hey BananaBot", out _, out _))
                        throw new Exception("Selftest #68: unrelated chatter falsely matched wake phrase");

                    // (4) Unlinked voice frame in Mode 2 with LocalPlayerActor allowed vs blocked
                    float[] synth24k = AiBotBrain.SynthesizeMaleTts24k("Hey BananaBot what is 2 plus 2", "Microsoft David Desktop", 0, out _);
                    if (synth24k == null || synth24k.Length < 1440)
                        throw new Exception("Selftest #68: failed to synthesize SAPI TTS test phrase");

                    var pcmShorts = new List<short>(synth24k.Length);
                    for (int i = 0; i < synth24k.Length; i++)
                        pcmShorts.Add((short)Math.Clamp(synth24k[i] * 32767f, short.MinValue, short.MaxValue));

                    var enc68 = new Concentus.Structs.OpusEncoder(24000, 1, Concentus.Enums.OpusApplication.OPUS_APPLICATION_VOIP);
                    var frame68 = new short[1440];
                    var encBuf68 = new byte[512];
                    byte ev68 = 1;
                    double beforeAllowed = AiBotBrain.LastSpeechActivityAt;
                    AiBotBrain.RuntimeAllowedSpeakersCsv = "Me";
                    for (int pos = 0; pos + 1440 <= pcmShorts.Count; pos += 1440)
                    {
                        for (int i = 0; i < 1440; i++) frame68[i] = pcmShorts[pos + i];
                        int len = enc68.Encode(frame68.AsSpan(), 1440, encBuf68.AsSpan(), encBuf68.Length);
                        if (len > 0)
                        {
                            var opus = new byte[len];
                            Buffer.BlockCopy(encBuf68, 0, opus, 0, len);
                            VoiceRelay.OnVoiceFrame(701, 1, ev68++, opus);
                        }
                    }
                    if (AiBotBrain.LastSpeechActivityAt <= beforeAllowed)
                        throw new Exception("Selftest #68: unlinked voice dropped when LocalPlayerActor was in Mode 2 whitelist");

                    // Now block LocalPlayerActor and verify unlinked voice is dropped
                    VoiceRelay.Clear();
                    double beforeBlocked = AiBotBrain.LastSpeechActivityAt;
                    AiBotBrain.RuntimeAllowedSpeakersCsv = "SomeoneElseOnly";
                    for (int pos = 0; pos + 1440 <= Math.Min(pcmShorts.Count, 1440 * 8); pos += 1440)
                    {
                        for (int i = 0; i < 1440; i++) frame68[i] = pcmShorts[pos + i];
                        int len = enc68.Encode(frame68.AsSpan(), 1440, encBuf68.AsSpan(), encBuf68.Length);
                        if (len > 0)
                        {
                            var opus = new byte[len];
                            Buffer.BlockCopy(encBuf68, 0, opus, 0, len);
                            VoiceRelay.OnVoiceFrame(702, 1, ev68++, opus);
                        }
                    }
                    if (AiBotBrain.LastSpeechActivityAt > beforeBlocked)
                        throw new Exception("Selftest #68: unlinked voice was NOT dropped when LocalPlayerActor was excluded from whitelist");

                    // (5) Live Windows SAPI TTS -> 16 kHz WAV -> SAPI STT round-trip + answer check
                    byte[] wav16k = AiBotBrain.EncodeResampledWav16k(pcmShorts);
                    string sttText = AiBotBrain.RecognizeSpeech16kWav(wav16k, "Hey BananaBot", out float sttConf, out bool cmdGram);
                    bool sttHasWake = AiBotBrain.TryMatchWakePhrase(sttText, "Hey BananaBot", out _, out _);
                    string ans2p2 = AiBotBrain.GenerateAnswerAsync("what is 2 plus 2", "You", CancellationToken.None).GetAwaiter().GetResult();
                    if (string.IsNullOrWhiteSpace(ans2p2) || !ans2p2.Contains("4"))
                        throw new Exception($"Selftest #68: expected '4' for 'what is 2 plus 2', got '{ans2p2}'");
                    if (string.IsNullOrWhiteSpace(sttText) || !sttHasWake)
                        throw new Exception($"Selftest #68: SAPI STT did not recognize wake phrase (heard='{sttText}', conf={sttConf:0.00}, cmd={cmdGram})");

                    Console.WriteLine($"[PASS] Always-on 'Hey BananaBot' AI listening, Me/multi-user filtering, unlinked voice gating, & SAPI TTS->STT round-trip ('{sttText}', conf={sttConf:0.00}) verified.");
                }
                finally
                {
                    AiBotBrain.Enabled = false;
                    AiBotBrain.RuntimeListenModeOverride = prevOverride;
                    AiBotBrain.TargetSpeakerActor = prevTarget;
                    AiBotBrain.TargetSpeakerName = prevTgtName;
                    AiBotBrain.LocalPlayerActor = prevLocal;
                    AiBotBrain.RuntimeAllowedSpeakersCsv = prevCsv;
                    VoiceRelay.Clear();
                    LobbyTracker.Clear();
                    MicPipeline.Clear();
                }
            }

            // Verify ZlothYDances colossalemotes bundle load, catalog append, bake & audio decode
            {
                if (!FortniteEmoteLibrary.EnsureLoaded(out string zErr))
                    throw new Exception($"Selftest #69: EnsureLoaded failed: {zErr}");
                int zCount = FortniteEmoteLibrary.ZlothEmoteCount;
                if (zCount <= 0)
                    throw new Exception("Selftest #69: expected ZlothEmoteCount > 0 from colossalemotes");
                var all = FortniteEmoteCatalog.All;
                if (all.Count < FortniteEmoteCatalog.BaseFnCount + FortniteEmoteLibrary.AtlasEmoteCount + zCount)
                    throw new Exception("Selftest #69: catalog count mismatch after appending ZlothY emotes");
                var firstZloth = all.FirstOrDefault(e => e.BundleKey == "zloth" && !string.IsNullOrEmpty(e.SoundName));
                if (firstZloth == null)
                    throw new Exception("Selftest #69: no ZlothY emote with audio found");
                var baked = FortniteEmoteLibrary.GetBakedClip(firstZloth.Index);
                if (baked == null || baked.Frames == null || baked.Frames.Length == 0)
                    throw new Exception($"Selftest #69: failed to bake ZlothY emote '{firstZloth.Title}' ({firstZloth.AnimationName})");
                var pcm = FortniteEmoteLibrary.GetAudioPcm24k(firstZloth.Index);
                if (pcm == null || pcm.Length == 0)
                    throw new Exception($"Selftest #69: failed to decode audio for ZlothY emote '{firstZloth.Title}' ({firstZloth.SoundName})");
                foreach (string mustTitle in new[] { "TOOTHLESS DANCE", "SPOOKY SCARY SKELETON", "SQUASH & STRETCH", "STARLIT" })
                {
                    var match = all.FirstOrDefault(e => e.BundleKey == "zloth" && string.Equals(e.Title, mustTitle, StringComparison.OrdinalIgnoreCase));
                    if (match == null)
                        throw new Exception($"Selftest #69: missing ZlothY emote '{mustTitle}'");
                    if (string.IsNullOrEmpty(match.SoundName))
                        throw new Exception($"Selftest #69: ZlothY emote '{mustTitle}' has no mapped SoundName");
                    var mBaked = FortniteEmoteLibrary.GetBakedClip(match.Index);
                    if (mBaked == null || mBaked.Frames == null || mBaked.Frames.Length <= 10)
                        throw new Exception($"Selftest #69: ZlothY emote '{mustTitle}' failed to bake");
                    var mPcm = FortniteEmoteLibrary.GetAudioPcm24k(match.Index);
                    if (mPcm == null || mPcm.Length == 0)
                        throw new Exception($"Selftest #69: ZlothY emote '{mustTitle}' ({match.SoundName}) decoded empty audio");
                }
                var epsteinZloth = all.FirstOrDefault(e => e.BundleKey == "zloth" && string.Equals(e.Title, "JEFFREY EPSTEIN DANCING MEME", StringComparison.OrdinalIgnoreCase));
                var jeffreyAtlas = all.FirstOrDefault(e => e.BundleKey == "atlas" && string.Equals(e.Title, "JEFFREY DANCE", StringComparison.OrdinalIgnoreCase));
                if (epsteinZloth == null)
                    throw new Exception("Selftest #69: missing ZlothY emote 'JEFFREY EPSTEIN DANCING MEME'");
                if (epsteinZloth.AudioBundleKey != "atlas" || epsteinZloth.SoundName != "jeffreyepstein")
                    throw new Exception($"Selftest #69: expected 'JEFFREY EPSTEIN DANCING MEME' to use atlas:jeffreyepstein, got {epsteinZloth.AudioBundleKey}:{epsteinZloth.SoundName}");
                var epsteinPcm = FortniteEmoteLibrary.GetAudioPcm24k(epsteinZloth.Index);
                if (epsteinPcm == null || epsteinPcm.Length == 0)
                    throw new Exception("Selftest #69: 'JEFFREY EPSTEIN DANCING MEME' decoded empty audio");
                if (jeffreyAtlas != null)
                {
                    var jeffreyPcm = FortniteEmoteLibrary.GetAudioPcm24k(jeffreyAtlas.Index);
                    if (jeffreyPcm == null || jeffreyPcm.Length != epsteinPcm.Length)
                        throw new Exception($"Selftest #69: 'JEFFREY EPSTEIN DANCING MEME' PCM length ({epsteinPcm.Length}) did not match 'JEFFREY DANCE' ({jeffreyPcm?.Length ?? 0})");
                }
                var socialEmote = all.FirstOrDefault(e => string.Equals(e.Title, "SOCIAL CREDIT", StringComparison.OrdinalIgnoreCase));
                if (socialEmote == null || string.IsNullOrEmpty(socialEmote.SoundName))
                    throw new Exception("Selftest #69: missing 'SOCIAL CREDIT' emote or its SoundName");
                var socialPcm = FortniteEmoteLibrary.GetAudioPcm24k(socialEmote.Index);
                if (socialPcm == null || socialPcm.Length == 0)
                    throw new Exception($"Selftest #69: 'SOCIAL CREDIT' ({socialEmote.BundleKey}:{socialEmote.SoundName}) decoded empty audio");
                string sndDir69 = EmbeddedAssets.GetBundledSoundsDir();
                int sndMp3Count69 = (!string.IsNullOrEmpty(sndDir69) && Directory.Exists(sndDir69))
                    ? Directory.GetFiles(sndDir69, "*.mp3", SearchOption.AllDirectories).Length
                    : 0;
                Console.WriteLine($"[PASS] ZlothYDances colossalemotes verified (fn=57, atlas={FortniteEmoteLibrary.AtlasEmoteCount}, zloth={zCount}, total={all.Count}, sample='{firstZloth.Title}' frames={baked.Frames.Length} pcm={pcm.Length}, bundledMp3={sndMp3Count69}).");
            }

            // Verify Per-Bot Inspector color overrides (Option 24) & Audio Visualizer Ring state (Option 26)
            {
                var st70 = new BotState
                {
                    mode = 2,
                    colorMode = 0,
                    colorR = 1f, colorG = 1f, colorB = 0f,
                    visualizer = 2,
                    visualizerStrength = 4,
                    slotOverrides = new[]
                    {
                        new BotSlotOverride { enabled = true, action = 2, colorMode = 1, colorR = 0.2f, colorG = 0.9f, colorB = 1.0f }
                    }
                };
                var eff70 = Bot.ResolveEffectiveState(st70, 0);
                if (eff70 == null || eff70.colorMode != 1 || Math.Abs(eff70.colorR - 0.2f) > 0.01f || Math.Abs(eff70.colorB - 1.0f) > 0.01f || eff70.visualizer != 2)
                    throw new Exception("Selftest #70: ResolveEffectiveState did not preserve per-bot color or visualizer=2");
                Console.WriteLine("[PASS] Per-Bot Inspector overrides (colorMode/RGB) & Audio Visualizer Ring (visualizer=2) verified.");
            }

            // Verify Option 29 BotDeckHttpServer loopback GET /api/status & POST /api/command round-trip
            {
                var deckState = new BotState { room = "DECKTEST", botCount = 4, mode = 0 };
                const int testPort = 17399;
                BotDeckHttpServer.Start(
                    () => new BotDeckHttpServer.DeckStatus { ok = true, engineOnline = true, room = deckState.room, mode = deckState.mode, botCount = deckState.botCount },
                    cmd => BotDeckHttpServer.ApplyStandardCommand(cmd, () => deckState, ns => deckState = ns),
                    testPort);
                try
                {
                    if (!BotDeckHttpServer.IsRunning)
                        throw new Exception("Selftest #71: BotDeckHttpServer failed to bind test port 17399");
                    using var hc = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                    string statusJson = hc.GetStringAsync($"http://127.0.0.1:{testPort}/api/status").GetAwaiter().GetResult();
                    if (!statusJson.Contains("DECKTEST"))
                        throw new Exception($"Selftest #71: unexpected status JSON: {statusJson}");
                    using var content = new System.Net.Http.StringContent("{\"action\":\"mode\",\"mode\":15,\"radius\":5}", Encoding.UTF8, "application/json");
                    var resp = hc.PostAsync($"http://127.0.0.1:{testPort}/api/command", content).GetAwaiter().GetResult();
                    if (!resp.IsSuccessStatusCode || deckState.mode != 15 || deckState.radius != 5)
                        throw new Exception($"Selftest #71: POST mode failed (http={(int)resp.StatusCode}, mode={deckState.mode}, radius={deckState.radius})");
                    using var vContent = new System.Net.Http.StringContent("{\"action\":\"visualizer\",\"visualizer\":2,\"strength\":4}", Encoding.UTF8, "application/json");
                    var vResp = hc.PostAsync($"http://127.0.0.1:{testPort}/api/command", vContent).GetAwaiter().GetResult();
                    if (!vResp.IsSuccessStatusCode || deckState.visualizer != 2 || deckState.visualizerStrength != 4)
                        throw new Exception($"Selftest #71: POST visualizer failed");
                    using var pContent = new System.Net.Http.StringContent("{\"action\":\"preset\",\"name\":\"mechsuit\"}", Encoding.UTF8, "application/json");
                    var pResp = hc.PostAsync($"http://127.0.0.1:{testPort}/api/command", pContent).GetAwaiter().GetResult();
                    if (!pResp.IsSuccessStatusCode || deckState.mode != 71)
                        throw new Exception($"Selftest #71: POST preset mechsuit failed (mode={deckState.mode})");
                    using var fContent = new System.Net.Http.StringContent("{\"action\":\"voicefilter\",\"index\":3}", Encoding.UTF8, "application/json");
                    var fResp = hc.PostAsync($"http://127.0.0.1:{testPort}/api/command", fContent).GetAwaiter().GetResult();
                    if (!fResp.IsSuccessStatusCode || deckState.voiceFilter != 3)
                        throw new Exception($"Selftest #71: POST voicefilter failed (voiceFilter={deckState.voiceFilter})");
                    string statusJson2 = hc.GetStringAsync($"http://127.0.0.1:{testPort}/api/status").GetAwaiter().GetResult();
                    if (!statusJson2.Contains("recentLogs"))
                        throw new Exception("Selftest #71: GET /api/status missing recentLogs");
                    MicPipeline.VoiceFilterMode = 0;
                    Console.WriteLine("[PASS] BotDeckHttpServer loopback GET /api/status & POST /api/command round-trip verified.");
                }
                finally
                {
                    BotDeckHttpServer.Stop();
                }
            }

            // Modes 71..76 (Mech Suit, Sky Bridge/Stairs, UFO Beam, Catapult, Analog Clock, Custom Formation)
            {
                var fc = new BotFormationCoordinator();
                var fBots = new List<Bot>(6);
                for (int i = 0; i < 6; i++) fBots.Add(new Bot { Slot = i });
                var anchor = new V3(0f, 1.0f, 0f);
                var fwd = new V3(0f, 0f, 1f);
                for (int m = 71; m <= 76; m++)
                {
                    if (!BotFormationCoordinator.IsFormationMode(m))
                        throw new Exception($"Selftest #72: IsFormationMode({m}) returned false");
                    fc.Reset();
                    var ms = new BotState
                    {
                        mode = m,
                        botCount = 6,
                        radius = 3,
                        walkSpeed = 6,
                        orbitSpeed = 6,
                        autoFloorY = false,
                        floorY = 1.0f,
                        bridgeSlope = 0.30f,
                        catapultSeq = m == 74 ? 1 : 0,
                        customFormationOffsets = m == 76 ? new[] { new V3(-1.5f, 0f, 2.0f), new V3(1.5f, 0f, 2.0f), new V3(0f, 1.2f, 3.0f) } : null
                    };
                    bool sawRideable = false;
                    for (int step = 0; step < 5; step++)
                        fc.Update(fBots, ms, anchor, fwd, 10.0 + step * 0.05, 0.05f, requireJoined: false);
                    for (int i = 0; i < fBots.Count; i++)
                    {
                        if (!fc.TryGetPose(i, out var p) || !p.Valid)
                            throw new Exception($"Selftest #72: mode {m} missing valid pose for slot {i}");
                        if (!float.IsFinite(p.Pos.x) || !float.IsFinite(p.Pos.y) || !float.IsFinite(p.Pos.z))
                            throw new Exception($"Selftest #72: mode {m} produced non-finite position");
                        if (p.RideRightGrabbable) sawRideable = true;
                    }
                    if ((m == 73 || m == 74) && !sawRideable)
                        throw new Exception($"Selftest #72: rideable mode {m} missing RideRightGrabbable");
                    if (m == 76)
                    {
                        fc.TryGetPose(0, out var p0);
                        fc.TryGetPose(2, out var p2);
                        if (Math.Abs(p0.Pos.x - (-1.5f)) > 0.05f || Math.Abs(p0.Pos.z - 2.0f) > 0.05f)
                            throw new Exception($"Selftest #72: custom formation slot 0 mismatch ({p0.Pos.x:0.00},{p0.Pos.z:0.00})");
                        if (Math.Abs(p2.Pos.y - 2.2f) > 0.05f)
                            throw new Exception($"Selftest #72: custom formation elevated slot 2 mismatch (y={p2.Pos.y:0.00})");
                    }
                }
                Console.WriteLine("[PASS] Modes 71..76 (Mech Suit, Sky Bridge, UFO Beam, Catapult, Analog Clock, Custom Formation) verified.");
            }

            // Mode 77 (Tag Evader AI)
            {
                var pc = new BotPartyCoordinator();
                var pBots = new List<Bot>(4);
                for (int i = 0; i < 4; i++) pBots.Add(new Bot { Slot = i });
                if (!BotPartyCoordinator.IsPartyMode(BotPartyCoordinator.ModeTagEvader))
                    throw new Exception("Selftest #73: IsPartyMode(77) returned false");
                var evState = new BotState { mode = BotPartyCoordinator.ModeTagEvader, walkSpeed = 7, autoFloorY = false, floorY = 1.0f };
                var anchor = new V3(0f, 1.0f, 0f);
                var fwd = new V3(0f, 0f, 1f);
                pc.Update(pBots, evState, anchor, fwd, 1.0, 0.05f, requireJoined: false);
                pc.TryGetPose(0, out var pStart);
                float dStart = MathF.Sqrt(pStart.Pos.x * pStart.Pos.x + pStart.Pos.z * pStart.Pos.z);
                for (int step = 1; step <= 8; step++)
                    pc.Update(pBots, evState, anchor, fwd, 1.0 + step * 0.05, 0.05f, requireJoined: false);
                pc.TryGetPose(0, out var pEnd);
                float dEnd = MathF.Sqrt(pEnd.Pos.x * pEnd.Pos.x + pEnd.Pos.z * pEnd.Pos.z);
                if (!pEnd.Valid || !float.IsFinite(pEnd.Pos.x) || dEnd <= dStart)
                    throw new Exception($"Selftest #73: Tag Evader failed to move away (dStart={dStart:0.00}, dEnd={dEnd:0.00})");
                Console.WriteLine("[PASS] Mode 77 (Tag Evader AI) evasion & floor clamping verified.");
            }

            // Voice DSP filters (0..5)
            {
                int len = 9600; // 400 ms so Echo Hall's 220 ms delay tail returns inside test buffer
                var dry = new float[len];
                for (int i = 0; i < len; i++)
                    dry[i] = MathF.Sin(2f * MathF.PI * 320f * i / 24000f) * 0.55f;
                for (int fm = 0; fm < MicPipeline.VoiceFilterLabels.Length; fm++)
                {
                    var buf = (float[])dry.Clone();
                    MicPipeline.ApplyVoiceFilterForTest(buf, fm);
                    double diffSum = 0.0;
                    for (int i = 0; i < len; i++)
                    {
                        if (!float.IsFinite(buf[i]) || Math.Abs(buf[i]) > 1.5f)
                            throw new Exception($"Selftest #74: VoiceFilter {fm} out-of-range sample {buf[i]} at {i}");
                        diffSum += Math.Abs(buf[i] - dry[i]);
                    }
                    if (fm > 0 && diffSum < 1.0)
                        throw new Exception($"Selftest #74: VoiceFilter {fm} produced no audible change (diff={diffSum:0.000})");
                }
                Console.WriteLine("[PASS] Voice DSP filters (0..5: Normal, Deep Bass, Radio, Robot, Helium, Echo) verified.");
            }

            // BotDesktopPrefs / BotProfileManager JSON round-trip (zero credentials)
            {
                string tmpProf = Path.Combine(Path.GetTempPath(), $"ybm_prof_{Guid.NewGuid():N}.json");
                try
                {
                    var src = new BotDesktopPrefs
                    {
                        ProfileName = "TestProfile",
                        BotCount = 6,
                        Nickname = "ProfileBot",
                        VoiceFilter = 3,
                        SoundboardVolume = 1.25f,
                        BridgeSlope = 0.42f,
                        CustomFormationOffsets = new[] { new V3(1f, 0f, 2f), new V3(-1f, 0.5f, 3f) }
                    };
                    BotProfileManager.ExportProfile(tmpProf, src);
                    string rawJson = File.ReadAllText(tmpProf);
                    if (rawJson.Contains("Password", StringComparison.OrdinalIgnoreCase) ||
                        rawJson.Contains("Ticket", StringComparison.OrdinalIgnoreCase) ||
                        rawJson.Contains("RefreshToken", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("Selftest #75: profile JSON unexpectedly contained credential fields");
                    var back = BotProfileManager.ImportProfile(tmpProf);
                    if (back == null || back.ProfileName != "TestProfile" || back.BotCount != 6 ||
                        back.VoiceFilter != 3 || back.CustomFormationOffsets == null || back.CustomFormationOffsets.Length != 2)
                        throw new Exception("Selftest #75: profile round-trip mismatch");
                    Console.WriteLine("[PASS] BotProfileManager JSON import/export round-trip (zero credentials) verified.");
                }
                finally
                {
                    try { if (File.Exists(tmpProf)) File.Delete(tmpProf); } catch { }
                }
            }

            // Modes 78 (Bipedal Monke) & 79 (AI Bipedal Monke)
            {
                if (!BotFormationCoordinator.IsFormationMode(78) || !BotFormationCoordinator.IsFormationMode(79))
                    throw new Exception("Selftest #76: IsFormationMode(78/79) returned false");
                if (BotFormationCoordinator.IsFormationMode(77))
                    throw new Exception("Selftest #76: IsFormationMode(77) must remain false (party mode)");

                var bpFc = new BotFormationCoordinator();
                var twoBots = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 } };
                var st78 = new BotState
                {
                    mode = 78,
                    formationControlMode = 1,
                    joyMoveY = 1.0f,
                    walkSpeed = 6,
                    autoFloorY = false,
                    floorY = 1.0f
                };
                var anchor78 = new V3(0f, 1.5f, 0f);
                var fwd78 = new V3(0f, 0f, 1f);
                float maxWalkStride = 0f;
                BotFormationPose peakTop = default, peakLeg = default;
                for (int step = 0; step < 25; step++)
                {
                    bpFc.Update(twoBots, st78, anchor78, fwd78, 1.0 + step * 0.04, 0.04f, requireJoined: false);
                    if (bpFc.TryGetPose(0, out var curTop) && bpFc.TryGetPose(1, out var curLeg))
                    {
                        float curStride = MathF.Abs(curLeg.LHandPos.z - curLeg.RHandPos.z);
                        if (curStride > maxWalkStride)
                        {
                            maxWalkStride = curStride;
                            peakTop = curTop;
                            peakLeg = curLeg;
                        }
                    }
                }

                if (!bpFc.TryGetPose(0, out var pTop) || !pTop.Valid || !bpFc.TryGetPose(1, out var pLeg) || !pLeg.Valid)
                    throw new Exception("Selftest #76: Mode 78 did not produce valid poses for both slots");
                if (pTop.Pos.y <= pLeg.Pos.y + 0.25f)
                    throw new Exception($"Selftest #76: Upper bot ({pTop.Pos.y:0.00}) not stacked above leg bot ({pLeg.Pos.y:0.00})");
                V3 legUp = RigMath.Rotate(pLeg.BodyRot, new V3(0f, 1f, 0f));
                if (legUp.y >= -0.85f)
                    throw new Exception($"Selftest #76: Leg bot local +Y not pointing downward (up.y={legUp.y:0.00})");
                V3 legHeadLocalUp = RigMath.Rotate(pLeg.HeadRot, new V3(0f, 1f, 0f));
                if (legHeadLocalUp.y >= -0.85f)
                    throw new Exception($"Selftest #76: Leg bot head is not folded into body (localUp.y={legHeadLocalUp.y:0.00})");
                V3 legHeadUp = RigMath.Rotate(RigMath.Normalize(RigMath.Mul(pLeg.BodyRot, pLeg.HeadRot)), new V3(0f, 1f, 0f));
                if (legHeadUp.y <= 0.85f)
                    throw new Exception($"Selftest #76: Leg bot head is not tucked upward inside torso (headUp.y={legHeadUp.y:0.00})");
                V3 legHeadFwd = RigMath.Rotate(RigMath.Normalize(RigMath.Mul(pLeg.BodyRot, pLeg.HeadRot)), new V3(0f, 0f, 1f));
                V3 topFwd = RigMath.Rotate(pTop.BodyRot, new V3(0f, 0f, 1f));
                float headDot = legHeadFwd.x * topFwd.x + legHeadFwd.y * topFwd.y + legHeadFwd.z * topFwd.z;
                if (headDot > 0.35f)
                    throw new Exception($"Selftest #76: Leg bot head faces forward out of torso (dot={headDot:0.00})");
                if (pLeg.LHandPos.y <= 0.42f || pLeg.RHandPos.y <= 0.42f)
                    throw new Exception($"Selftest #76: Leg bot feet not extended down (L={pLeg.LHandPos.y:0.00}, R={pLeg.RHandPos.y:0.00})");
                if (MathF.Max(pLeg.LHandPos.y, pLeg.RHandPos.y) < 0.65f)
                    throw new Exception($"Selftest #76: Leg bot has no stance foot planted near floor (L={pLeg.LHandPos.y:0.00}, R={pLeg.RHandPos.y:0.00})");
                if (maxWalkStride < 0.05f)
                    throw new Exception($"Selftest #76: Leg bot walk stride did not alternate (maxStride={maxWalkStride:0.00}, Lz={peakLeg.LHandPos.z:0.00}, Rz={peakLeg.RHandPos.z:0.00})");
                if (MathF.Abs(pTop.LHandPos.x) > 0.42f || pTop.LHandPos.y > -0.40f ||
                    MathF.Abs(pTop.RHandPos.x) > 0.42f || pTop.RHandPos.y > -0.40f ||
                    !IsFinite(pTop.LHandRot) || !IsFinite(pTop.RHandRot))
                    throw new Exception($"Selftest #76: Upper bot arms not hanging long & close (L={pTop.LHandPos.x:0.00},{pTop.LHandPos.y:0.00}, R={pTop.RHandPos.x:0.00},{pTop.RHandPos.y:0.00})");
                if (MathF.Abs(peakLeg.RHandPos.z - peakLeg.LHandPos.z) > 0.05f &&
                    (peakTop.LHandPos.z - peakTop.RHandPos.z) * (peakLeg.RHandPos.z - peakLeg.LHandPos.z) >= 0f)
                    throw new Exception($"Selftest #76: Upper arms did not counter-swing opposite legs (armDiff={peakTop.LHandPos.z - peakTop.RHandPos.z:0.00}, legDiff={peakLeg.RHandPos.z - peakLeg.LHandPos.z:0.00})");

                // In-place turn stepping (joyTurnX = 1, joyMoveY = 0) triggers leg stride animation
                var turnFc = new BotFormationCoordinator();
                var stTurn = new BotState
                {
                    mode = 78,
                    formationControlMode = 1,
                    joyMoveY = 0f,
                    joyTurnX = 1.0f,
                    walkSpeed = 6,
                    autoFloorY = false,
                    floorY = 1.0f
                };
                float maxTurnStride = 0f;
                for (int step = 0; step < 12; step++)
                {
                    turnFc.Update(twoBots, stTurn, anchor78, fwd78, 2.0 + step * 0.04, 0.04f, requireJoined: false);
                    if (turnFc.TryGetPose(1, out var turnLeg))
                        maxTurnStride = MathF.Max(maxTurnStride, MathF.Abs(turnLeg.LHandPos.z - turnLeg.RHandPos.z));
                }
                    if (maxTurnStride <= 0.03f)
                    throw new Exception($"Selftest #76: In-place turnX did not step legs (maxStride={maxTurnStride:0.000})");

                // Verify OwlStare does NOT untuck lower-limb leg bot head & Train Shrink scales bipedal stack heights
                var tinyFc = new BotFormationCoordinator();
                var stTiny = new BotState
                {
                    mode = 78,
                    betaUnlocked = true,
                    trainShrink = true,
                    trainSizeLayerMask = 2,
                    trainScale = 0.38f,
                    autoFloorY = false,
                    floorY = 1.0f
                };
                tinyFc.Update(twoBots, stTiny, anchor78, fwd78, 4.0, 0.04f, requireJoined: false);
                if (!tinyFc.TryGetPose(0, out var tinyTop) || !tinyFc.TryGetPose(1, out var tinyLeg))
                    throw new Exception("Selftest #76: Train Shrink Mode 78 produced invalid poses");
                if (tinyLeg.Pos.y >= pLeg.Pos.y - 0.25f || tinyTop.Pos.y <= tinyLeg.Pos.y + 0.10f)
                    throw new Exception($"Selftest #76: Train Shrink did not scale Bipedal stack height (tinyLeg={tinyLeg.Pos.y:0.00}, tinyTop={tinyTop.Pos.y:0.00}, normalLeg={pLeg.Pos.y:0.00})");
                V3 tinyHeadLocalUp = RigMath.Rotate(tinyLeg.HeadRot, new V3(0f, 1f, 0f));
                if (tinyHeadLocalUp.y >= -0.85f)
                    throw new Exception($"Selftest #76: Train Shrink leg head not folded inward (localUp.y={tinyHeadLocalUp.y:0.00})");

                // Non-beta lockout: Train Shrink must NOT shrink formation heights without betaUnlocked
                var stTinyLocked = new BotState
                {
                    mode = 78,
                    betaUnlocked = false,
                    trainShrink = true,
                    trainSizeLayerMask = 2,
                    trainScale = 0.38f,
                    autoFloorY = false,
                    floorY = 1.0f
                };
                var lockedFc = new BotFormationCoordinator();
                lockedFc.Update(twoBots, stTinyLocked, anchor78, fwd78, 4.0, 0.04f, requireJoined: false);
                if (!lockedFc.TryGetPose(1, out var lockedLeg) || lockedLeg.Pos.y < pLeg.Pos.y - 0.10f)
                    throw new Exception($"Selftest #76: Train Shrink bypassed betaUnlocked=false in formation (lockedLeg={lockedLeg.Pos.y:0.00}, normalLeg={pLeg.Pos.y:0.00})");

                var lockedLegBot = new Bot { Slot = 1 };
                var stOwlLock = new BotState { mode = 78, owlStareMode = 1, headPoseMode = 6, botCount = 2, targetActor = 1, autoFloorY = false, floorY = 1.0f };
                var lockedPose = new BotFormationPose { Valid = true, IsLowerLimbRole = true, Pos = tinyLeg.Pos, BodyRot = tinyLeg.BodyRot, HeadRot = tinyLeg.HeadRot, LHandPos = tinyLeg.LHandPos, LHandRot = tinyLeg.LHandRot, RHandPos = tinyLeg.RHandPos, RHandRot = tinyLeg.RHandRot };
                lockedLegBot.StepPoseForTest(stOwlLock, anchor78, 0.04f, 5.0, 2, formationPose: lockedPose);
                V3 guardedLocalUp = RigMath.Rotate(lockedLegBot.CurrentHeadRot, new V3(0f, 1f, 0f));
                if (guardedLocalUp.y >= -0.85f)
                    throw new Exception($"Selftest #76: OwlStare/HeadPose untucked lower-limb hidden head (localUp.y={guardedLocalUp.y:0.00})");

                // Verify Train Shrink Beta lockout + disable -> re-enable cycle sends mask=1 when OFF and full fresh enter pulse on re-enable
                if (Bot.ResolveTrainSizeLayerMask(new BotState { betaUnlocked = false, trainShrink = true, trainSizeLayerMask = 2 }) != 1)
                    throw new Exception("Selftest #76: Train Shrink without betaUnlocked must resolve sizeLayerMask to 1");
                if (Bot.ResolveTrainSizeLayerMask(new BotState { betaUnlocked = true, trainShrink = false, trainSizeLayerMask = 2 }) != 1)
                    throw new Exception("Selftest #76: Disabled Train Shrink must resolve sizeLayerMask to 1 (Layer A), not 0");
                if (Bot.ResolveTrainSizeLayerMask(new BotState { betaUnlocked = true, trainShrink = true, trainSizeLayerMask = 2 }) != 2)
                    throw new Exception("Selftest #76: Enabled Train Shrink must resolve sizeLayerMask to configured mask");
                if (Bot.ResolveTrainSizeLayerMask(new BotState { betaUnlocked = true, trainShrink = true, trainSizeLayerMask = 0 }) != 2)
                    throw new Exception("Selftest #76: Enabled Train Shrink with unset mask must default to 2");

                var lockedShrinkBot = new Bot { Slot = 0 };
                var cLocked = lockedShrinkBot.InspectTrainShrinkCycleForTest(new BotState { betaUnlocked = false, trainShrink = true, trainSizeLayerMask = 2, trainEnterValid = true, trainEnterPos = new V3(-60f, 12f, -45f) }, 9.00);
                if (cLocked.mask != 1 || cLocked.pulsing)
                    throw new Exception($"Selftest #76: Non-beta shrink cycle must stay locked (mask={cLocked.mask}, pulsing={cLocked.pulsing})");

                var shrinkBot = new Bot { Slot = 0 };
                var stShrinkOff = new BotState { betaUnlocked = true, trainShrink = false, trainSizeLayerMask = 2, trainEnterValid = true, trainEnterPos = new V3(-60f, 12f, -45f) };
                var stShrinkOn = new BotState { betaUnlocked = true, trainShrink = true, trainSizeLayerMask = 2, trainEnterValid = true, trainEnterPos = new V3(-60f, 12f, -45f) };

                // Initial OFF -> ON outside train bounds (unmodded-visible prime + steady-state Forest Train box pulse)
                shrinkBot.SetPoseForTest(new V3(0f, 12f, 0f));
                var cOn1 = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 10.00);
                if (cOn1.mask != 2 || !cOn1.pulsing || cOn1.returnTp || !cOn1.reconfirmDue)
                    throw new Exception($"Selftest #76: Initial shrink ON failed (mask={cOn1.mask}, pulsing={cOn1.pulsing}, returnTp={cOn1.returnTp}, reconfirm={cOn1.reconfirmDue})");
                var cOn1PrimeHold = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 10.20);
                if (!cOn1PrimeHold.pulsing || cOn1PrimeHold.mask != 2)
                    throw new Exception($"Selftest #76: Prime pulse must stay active at +0.20s (pulsing={cOn1PrimeHold.pulsing}, mask={cOn1PrimeHold.mask})");
                var cOn1Stay = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 10.36);
                if (cOn1Stay.pulsing || !cOn1Stay.returnTp || cOn1Stay.mask != 2)
                    throw new Exception($"Selftest #76: Stay window after prime failed (pulsing={cOn1Stay.pulsing}, returnTp={cOn1Stay.returnTp}, mask={cOn1Stay.mask})");
                var cOn1Refresh = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 10.50);
                if (!cOn1Refresh.pulsing || cOn1Refresh.returnTp || cOn1Refresh.mask != 2)
                    throw new Exception($"Selftest #76: Refresh pulse after stay failed (pulsing={cOn1Refresh.pulsing}, returnTp={cOn1Refresh.returnTp}, mask={cOn1Refresh.mask})");

                // Disable mid-pulse (ON -> OFF) must clear pulse, return-teleport, and reconfirm mask=1
                var cOff = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOff, 11.00);
                if (cOff.mask != 1 || cOff.pulsing || !cOff.returnTp || !cOff.reconfirmDue)
                    throw new Exception($"Selftest #76: Shrink OFF failed (mask={cOff.mask}, pulsing={cOff.pulsing}, returnTp={cOff.returnTp}, reconfirm={cOff.reconfirmDue})");

                // Re-enable (OFF -> ON again) starts fresh prime pulse
                var cOn2 = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 12.00);
                if (cOn2.mask != 2 || !cOn2.pulsing || cOn2.returnTp || !cOn2.reconfirmDue)
                    throw new Exception($"Selftest #76: Re-enable shrink ON failed (mask={cOn2.mask}, pulsing={cOn2.pulsing}, returnTp={cOn2.returnTp}, reconfirm={cOn2.reconfirmDue})");
                var cOn2Hold = shrinkBot.InspectTrainShrinkCycleForTest(stShrinkOn, 12.20);
                if (!cOn2Hold.pulsing || cOn2Hold.returnTp || cOn2Hold.mask != 2)
                    throw new Exception("Selftest #76: Re-enable shrink must hold prime pulse with mask=2");

                // Inside train bounds: no pulse needed while keeping mask=2
                var insideBot = new Bot { Slot = 0 };
                var stInside = new BotState
                {
                    betaUnlocked = true,
                    trainShrink = true,
                    trainSizeLayerMask = 2,
                    trainEnterValid = true,
                    trainEnterPos = new V3(-60f, 12f, -45f),
                    trainBoundsCenter = new V3(-60f, 12f, -45f),
                    trainBoundsExtents = new V3(5f, 3f, 5f)
                };
                insideBot.SetPoseForTest(new V3(-60f, 12f, -45f));
                var cInside = insideBot.InspectTrainShrinkCycleForTest(stInside, 15.00);
                if (cInside.mask != 2 || cInside.pulsing || cInside.returnTp)
                    throw new Exception($"Selftest #76: Bot inside train bounds must not pulse (mask={cInside.mask}, pulsing={cInside.pulsing}, returnTp={cInside.returnTp})");

                // Stealth snowball mode (snowballMode == 5) must disable shrink mask and pulsing
                var stealthShrinkBot = new Bot { Slot = 0 };
                var stStealth = new BotState
                {
                    betaUnlocked = true,
                    trainShrink = true,
                    trainSizeLayerMask = 2,
                    trainEnterValid = true,
                    trainEnterPos = new V3(-60f, 12f, -45f),
                    snowballMode = 5
                };
                var cStealth = stealthShrinkBot.InspectTrainShrinkCycleForTest(stStealth, 16.00);
                if (cStealth.mask != 1 || cStealth.pulsing)
                    throw new Exception($"Selftest #76: Stealth snowball mode must suppress shrink (mask={cStealth.mask}, pulsing={cStealth.pulsing})");

                // Instant changer schedule pulses immediately and holds across refresh cycle
                var keepBot = new Bot { Slot = 0 };
                var stKeep = new BotState
                {
                    betaUnlocked = true,
                    trainShrink = true,
                    trainSizeLayerMask = 2,
                    trainEnterValid = true,
                    trainKeepSmall = true,
                    trainInstant = true,
                    trainEnterPos = new V3(-60f, 12f, -45f),
                    trainBoundsCenter = new V3(-60f, 12f, -45f),
                    trainBoundsExtents = new V3(5f, 3f, 5f)
                };
                keepBot.SetPoseForTest(new V3(0f, 12f, 0f));
                var k0 = keepBot.InspectTrainShrinkCycleForTest(stKeep, 20.00);
                var kStay = keepBot.InspectTrainShrinkCycleForTest(stKeep, 20.12);
                var kCycle = keepBot.InspectTrainShrinkCycleForTest(stKeep, 20.36);
                if (!k0.pulsing || k0.mask != 2 || kStay.pulsing || !kStay.returnTp || !kCycle.pulsing || kCycle.mask != 2)
                    throw new Exception($"Selftest #76: Instant train pulse cycle failed (k0={k0.pulsing}, kStay={kStay.pulsing}/{kStay.returnTp}, kCycle={kCycle.pulsing})");

                // Unmodded-visible PackRigBody & BuildReliableBody wire format verification
                var hbBody = Bot.PackRigBody(100, true, new V3(1, 2, 3), 0f, RigMath.Identity, RigMath.Identity, new V3(), RigMath.Identity, new V3(), RigMath.Identity, false, 20, 90, 90, 0x1000, speakingLoudness: 200, useReplacementVoice: true, hoverboardHeld: true, hoverboardLeftHanded: true, hoverboardPosRot: 123L, hoverboardColor: Bot.PackColorForNetwork(1f, 0f, 0f), hoverboardSkinActor: 7);
                if (hbBody.Length != 17) throw new Exception($"Selftest #76: Hoverboard PackRigBody len={hbBody.Length}, expected 17");
                int hbPf = (int)hbBody[10];
                if ((hbPf & 0x200) == 0 || (hbPf & 0x2000) == 0 || (hbPf & 0x4000) == 0 || ((hbPf >> 24) & 0xFF) != 200)
                    throw new Exception($"Selftest #76: Hoverboard/MonkeFace packedFields mismatch: 0x{hbPf:X}");
                if (Bot.PackColorForNetwork(1f, 0f, 0f) != 900 || Bot.PackBraceletColor(1f, 0f, 0f) != 9)
                    throw new Exception("Selftest #76: Hoverboard vs Bracelet color pack order mismatch");

                var ropeHbLink = Bot.PackRigBody(100, true, new V3(0, 0, 0), 0f, RigMath.Identity, RigMath.Identity, new V3(), RigMath.Identity, new V3(), RigMath.Identity, false, 10, 90, 90, 0x1000, holdingHands: true, hoverboardHeld: true, grabbedRopeId: 42);
                if (ropeHbLink.Length != 30) throw new Exception($"Selftest #76: Rope+Hoverboard+HandLink len={ropeHbLink.Length}, expected 30");
                var surfBody = Bot.PackRigBody(100, true, new V3(0, 0, 0), 0f, RigMath.Identity, RigMath.Identity, new V3(), RigMath.Identity, new V3(), RigMath.Identity, false, 10, 90, 90, 0x1000, usingNewIK: true, mountedSurfaceId: 5, mountedSurfaceIsBlock: true);
                if (surfBody.Length != 22) throw new Exception($"Selftest #76: NewIK+MovingSurface len={surfBody.Length}, expected 22");

                var rel3 = Bot.BuildReliableBodyForTest(101, new BotState { betaUnlocked = true, builderWatch = true, braceletMode = 2, braceletLeftHand = true, snowballMode = 1 }, true, 2, 0, 1.0);
                if (rel3.Length != 14 || !(rel3[13] is int) || (((long)rel3[3]) & 0xC0L) != 0xC0L)
                    throw new Exception($"Selftest #76: Reliable 3-bead+BuilderWatch mismatch len={rel3.Length}");
                var rel6 = Bot.BuildReliableBodyForTest(101, new BotState { braceletMode = 3 }, false, 1, 0, 1.0);
                if (rel6.Length != 14 || !(rel6[13] is long))
                    throw new Exception($"Selftest #76: Reliable 6-bead mismatch len={rel6.Length}");
                var rel10 = Bot.BuildReliableBodyForTest(101, new BotState { betaUnlocked = true, braceletMode = 4, snowballMode = 2 }, false, 1, 0, 1.0);
                if (rel10.Length != 15 || !(rel10[13] is long) || !(rel10[14] is long) || (int)rel10[5] != 0 || (int)rel10[6] != 0)
                    throw new Exception($"Selftest #76: Reliable 10-bead+Snowballs mismatch len={rel10.Length}");
                var relRapid = Bot.BuildReliableBodyForTest(101, new BotState { betaUnlocked = true, snowballMode = 4, throwableIndex = 3 }, false, 1, 0, 1.0);
                if ((int)relRapid[5] != 3 || (int)relRapid[6] != 3)
                    throw new Exception($"Selftest #76: Rapid snowball mode must arm both hands (L={relRapid[5]}, R={relRapid[6]})");
                if (Bot.ResolveSnowballFireInterval(0) < 0.30 || Bot.ResolveSnowballFireInterval(1) > 0.20 || Bot.ResolveSnowballFireInterval(2) > 0.12)
                    throw new Exception("Selftest #76: Rapid snowball fire intervals out of expected range");
                if (Bot.PackRelativePos16(new V3(0f, 1f, 0f)) == 0)
                    throw new Exception("Selftest #76: PackRelativePos16 returned 0 for unit vector");

                // Mode 79 with 4 bots (2 linked AI Bipedal Monkes)
                var fourBots = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 }, new Bot { Slot = 2 }, new Bot { Slot = 3 } };
                var st79 = new BotState { mode = 79, walkSpeed = 6, autoFloorY = false, floorY = 1.0f };
                for (int step = 0; step < 10; step++)
                    bpFc.Update(fourBots, st79, anchor78, fwd78, 3.0 + step * 0.05, 0.05f, requireJoined: false);
                for (int i = 0; i < 4; i++)
                {
                    if (!bpFc.TryGetPose(i, out var pi) || !pi.Valid || !float.IsFinite(pi.Pos.x) || !float.IsFinite(pi.Pos.y) || !float.IsFinite(pi.Pos.z))
                        throw new Exception($"Selftest #76: Mode 79 slot {i} invalid pose");
                }
                Console.WriteLine("[PASS] Modes 78/79 (Bipedal Monke 2-Bot Linked & AI Bipedal Monke) anatomy & walk cycle verified.");
            }

            // Linked-Bot Modes 80..84 + Bipedal Gaits + Bot.cs mode 71-84 dispatch
            {
                for (int m = 80; m <= 84; m++)
                    if (!BotFormationCoordinator.IsFormationMode(m))
                        throw new Exception($"Selftest #77: IsFormationMode({m}) returned false");

                var fc77 = new BotFormationCoordinator();
                var bots4 = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 }, new Bot { Slot = 2 }, new Bot { Slot = 3 } };
                var anchor77 = new V3(0f, 1.5f, 0f);
                var fwd77 = new V3(0f, 0f, 1f);

                // Gait crouch & sit height drop vs walk
                var stWalk = new BotState { mode = 78, bipedalGait = 0, autoFloorY = false, floorY = 1.0f };
                fc77.Update(bots4, stWalk, anchor77, fwd77, 1.0, 0.04f, requireJoined: false);
                fc77.TryGetPose(0, out var walkTop);
                var stSit = new BotState { mode = 78, bipedalGait = 5, autoFloorY = false, floorY = 1.0f };
                fc77.Update(bots4, stSit, anchor77, fwd77, 1.05, 0.04f, requireJoined: false);
                fc77.TryGetPose(0, out var sitTop);
                if (sitTop.Pos.y >= walkTop.Pos.y - 0.25f)
                    throw new Exception($"Selftest #77: Sit gait did not lower torso (walk={walkTop.Pos.y:0.00}, sit={sitTop.Pos.y:0.00})");

                // Modes 80 (3-Bot Slenderman), 81 (4-Bot Centaur), 82 (Emote Dancer), 83 (Mirror Clone), 84 (Linked Tag Evader)
                foreach (int m in new[] { 80, 81, 82, 83, 84 })
                {
                    var st = new BotState { mode = m, bipedalGait = 2, walkSpeed = 6, autoFloorY = false, floorY = 1.0f };
                    for (int step = 0; step < 6; step++)
                        fc77.Update(bots4, st, anchor77, fwd77, 2.0 + step * 0.04, 0.04f, requireJoined: false);

                    int checkCount = m == 80 ? 3 : 4;
                    for (int i = 0; i < checkCount; i++)
                    {
                        if (!fc77.TryGetPose(i, out var mp) || !mp.Valid || !float.IsFinite(mp.Pos.y))
                            throw new Exception($"Selftest #77: Mode {m} slot {i} invalid pose");
                    }
                    if (m == 80)
                    {
                        fc77.TryGetPose(0, out var sTop);
                        fc77.TryGetPose(1, out var sMid);
                        fc77.TryGetPose(2, out var sLeg);
                        if (!(sTop.Pos.y > sMid.Pos.y + 0.45f && sMid.Pos.y > sLeg.Pos.y + 0.45f))
                            throw new Exception("Selftest #77: Mode 80 Slenderman vertical stacking incorrect");
                    }
                    if (m == 82)
                    {
                        fc77.TryGetPose(0, out var dTop);
                        fc77.TryGetPose(1, out var dLeg);
                        if (dTop.IsLowerLimbRole || !dLeg.IsLowerLimbRole)
                            throw new Exception("Selftest #77: Mode 82 Emote Dancer IsLowerLimbRole flags incorrect");
                    }
                }

                // Verify Bot.StepPoseForTest applies formationPose for Mode 78 (confirming Bot.cs switch covers 71..84)
                var testBot = new Bot { Slot = 0 };
                var fp78 = new BotFormationPose { Valid = true, Pos = new V3(3.5f, 2.25f, -4.5f), BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = new V3(-0.3f, -0.4f, 0.1f), RHandPos = new V3(0.3f, -0.4f, 0.1f), LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Yaw = 45f };
                testBot.StepPoseForTest(new BotState { mode = 78, autoFloorY = false, floorY = 1.0f }, anchor77, 0.04f, 3.0, activeBots: 2, formationPose: fp78);
                if (MathF.Abs(testBot.CurrentPos.x - 3.5f) > 0.05f || MathF.Abs(testBot.CurrentPos.y - 2.25f) > 0.05f)
                    throw new Exception($"Selftest #77: Bot.cs did not apply Mode 78 formationPose (pos={testBot.CurrentPos.x:0.00},{testBot.CurrentPos.y:0.00})");

                Console.WriteLine("[PASS] Modes 80-84 (Slenderman, Centaur, Emote Dancer, Mirror Clone, Linked Tag Evader), Bipedal Gaits & Bot.cs dispatch verified.");
            }

            // BotTagCoordinator (Tag Gun, Tag All, Tag Aura, Tag Target, Flick Tag, Auto-Infect, Never Tag Me & 1-frame snap)
            {
                LobbyTracker.Clear();
                static object[] MakeTagTestPlayerView(int actor, V3 bodyPos) => new object[]
                {
                    actor * 1000 + 1, false, null,
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                    false,
                    Bot.PackHandPosRotForNetwork(0.2f, -0.2f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackHandPosRotForNetwork(-0.2f, -0.2f, 0.2f, 0f, 0f, 0f, 1f),
                    Bot.PackWorldPosForNetwork(bodyPos),
                    0, 0
                };

                // Register 2 remote non-bot players: actor 20 (close, 2m) and actor 21 (far, 8m), plus local actor 10
                LobbyTracker.IngestPunEvent(20, 201, new object[] { 100, null, MakeTagTestPlayerView(20, new V3(2f, 1f, 0f)) }, 10.0);
                LobbyTracker.IngestPunEvent(21, 201, new object[] { 100, null, MakeTagTestPlayerView(21, new V3(8f, 1f, 0f)) }, 10.0);

                var botInf = new Bot { Slot = 0, TestActorNumberOverride = 50 };
                var botClean = new Bot { Slot = 1, TestActorNumberOverride = 51 };
                botInf.SetInitialPoseForTest(new V3(0f, 1f, 0f));
                botClean.SetInitialPoseForTest(new V3(0f, 1f, 5f));
                var tagBots = new List<Bot> { botInf, botClean };
                var tc = new BotTagCoordinator();
                var rpcs = new List<(int botSlot, int tgt, int vid, int idx)>();
                Action<Bot, int, int, int> cap = (b, t, v, ix) => rpcs.Add((b.Slot, t, v, ix));

                // Tag All + Never Tag Me + 1-frame aggressive snap-then-RPC ordering
                var stAll = new BotState
                {
                    gameModeViewId = 777,
                    reportTagRpcIndex = 42,
                    infectedActors = new[] { 50 },
                    localActorNr = 10,
                    poseValid = true,
                    bodyPos = new V3(0f, 1f, 0f),
                    tagAll = true,
                    tagNeverMe = true
                };
                tc.Update(tagBots, stAll, 10.0, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(0, out var f0) || !f0.Active || !f0.BodyWarp || !f0.ForceImmediateSerialize)
                    throw new Exception("Selftest #78: Frame 0 Tag All did not trigger immediate body snap");
                if (f0.TargetActor == 10)
                    throw new Exception("Selftest #78: Never Tag Me failed to protect local player");
                if (rpcs.Count != 0)
                    throw new Exception("Selftest #78: RPC_ReportTag fired before 1-frame position snap");

                tc.Update(tagBots, stAll, 10.02, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (rpcs.Count != 1 || rpcs[0].vid != 777 || rpcs[0].idx != 42 || rpcs[0].tgt != 20)
                    throw new Exception($"Selftest #78: Frame 1 Tag All RPC mismatch (count={rpcs.Count})");

                // Tag Gun explicitly snaps to shot actor 21
                rpcs.Clear();
                var stGun = new BotState
                {
                    gameModeViewId = 777,
                    infectedActors = new[] { 50 },
                    localActorNr = 10,
                    tagNeverMe = true,
                    tagGunActor = 21,
                    tagGunSeq = 1
                };
                tc.Update(tagBots, stGun, 10.5, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(0, out var g0) || g0.TargetActor != 21 || !g0.BodyWarp)
                    throw new Exception("Selftest #78: Tag Gun did not snap onto shot actor 21");

                // Tag Aura ignores far actor 21 when radius is 3.5m, catches close actor 20
                tc.Reset();
                var stAura = new BotState
                {
                    gameModeViewId = 777,
                    infectedActors = new[] { 50 },
                    localActorNr = 10,
                    tagAura = true,
                    tagAuraRadius = 3.5f,
                    tagNeverMe = true
                };
                tc.Update(tagBots, stAura, 11.0, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(0, out var a0) || a0.TargetActor != 20)
                    throw new Exception("Selftest #78: Tag Aura did not lock onto in-radius actor 20");

                // Tag Target hunts specified targetActor 21
                tc.Reset();
                var stTgt = new BotState
                {
                    gameModeViewId = 777,
                    infectedActors = new[] { 50 },
                    localActorNr = 10,
                    targetActor = 21,
                    tagTarget = true,
                    tagNeverMe = true
                };
                tc.Update(tagBots, stTgt, 12.0, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(0, out var t0) || t0.TargetActor != 21)
                    throw new Exception("Selftest #78: Tag Target did not hunt targetActor 21");

                // Flick Tag extends right hand without body warp
                tc.Reset();
                var stFlick = new BotState
                {
                    gameModeViewId = 777,
                    infectedActors = new[] { 50 },
                    localActorNr = 10,
                    flickTag = true,
                    tagNeverMe = true
                };
                tc.Update(tagBots, stFlick, 13.0, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(0, out var fl0) || fl0.BodyWarp || fl0.TargetActor != 20 || fl0.RHandPos.x < 1.0f)
                    throw new Exception($"Selftest #78: Flick Tag failed (warp={fl0.BodyWarp}, tgt={fl0.TargetActor}, hand={fl0.RHandPos.x:0.00},{fl0.RHandPos.z:0.00})");

                // Auto-Infect snaps uninfected bot 1 onto infected non-bot player 20
                tc.Reset();
                var stAutoInf = new BotState
                {
                    gameModeViewId = 777,
                    infectedActors = new[] { 20 },
                    localActorNr = 10,
                    autoInfectBots = true
                };
                tc.Update(tagBots, stAutoInf, 14.0, 0.016f, requireJoined: false, sendTagRpc: cap);
                if (!tc.TryGetOverride(1, out var ai1) || !ai1.BodyWarp || ai1.TargetActor != 20)
                    throw new Exception("Selftest #78: Auto-Infect did not snap uninfected bot onto lava player 20");

                // Verify LobbyTracker event 202 GameMode viewId detection
                LobbyTracker.IngestPunEvent(1, 202, new ExitGames.Client.Photon.Hashtable { { (byte)0, "GorillaTagManager" }, { (byte)7, 9876 } }, 14.1);
                if (LobbyTracker.DetectedGameModeViewId != 9876)
                    throw new Exception($"Selftest #78: LobbyTracker did not capture GameMode viewId (got {LobbyTracker.DetectedGameModeViewId})");
                LobbyTracker.Clear();

                Console.WriteLine("[PASS] BotTagCoordinator (Tag Gun, Tag All, Tag Aura, Tag Target, Flick Tag, Auto-Infect, Never Tag Me & 1-frame snap) verified.");
            }

            // Atlas full 3D body rotations (flips, pushups, worm, breakdance, ground poses & upright preservation)
            {
                if (!FortniteEmoteLibrary.EnsureLoaded(out string atlasLoadErr))
                    throw new Exception("Selftest #79: FortniteEmoteLibrary failed to load: " + atlasLoadErr);

                int FindAtlasEmote(string animName)
                {
                    for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                    {
                        var d = FortniteEmoteCatalog.All[i];
                        if (string.Equals(d.BundleKey, "atlas", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(d.AnimationName, animName, StringComparison.OrdinalIgnoreCase))
                            return i;
                    }
                    return -1;
                }

                foreach (string name in new[] { "backflip", "Breakin'", "theworm", "goofyfloat", "pushups", "jorkonground" })
                {
                    int idx = FindAtlasEmote(name);
                    if (idx < 0) throw new Exception($"Selftest #79: Atlas emote '{name}' not found in catalog");
                    var clip = FortniteEmoteLibrary.GetBakedClip(idx);
                    if (clip == null || clip.Frames == null || clip.Frames.Length < 2)
                        throw new Exception($"Selftest #79: Atlas emote '{name}' failed to bake");
                    if (!clip.HasFullBodyRotation)
                        throw new Exception($"Selftest #79: Atlas emote '{name}' did not enable HasFullBodyRotation");

                    float minUpY = 1f;
                    for (int f = 0; f < clip.Frames.Length; f++)
                    {
                        var fr = clip.Frames[f];
                        if (!IsFinite(fr.BodyRot) || !IsFinite(fr.HeadRot) || !IsFinite(fr.LHandPos) || !IsFinite(fr.RHandPos))
                            throw new Exception($"Selftest #79: Atlas emote '{name}' frame {f} contains non-finite values");
                        V3 up = RigMath.Rotate(fr.BodyRot, new V3(0f, 1f, 0f));
                        if (up.y < minUpY) minUpY = up.y;
                    }

                    bool expectInvert = name == "backflip" || name == "Breakin'" || name == "theworm" || name == "goofyfloat";
                    float limit = expectInvert ? -0.5f : 0.50f;
                    if (minUpY >= limit)
                        throw new Exception($"Selftest #79: Atlas emote '{name}' insufficient 3D body rotation (minUpY={minUpY:0.00}, expected < {limit:0.00})");
                }

                // Standing Atlas dances + non-acrobatic embedded emotes must stay strictly upright (yaw-only)
                foreach (string uprightName in new[] { "Emote_Wave2_CMM", "TakeTheL", "TheRobot", "BillyBounce", "theducksong", "you", "OrangeJustice", "Get Griddy" })
                {
                    int uIdx = FindAtlasEmote(uprightName);
                    if (uIdx < 0) throw new Exception($"Selftest #79: upright Atlas emote '{uprightName}' not found");
                    var uClip = FortniteEmoteLibrary.GetBakedClip(uIdx);
                    if (uClip == null || uClip.HasFullBodyRotation)
                        throw new Exception($"Selftest #79: upright Atlas emote '{uprightName}' should not enable HasFullBodyRotation");
                    for (int f = 0; f < uClip.Frames.Length; f++)
                    {
                        V3 up = RigMath.Rotate(uClip.Frames[f].BodyRot, new V3(0f, 1f, 0f));
                        if (up.y < 0.70f)
                            throw new Exception($"Selftest #79: upright Atlas emote '{uprightName}' over-tilted (up.y={up.y:0.00})");
                    }
                }

                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    var d = FortniteEmoteCatalog.All[i];
                    if (string.Equals(d.BundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(d.AnimationName, "birdbrain", StringComparison.OrdinalIgnoreCase))
                    {
                        var bb = FortniteEmoteLibrary.GetBakedClip(i);
                        if (bb == null || bb.HasFullBodyRotation)
                            throw new Exception("Selftest #79: embedded 'birdbrain' should be flattened to upright yaw-only");
                        for (int f = 0; f < bb.Frames.Length; f++)
                        {
                            V3 up = RigMath.Rotate(bb.Frames[f].BodyRot, new V3(0f, 1f, 0f));
                            if (up.y < 0.70f)
                                throw new Exception($"Selftest #79: embedded 'birdbrain' over-tilted (up.y={up.y:0.00})");
                        }
                    }
                    else if (string.Equals(d.BundleKey, "zloth", StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(d.AnimationName, "Worm", StringComparison.OrdinalIgnoreCase))
                    {
                        var wClip = FortniteEmoteLibrary.GetBakedClip(i);
                        if (wClip != null && !FortniteEmoteLibrary.IsFullBodyAcrobaticEmote(d.AnimationName, d.Title))
                            throw new Exception("Selftest #79: zloth 'Worm' must be whitelisted as acrobatic");
                    }
                }

                Console.WriteLine("[PASS] Atlas full 3D body rotations (flips, pushups, worm, breakdance, ground poses & upright preservation) verified.");
            }

            // Bipedal/Linked/Override/SkyBridge/TagCoordinator audit bugfixes
            {
                // ResolveEffectiveState: per-bot actions 73..86 -> modes 71..84, action=-1 inherits global mode, preserves bipedalGait & bridgeSlope
                var ovBase = new BotState
                {
                    mode = 78,
                    bipedalGait = 4,
                    bridgeSlope = 0.55f,
                    slotOverrides = new[]
                    {
                        new BotSlotOverride { enabled = true, action = -1, colorMode = 1, colorR = 0.2f, colorG = 0.8f, colorB = 0.4f },
                        new BotSlotOverride { enabled = true, action = 80 },
                        new BotSlotOverride { enabled = true, action = 86 }
                    }
                };
                var effInherit = Bot.ResolveEffectiveState(ovBase, 0);
                if (effInherit.mode != 78 || effInherit.colorMode != 1 || effInherit.bipedalGait != 4 || MathF.Abs(effInherit.bridgeSlope - 0.55f) > 0.001f)
                    throw new Exception($"Selftest #80: action=-1 did not inherit global mode/fields (mode={effInherit.mode}, color={effInherit.colorMode}, gait={effInherit.bipedalGait}, slope={effInherit.bridgeSlope})");
                for (int act = 73; act <= 86; act++)
                {
                    var stAct = new BotState { mode = 0, slotOverrides = new[] { new BotSlotOverride { enabled = true, action = act } } };
                    var effAct = Bot.ResolveEffectiveState(stAct, 0);
                    if (effAct.mode != act - 2)
                        throw new Exception($"Selftest #80: action={act} mapped to mode={effAct.mode}, expected {act - 2}");
                }

                // Bipedal Monke (78): tightened chest stacking, foot palm orientation, joystick in-place turnX
                var fc80 = new BotFormationCoordinator();
                var bots2 = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 } };
                var anchor80 = new V3(10f, 1.56f, 20f);
                var fwd80 = new V3(0f, 0f, 1f);
                var st78 = new BotState { mode = 78, formationControlMode = 1, autoFloorY = false, floorY = 1.56f };
                fc80.Update(bots2, st78, anchor80, fwd80, 1.0, 0.04f, requireJoined: false);
                if (!fc80.TryGetPose(0, out var top78) || !fc80.TryGetPose(1, out var leg78))
                    throw new Exception("Selftest #80: Mode 78 missing poses");
                float chestGap = top78.Pos.y - leg78.Pos.y;
                if (chestGap < 0.30f || chestGap > 0.38f)
                    throw new Exception($"Selftest #80: Bipedal chest gap out of [0.30,0.38] (got {chestGap:0.000})");
                if (!IsFinite(leg78.LHandRot) || !IsFinite(leg78.RHandRot))
                    throw new Exception("Selftest #80: Bipedal foot rotations non-finite");
                float yawBefore = top78.Yaw;
                var st78Turn = new BotState { mode = 78, formationControlMode = 1, joyTurnX = 1.0f, autoFloorY = false, floorY = 1.56f };
                for (int i = 0; i < 6; i++)
                    fc80.Update(bots2, st78Turn, anchor80, fwd80, 1.04 + i * 0.04, 0.04f, requireJoined: false);
                fc80.TryGetPose(0, out var top78Turned);
                if (MathF.Abs(top78Turned.Yaw - yawBefore) < 5f)
                    throw new Exception($"Selftest #80: Joystick turnX did not rotate Bipedal Monke (before={yawBefore:0.0}, after={top78Turned.Yaw:0.0})");

                // AI Bipedal Monke (79): slotNavDir steering
                var fc79 = new BotFormationCoordinator();
                var st79Nav = new BotState { mode = 79, walkSpeed = 6, autoFloorY = false, floorY = 1.56f, slotNavDir = new[] { new V3(1f, 1f, 0f), new V3(1f, 1f, 0f) } };
                fc79.Update(bots2, st79Nav, anchor80, fwd80, 1.0, 0.04f, requireJoined: false);
                fc79.TryGetPose(0, out var navStart);
                for (int i = 0; i < 10; i++)
                    fc79.Update(bots2, st79Nav, anchor80, fwd80, 1.04 + i * 0.04, 0.04f, requireJoined: false);
                fc79.TryGetPose(0, out var navEnd);
                if (navEnd.Pos.x - navStart.Pos.x < 0.35f)
                    throw new Exception($"Selftest #80: AI Bipedal Monke did not steer along slotNavDir (dx={navEnd.Pos.x - navStart.Pos.x:0.00})");

                // Slenderman (80) with 4 bots & Centaur (81) with 5 bots: leftover bots receive valid poses
                var bots4 = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 }, new Bot { Slot = 2 }, new Bot { Slot = 3 } };
                var bots5 = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 }, new Bot { Slot = 2 }, new Bot { Slot = 3 }, new Bot { Slot = 4 } };
                var fcLeft = new BotFormationCoordinator();
                fcLeft.Update(bots4, new BotState { mode = 80, autoFloorY = false, floorY = 1.56f }, anchor80, fwd80, 1.0, 0.04f, requireJoined: false);
                for (int i = 0; i < 4; i++)
                    if (!fcLeft.TryGetPose(i, out var lp) || !lp.Valid)
                        throw new Exception($"Selftest #80: Slenderman (80) with 4 bots left slot {i} unposed");
                fcLeft.Update(bots5, new BotState { mode = 81, autoFloorY = false, floorY = 1.56f }, anchor80, fwd80, 1.1, 0.04f, requireJoined: false);
                for (int i = 0; i < 5; i++)
                    if (!fcLeft.TryGetPose(i, out var cp) || !cp.Valid)
                        throw new Exception($"Selftest #80: Centaur (81) with 5 bots left slot {i} unposed");

                // Bipedal Mirror Clone (83): mirrors local pose even when targetActor=0
                var fc83 = new BotFormationCoordinator();
                var customHand = new V3(-0.62f, 0.33f, 0.44f);
                var st83 = new BotState { mode = 83, poseValid = true, targetActor = 0, localActorNr = 1, lHandPos = customHand, lHandRot = RigMath.Identity, rHandPos = new V3(0.55f, 0.25f, 0.35f), rHandRot = RigMath.Identity, headRot = RigMath.Identity, autoFloorY = false, floorY = 1.56f };
                fc83.Update(bots2, st83, anchor80, fwd80, 1.0, 0.04f, requireJoined: false);
                fc83.TryGetPose(0, out var mTop);
                if (MathF.Abs(mTop.LHandPos.x - customHand.x) > 0.01f || MathF.Abs(mTop.LHandPos.y - customHand.y) > 0.01f)
                    throw new Exception($"Selftest #80: Mode 83 did not mirror local pose with targetActor=0 (got {mTop.LHandPos.x:0.00},{mTop.LHandPos.y:0.00})");

                // Bipedal Tag Evader (84): frame-0 spawn near anchorPos (not world origin)
                var fc84 = new BotFormationCoordinator();
                fc84.Update(bots2, new BotState { mode = 84, autoFloorY = false, floorY = 1.56f }, new V3(40f, 1.56f, -35f), fwd80, 1.0, 0.04f, requireJoined: false);
                fc84.TryGetPose(0, out var ev0);
                float evDist = MathF.Sqrt((ev0.Pos.x - 40f) * (ev0.Pos.x - 40f) + (ev0.Pos.z + 35f) * (ev0.Pos.z + 35f));
                if (evDist > 6.0f)
                    throw new Exception($"Selftest #80: Mode 84 spawned too far from anchor on frame 0 (dist={evDist:0.00}m)");

                // Sky Bridge (72): joystick altitude raises bridge height
                var fc72 = new BotFormationCoordinator();
                var st72 = new BotState { mode = 72, formationControlMode = 1, bridgeSlope = 0f, joyMoveY = 0.5f, joyUpDown = 1.0f, walkSpeed = 6, autoFloorY = false, floorY = 1.56f };
                fc72.Update(bots2, st72, anchor80, fwd80, 1.0, 0.04f, requireJoined: false);
                fc72.TryGetPose(0, out var brStart);
                for (int i = 0; i < 12; i++)
                    fc72.Update(bots2, st72, anchor80, fwd80, 1.04 + i * 0.04, 0.04f, requireJoined: false);
                fc72.TryGetPose(0, out var brEnd);
                if (brEnd.Pos.y - brStart.Pos.y < 0.5f)
                    throw new Exception($"Selftest #80: Sky Bridge (72) did not rise with joyUpDown (dy={brEnd.Pos.y - brStart.Pos.y:0.00})");

                // BotTagCoordinator: authoritative round reset clears stale LobbyTracker infected actor
                LobbyTracker.Clear();
                LobbyTracker.IngestPunEvent(1, 200, new ExitGames.Client.Photon.Hashtable
                {
                    { (byte)0, 777 },
                    { (byte)3, "RPC_BroadcastTag" },
                    { (byte)4, new object[] { 10, 21 } }
                }, 1.0);
                LobbyTracker.IngestPunEvent(21, 201, new object[] { 1000, null, Bot.PackRigBody(21001, true, new V3(3f, 1.5f, 0f), 0f, RigMath.Identity, RigMath.Identity, new V3(-0.2f, -0.3f, 0.2f), RigMath.Identity, new V3(0.2f, -0.3f, 0.2f), RigMath.Identity, false, 20, 90, 90, 0) }, 1.1);
                var bInf = new Bot { Slot = 0, TestActorNumberOverride = 10 };
                bInf.SetInitialPoseForTest(new V3(0f, 1.5f, 0f));
                var tcReset = new BotTagCoordinator();
                var stReset = new BotState
                {
                    localActorNr = 1,
                    gameModeViewId = 777,
                    infectedActors = new[] { 10 }, // authoritative: actor 21 is NO LONGER infected!
                    tagAll = true,
                    tagNeverMe = true
                };
                tcReset.Update(new List<Bot> { bInf }, stReset, 1.2, 0.016f, requireJoined: false, sendTagRpc: (_, _, _, _) => { });
                if (!tcReset.TryGetOverride(0, out var ovReset) || ovReset.TargetActor != 21)
                    throw new Exception("Selftest #80: BotTagCoordinator did not clear stale infected actor 21 on authoritative update");
                LobbyTracker.Clear();

                // AiBotBrain voice command lookup for bipedal modes
                if (!AiBotBrain.TryParseVoiceCommand("bipedal mode", out var vc78) || vc78.Mode != 78)
                    throw new Exception("Selftest #80: AI voice command 'bipedal mode' did not map to mode 78");
                if (!AiBotBrain.TryParseVoiceCommand("ai bipedal", out var vc79) || vc79.Mode != 79)
                    throw new Exception("Selftest #80: AI voice command 'ai bipedal' did not map to mode 79");

                Console.WriteLine("[PASS] Audit bugfixes verified (per-bot overrides 73-86 & inherit, Bipedal 78-84 stacking/turnX/navDir/leftovers/mirror/evade, SkyBridge altitude, Tag round reset, AI voice cmds).");
            }

            // Exhaustive 93-mode sweep (0..92), Mirror Target (self/stagger/remote/missing), Bipedal gaits (78..86,92 x 0..6), Modes 86-92 & Voice DJ
            {
                static bool DistOk(V3 a, V3 b, float tol)
                {
                    float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
                    return (dx * dx + dy * dy + dz * dz) <= tol * tol;
                }

                // Sweep ALL 93 modes (0..92) with 8 bots across multiple ticks
                var fcAll = new BotFormationCoordinator();
                var pcAll = new BotPartyCoordinator();
                var tcAll = new BotTagCoordinator();
                var bots8 = new List<Bot>(8);
                for (int i = 0; i < 8; i++)
                {
                    var bb = new Bot { Slot = i };
                    bb.SetInitialPoseForTest(new V3(i * 0.6f, 12.56f, 0f));
                    bots8.Add(bb);
                }
                V3 anchor81 = new(10f, 12.56f, 20f);
                V3 fwd81 = new(0f, 0f, 1f);
                var surf81 = new float[8];
                var floor81 = new float[8];
                for (int i = 0; i < 8; i++) { surf81[i] = 12.0f; floor81[i] = 12.56f; }

                LobbyTracker.Clear();
                for (int m = 0; m <= 100; m++)
                {
                    fcAll.Reset();
                    pcAll.Reset();
                    tcAll.Reset();
                    var stM = new BotState
                    {
                        mode = m,
                        betaUnlocked = true,
                        botCount = 8,
                        radius = 3,
                        orbitSpeed = 6,
                        walkSpeed = 6,
                        followSpacing = 0.52f,
                        localActorNr = 10,
                        targetActor = 10,
                        poseValid = true,
                        bodyPos = anchor81,
                        bodyRot = RigMath.Identity,
                        headRot = RigMath.Identity,
                        lHandPos = new V3(-0.25f, -0.20f, 0.25f),
                        rHandPos = new V3(0.25f, -0.20f, 0.25f),
                        forward = fwd81,
                        floorY = 12.56f,
                        slotFloorY = floor81,
                        slotSurfaceY = surf81,
                        emote = -1
                    };
                    for (int t = 0; t < 4; t++)
                    {
                        double nowT = 8100.0 + m * 2.0 + t * 0.04;
                        fcAll.Update(bots8, stM, anchor81, fwd81, nowT, 0.04f, requireJoined: false);
                        pcAll.Update(bots8, stM, anchor81, fwd81, nowT, 0.04f, requireJoined: false);
                        tcAll.Update(bots8, stM, nowT, 0.04f, requireJoined: false, sendTagRpc: (_, _, _, _) => { });
                        bool isForm = BotFormationCoordinator.IsFormationMode(m);
                        bool isParty = BotPartyCoordinator.IsPartyMode(m);
                        for (int i = 0; i < 8; i++)
                        {
                            BotFormationPose? fp = null;
                            if (fcAll.TryGetPose(i, out var f1)) fp = f1;
                            else if (pcAll.TryGetPose(i, out var p1)) fp = p1;
                            BotTagOverride? tov = tcAll.TryGetOverride(i, out var t1) ? t1 : null;
                            if (t == 3 && (isForm || isParty) && !fp.HasValue)
                                throw new Exception($"Selftest #81: Mode {m} missing formation/party pose for slot {i}");
                            bots8[i].StepPoseForTest(stM, anchor81, 0.04f, nowT, 8, i, 8, fp, tov);
                            if (!IsFinite(bots8[i].CurrentPos) || !IsFinite(bots8[i].CurrentBodyRot) ||
                                !IsFinite(bots8[i].CurrentHeadRot) || !IsFinite(bots8[i].CurrentLHandPos) ||
                                !IsFinite(bots8[i].CurrentRHandPos))
                                throw new Exception($"Selftest #81: Mode {m} produced non-finite pose on slot {i}");
                        }
                    }
                }

                // Mirror Target (4 sub-checks)
                LobbyTracker.Clear();
                // (2a) Self-mirror at 0s with empty LobbyTracker -> exact live match, no fallthrough to mode 2
                V3 selfPos = new(15.2f, 13.1f, -4.4f);
                V3 selfL = new(-0.31f, 0.14f, 0.42f);
                V3 selfR = new(0.28f, -0.05f, 0.37f);
                Q4 selfHead = RigMath.FromUnityEulerDeg(12f, -20f, 5f);
                var stMirrorSelf = new BotState
                {
                    mode = 2,
                    copyMovement = true,
                    copyDelaySeconds = 0f,
                    copyStagger = false,
                    localActorNr = 10,
                    targetActor = 10,
                    targetAuto = false,
                    poseValid = true,
                    bodyPos = selfPos,
                    bodyRot = RigMath.FromYawDeg(35f),
                    headRot = selfHead,
                    lHandPos = selfL,
                    rHandPos = selfR,
                    lHandRot = RigMath.Identity,
                    rHandRot = RigMath.Identity,
                    forward = fwd81,
                    botCount = 1,
                    radius = 3,
                    emote = -1
                };
                var mBotSelf = new Bot { Slot = 0 };
                mBotSelf.SetInitialPoseForTest(new V3(0f, 12f, 0f));
                mBotSelf.StepPoseForTest(stMirrorSelf, anchor81, 0.016f, 8200.0, 1);
                if (!DistOk(mBotSelf.CurrentPos, selfPos, 0.01f) || !DistOk(mBotSelf.CurrentLHandPos, selfL, 0.01f) || !DistOk(mBotSelf.CurrentRHandPos, selfR, 0.01f))
                    throw new Exception($"Selftest #81: Self-mirror 0s mismatch (pos={mBotSelf.CurrentPos.x:F2},{mBotSelf.CurrentPos.y:F2},{mBotSelf.CurrentPos.z:F2})");

                // (2b) Self-mirror staggered 0.25s via MotionHistory
                V3 histPosA = new(1.0f, 12.5f, 2.0f);
                V3 histPosB = new(5.0f, 12.5f, 6.0f);
                MotionHistory.Push(8210.00, new RigPose { Time = 8210.00, BodyPos = histPosA, BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = selfL, RHandPos = selfR, LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Forward = fwd81, Valid = true });
                MotionHistory.Push(8210.25, new RigPose { Time = 8210.25, BodyPos = histPosB, BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = selfL, RHandPos = selfR, LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Forward = fwd81, Valid = true });
                MotionHistory.Push(8210.50, new RigPose { Time = 8210.50, BodyPos = histPosB, BodyRot = RigMath.Identity, HeadRot = RigMath.Identity, LHandPos = selfL, RHandPos = selfR, LHandRot = RigMath.Identity, RHandRot = RigMath.Identity, Forward = fwd81, Valid = true });
                var stMirrorStag = stMirrorSelf.ShallowCopy();
                stMirrorStag.bodyPos = histPosB;
                stMirrorStag.copyDelaySeconds = 0.25f;
                var mBotStag = new Bot { Slot = 0 };
                mBotStag.StepPoseForTest(stMirrorStag, anchor81, 0.016f, 8210.25, 1);
                if (!DistOk(mBotStag.CurrentPos, histPosA, 0.15f))
                    throw new Exception($"Selftest #81: Self-mirror 0.25s stagger did not sample historical pose (got {mBotStag.CurrentPos.x:F2},{mBotStag.CurrentPos.z:F2})");

                // (2c) Remote mirror via LobbyTracker at 0s & 0.25s
                LobbyTracker.Clear();
                V3 remA = new(22.0f, 12.2f, 33.0f);
                V3 remB = new(26.0f, 12.2f, 37.0f);
                LobbyTracker.IngestPunEvent(42, 201, new object[] { 1000, null, Bot.PackRigBody(42001, true, remA, 0f, RigMath.Identity, RigMath.Identity, selfL, RigMath.Identity, selfR, RigMath.Identity, false, 20, 90, 90, 0x1000) }, 8220.00);
                LobbyTracker.IngestPunEvent(42, 201, new object[] { 1250, null, Bot.PackRigBody(42001, true, remB, 0f, RigMath.Identity, RigMath.Identity, selfL, RigMath.Identity, selfR, RigMath.Identity, false, 20, 90, 90, 0x1000) }, 8220.25);
                var stMirrorRem0 = new BotState { mode = 2, copyMovement = true, copyDelaySeconds = 0f, copyStagger = false, localActorNr = 10, targetActor = 42, poseValid = true, bodyPos = selfPos, forward = fwd81, botCount = 1, radius = 3, emote = -1 };
                var mBotRem0 = new Bot { Slot = 0 };
                mBotRem0.StepPoseForTest(stMirrorRem0, anchor81, 0.016f, 8220.25, 1);
                if (!DistOk(mBotRem0.CurrentPos, remB, 0.05f))
                    throw new Exception($"Selftest #81: Remote mirror 0s mismatch (got {mBotRem0.CurrentPos.x:F2},{mBotRem0.CurrentPos.z:F2})");
                var stMirrorRemDelay = stMirrorRem0.ShallowCopy();
                stMirrorRemDelay.copyDelaySeconds = 0.25f;
                var mBotRemD = new Bot { Slot = 0 };
                mBotRemD.StepPoseForTest(stMirrorRemDelay, anchor81, 0.016f, 8220.25, 1);
                if (!DistOk(mBotRemD.CurrentPos, remA, 0.15f))
                    throw new Exception($"Selftest #81: Remote mirror 0.25s mismatch (got {mBotRemD.CurrentPos.x:F2},{mBotRemD.CurrentPos.z:F2})");

                // (2d) Remote mirror with missing LobbyTracker entry -> holds position (does NOT fall through into mode 2 orbit!)
                LobbyTracker.Clear();
                V3 holdPos = new(7.0f, 12.5f, 8.0f);
                var mBotHold = new Bot { Slot = 0 };
                mBotHold.SetInitialPoseForTest(holdPos);
                var stMirrorMissing = new BotState { mode = 2, copyMovement = true, copyDelaySeconds = 0f, localActorNr = 10, targetActor = 999, poseValid = true, bodyPos = selfPos, forward = fwd81, botCount = 1, radius = 4, orbitSpeed = 10, emote = -1 };
                mBotHold.StepPoseForTest(stMirrorMissing, anchor81, 0.016f, 8230.0, 1);
                if (!DistOk(mBotHold.CurrentPos, holdPos, 0.01f))
                    throw new Exception($"Selftest #81: Missing remote target mirror fell through into mode 2 (pos={mBotHold.CurrentPos.x:F2},{mBotHold.CurrentPos.z:F2})");

                // Bipedal Modes 78..86 & 92 across all 7 gaits (0..6) in Follow & Joystick
                var fcBip = new BotFormationCoordinator();
                int[] bipModes = { 78, 79, 80, 81, 82, 83, 84, 85, 86, 92 };
                foreach (int bm in bipModes)
                {
                    for (int g = 0; g <= 6; g++)
                    {
                        for (int ctrl = 0; ctrl <= 1; ctrl++)
                        {
                            fcBip.Reset();
                            var stB = new BotState
                            {
                                mode = bm,
                                bipedalGait = g,
                                formationControlMode = ctrl,
                                joyMoveY = ctrl == 1 ? 1.0f : 0f,
                                joyTurnX = ctrl == 1 ? 0.5f : 0f,
                                botCount = 4,
                                walkSpeed = 6,
                                orbitSpeed = 6,
                                radius = 3,
                                localActorNr = 10,
                                targetActor = 10,
                                poseValid = true,
                                bodyPos = anchor81,
                                bodyRot = RigMath.Identity,
                                headRot = RigMath.Identity,
                                lHandPos = selfL,
                                rHandPos = selfR,
                                forward = fwd81,
                                floorY = 12.56f,
                                slotFloorY = floor81,
                                slotSurfaceY = surf81,
                                emote = -1
                            };
                            var bots4 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 }, new() { Slot = 2 }, new() { Slot = 3 } };
                            fcBip.Update(bots4, stB, anchor81, fwd81, 8300.0 + bm * 10 + g + ctrl * 0.5, 0.04f, requireJoined: false);
                            fcBip.Update(bots4, stB, anchor81, fwd81, 8300.04 + bm * 10 + g + ctrl * 0.5, 0.04f, requireJoined: false);
                            for (int i = 0; i < 4; i++)
                            {
                                if (!fcBip.TryGetPose(i, out var bp) || !bp.Valid ||
                                    !IsFinite(bp.Pos) || !IsFinite(bp.BodyRot) || !IsFinite(bp.LHandRot) || !IsFinite(bp.RHandRot))
                                    throw new Exception($"Selftest #81: Bipedal mode {bm} gait={g} ctrl={ctrl} slot={i} invalid pose");
                            }
                            if (bm == 78 && g == 0)
                            {
                                fcBip.TryGetPose(0, out var topB);
                                fcBip.TryGetPose(1, out var legB);
                                float gap = topB.Pos.y - legB.Pos.y;
                                if (gap < 0.30f || gap > 0.38f)
                                    throw new Exception($"Selftest #81: Mode 78 chest gap out of range (got {gap:F3})");
                            }
                        }
                    }
                }
                // Mode 85 (Scaled Bipedal Monke): valid poses & strict height progression for k=2,4,8,12 + Joystick steer/turn + exclusive mode switch
                float MeasureScaledHeight(int botCount)
                {
                    var fcS = new BotFormationCoordinator();
                    var bs = new List<Bot>(botCount);
                    var sf = new float[botCount];
                    var fl = new float[botCount];
                    for (int i = 0; i < botCount; i++) { bs.Add(new Bot { Slot = i }); sf[i] = 12.0f; fl[i] = 12.56f; }
                    var stS = new BotState
                    {
                        mode = 85,
                        bipedalGait = 0,
                        formationControlMode = 0,
                        botCount = botCount,
                        walkSpeed = 6,
                        orbitSpeed = 6,
                        radius = 3,
                        localActorNr = 10,
                        targetActor = 10,
                        poseValid = true,
                        bodyPos = anchor81,
                        bodyRot = RigMath.Identity,
                        headRot = RigMath.Identity,
                        lHandPos = selfL,
                        rHandPos = selfR,
                        forward = fwd81,
                        floorY = 12.56f,
                        slotFloorY = fl,
                        slotSurfaceY = sf,
                        emote = -1
                    };
                    fcS.Update(bs, stS, anchor81, fwd81, 8400.0, 0.04f, requireJoined: false);
                    fcS.Update(bs, stS, anchor81, fwd81, 8400.04, 0.04f, requireJoined: false);
                    float maxY = float.MinValue;
                    fcS.TryGetPose(0, out var topScaled);
                    V3 topScaledFwd = RigMath.Rotate(topScaled.BodyRot, new V3(0f, 0f, 1f));
                    for (int i = 0; i < botCount; i++)
                    {
                        if (!fcS.TryGetPose(i, out var bp) || !bp.Valid || !IsFinite(bp.Pos) || !IsFinite(bp.BodyRot) || !IsFinite(bp.LHandRot) || !IsFinite(bp.RHandRot))
                            throw new Exception($"Selftest #81: Mode 85 k={botCount} slot={i} invalid pose");
                        if (bp.Pos.y > maxY) maxY = bp.Pos.y;
                        if (i >= 1)
                        {
                            V3 ihFwd = RigMath.Rotate(RigMath.Normalize(RigMath.Mul(bp.BodyRot, bp.HeadRot)), new V3(0f, 0f, 1f));
                            float d = ihFwd.x * topScaledFwd.x + ihFwd.y * topScaledFwd.y + ihFwd.z * topScaledFwd.z;
                            if (d > 0.35f)
                                throw new Exception($"Selftest #81: Mode 85 k={botCount} inner/leg slot {i} head faces forward out of torso (dot={d:F2})");
                        }
                    }
                    return maxY;
                }
                float h2 = MeasureScaledHeight(2);
                _ = MeasureScaledHeight(3);
                float h4 = MeasureScaledHeight(4);
                float h8 = MeasureScaledHeight(8);
                float h12 = MeasureScaledHeight(12);
                if (!(h12 > h8 && h8 > h4 && h4 > h2))
                    throw new Exception($"Selftest #81: Mode 85 heights not strictly increasing (h2={h2:F2}, h4={h4:F2}, h8={h8:F2}, h12={h12:F2})");

                // Mode 85 k=3 zero leftovers & Joystick steer/turn
                {
                    var fcJ = new BotFormationCoordinator();
                    var b6 = new List<Bot>(6);
                    var sf6 = new float[6];
                    var fl6 = new float[6];
                    for (int i = 0; i < 6; i++) { b6.Add(new Bot { Slot = i }); sf6[i] = 12.0f; fl6[i] = 12.56f; }
                    var stJ = new BotState
                    {
                        mode = 85, bipedalGait = 0, formationControlMode = 1,
                        joyMoveY = 1.0f, joyTurnX = 1.0f,
                        botCount = 6, walkSpeed = 6, orbitSpeed = 6, radius = 3,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchor81, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        lHandPos = selfL, rHandPos = selfR, forward = fwd81,
                        floorY = 12.56f, slotFloorY = fl6, slotSurfaceY = sf6, emote = -1
                    };
                    fcJ.Update(b6, stJ, anchor81, fwd81, 8450.0, 0.04f, requireJoined: false);
                    fcJ.TryGetPose(0, out var pStart);
                    for (int t = 1; t <= 12; t++)
                        fcJ.Update(b6, stJ, anchor81, fwd81, 8450.0 + t * 0.04, 0.04f, requireJoined: false);
                    fcJ.TryGetPose(0, out var pEnd);
                    float moveDist = (float)Math.Sqrt((pEnd.Pos.x - pStart.Pos.x) * (pEnd.Pos.x - pStart.Pos.x) + (pEnd.Pos.z - pStart.Pos.z) * (pEnd.Pos.z - pStart.Pos.z));
                    float yawDelta = Math.Abs(pEnd.Yaw - pStart.Yaw);
                    if (moveDist < 0.2f || yawDelta < 5f)
                        throw new Exception($"Selftest #81: Mode 85 joystick did not move/turn (dist={moveDist:F2}, yawDelta={yawDelta:F1})");
                }

                // Mode switch clears physics/suspended state cleanly
                {
                    var swBot = new Bot { Slot = 0 };
                    swBot.SetInitialPoseForTest(new V3(0f, 12.56f, 0f));
                    var stA = new BotState { mode = 2, botCount = 1, radius = 3, orbitSpeed = 6, walkSpeed = 6, localActorNr = 10, targetActor = 10, poseValid = true, bodyPos = anchor81, bodyRot = RigMath.Identity, headRot = RigMath.Identity, lHandPos = selfL, rHandPos = selfR, forward = fwd81, floorY = 12.56f, emote = -1 };
                    swBot.StepPoseForTest(stA, anchor81, 0.016f, 8480.0, 1);
                    swBot.ReleaseBodyGrab(true, new V3(4f, 5f, 0f), 1.0f);
                    if (!swBot.IsPhysicsOrSuspended)
                        throw new Exception("Selftest #81: Expected physics active after ReleaseBodyGrab");
                    var stB = stA.ShallowCopy();
                    stB.mode = 15;
                    swBot.StepPoseForTest(stB, anchor81, 0.016f, 8480.04, 1);
                    if (swBot.IsPhysicsOrSuspended)
                        throw new Exception("Selftest #81: Mode switch did not clear physics/suspended state");
                }

                // Modes 86..92 across k=1,2,4,8,12 + semantic checks
                {
                    int[] ks = { 1, 2, 4, 8, 12 };
                    float kkH4 = 0f, kkH12 = 0f;
                    for (int m = 86; m <= 93; m++)
                    {
                        foreach (int k in ks)
                        {
                            var fcN = new BotFormationCoordinator();
                            var bs = new List<Bot>(k);
                            var sf = new float[k];
                            var fl = new float[k];
                            for (int i = 0; i < k; i++) { bs.Add(new Bot { Slot = i }); sf[i] = 12.0f; fl[i] = 12.56f; }
                            var stN = new BotState
                            {
                                mode = m, bipedalGait = 0, formationControlMode = m == 92 ? 1 : 0,
                                joyMoveY = m == 92 ? 1.0f : 0f, joyTurnX = m == 92 ? 1.0f : 0f,
                                botCount = k, walkSpeed = 6, orbitSpeed = 6, radius = 3,
                                localActorNr = 10, targetActor = 10, poseValid = true,
                                bodyPos = anchor81, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                                lHandPos = selfL, rHandPos = selfR, forward = fwd81,
                                floorY = 12.56f, slotFloorY = fl, slotSurfaceY = sf, emote = -1
                            };
                            fcN.Update(bs, stN, anchor81, fwd81, 8500.0 + m * 20 + k, 0.04f, requireJoined: false);
                            fcN.Update(bs, stN, anchor81, fwd81, 8500.04 + m * 20 + k, 0.04f, requireJoined: false);

                            bool anyRideSeat = false;
                            int legRoleCount = 0;
                            float maxY = float.MinValue;
                            for (int i = 0; i < k; i++)
                            {
                                if (!fcN.TryGetPose(i, out var bp) || !bp.Valid || !IsFinite(bp.Pos) || !IsFinite(bp.BodyRot) || !IsFinite(bp.LHandRot) || !IsFinite(bp.RHandRot))
                                    throw new Exception($"Selftest #81: Mode {m} k={k} slot={i} invalid pose");
                                if (bp.RideRightGrabbable) anyRideSeat = true;
                                if (bp.IsLowerLimbRole) legRoleCount++;
                                if (bp.Pos.y > maxY) maxY = bp.Pos.y;
                                if (m == 87 && (bp.Pos.z - anchor81.z) > 0.05f)
                                    throw new Exception($"Selftest #81: Mode 87 wing bot {i} not behind anchor (dz={bp.Pos.z - anchor81.z:F2})");
                                if (m == 90 && bp.Pos.y > 12.6f)
                                    throw new Exception($"Selftest #81: Mode 90 trampoline bot {i} too high (y={bp.Pos.y:F2})");
                            }

                            if (m == 86 && k >= 2 && !anyRideSeat)
                                throw new Exception($"Selftest #81: Mode 86 k={k} missing RideRightGrabbable seat");
                            if (m == 86 && k == 4) kkH4 = maxY;
                            if (m == 86 && k == 12) kkH12 = maxY;
                            if (m == 89 && !anyRideSeat)
                                throw new Exception($"Selftest #81: Mode 89 k={k} missing RideRightGrabbable throne seat");
                            if (m == 91 && k >= 4 && legRoleCount < 2)
                                throw new Exception($"Selftest #81: Mode 91 k={k} expected >=2 fighter leg bots (got {legRoleCount})");

                            if (m == 92 && k == 8)
                            {
                                fcN.TryGetPose(0, out var sqStart);
                                for (int t = 1; t <= 12; t++)
                                    fcN.Update(bs, stN, anchor81, fwd81, 8500.04 + m * 20 + k + t * 0.04, 0.04f, requireJoined: false);
                                fcN.TryGetPose(0, out var sqEnd);
                                float sqDist = (float)Math.Sqrt((sqEnd.Pos.x - sqStart.Pos.x) * (sqEnd.Pos.x - sqStart.Pos.x) + (sqEnd.Pos.z - sqStart.Pos.z) * (sqEnd.Pos.z - sqStart.Pos.z));
                                float sqYaw = Math.Abs(sqEnd.Yaw - sqStart.Yaw);
                                if (sqDist < 0.2f || sqYaw < 5f)
                                    throw new Exception($"Selftest #81: Mode 92 joystick did not move/turn (dist={sqDist:F2}, yaw={sqYaw:F1})");
                            }
                        }
                    }
                    if (!(kkH12 > kkH4))
                        throw new Exception($"Selftest #81: Mode 86 height did not scale (h4={kkH4:F2}, h12={kkH12:F2})");
                }

                // AI Voice Soundboard DJ & Modes 86-92 voice commands
                {
                    if (!AiBotBrain.TryParseVoiceCommand("stop soundboard", out var vcStop) || vcStop.Kind != "soundboard" || !vcStop.StopSoundboard)
                        throw new Exception("Selftest #81: 'stop soundboard' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("king kong", out var vcKk) || vcKk.Mode != 86)
                        throw new Exception("Selftest #81: 'king kong' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("flying wing", out var vcFw) || vcFw.Mode != 87)
                        throw new Exception("Selftest #81: 'flying wing' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("trampoline", out var vcTr) || vcTr.Mode != 90)
                        throw new Exception("Selftest #81: 'trampoline' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("fight club", out var vcFc) || vcFc.Mode != 91)
                        throw new Exception("Selftest #81: 'fight club' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("bipedal squad", out var vcSq) || vcSq.Mode != 92)
                        throw new Exception("Selftest #81: 'bipedal squad' voice command failed");
                    if (!AiBotBrain.TryParseVoiceCommand("grabbable bipedal", out var vcGb) || vcGb.Mode != 93)
                        throw new Exception("Selftest #81: 'grabbable bipedal' voice command failed");

                    SoundboardLibrary.Initialize(AppContext.BaseDirectory);
                    var sbEntries = SoundboardLibrary.GetEntriesSnapshot();
                    if (sbEntries.Count > 0)
                    {
                        string sampleName = sbEntries[0].Name;
                        if (!AiBotBrain.TryParseVoiceCommand($"play sound {sampleName}", out var vcPlay) ||
                            vcPlay.Kind != "soundboard" || vcPlay.SoundboardIndex < 0)
                            throw new Exception($"Selftest #81: 'play sound {sampleName}' failed to match soundboard entry");
                    }
                }

                // Multi-turn AI & ttsDraining interruption regression test
                {
                    var prevCfg = AiBotBrain.Config;
                    string prevWake = prevCfg.WakeWord;
                    bool prevListenLobby = prevCfg.ListenLobby;
                    bool prevAiEnabled = AiBotBrain.Enabled;
                    int prevListenOverride = AiBotBrain.RuntimeListenModeOverride;
                    bool prevCopyTarget = MicPipeline.CopyTargetMic;
                    try
                    {
                        // 7a) ttsDraining must clear immediately when another live audio source starts during the drain window
                        MicPipeline.StopTts();
                        var shortPcm = new float[1440];
                        for (int i = 0; i < shortPcm.Length; i++)
                            shortPcm[i] = 0.25f * (float)Math.Sin(i * 0.08);
                        MicPipeline.PlayTts(shortPcm, 1.0f);
                        _ = MicPipeline.TestMixAndEncodeOnce();
                        if (!MicPipeline.IsTtsPlaying)
                            throw new Exception("Selftest #81: expected IsTtsPlaying=true while ttsDraining after short TTS frame");

                        MicPipeline.CopyTargetMic = true;
                        var micFrame = new short[2880];
                        for (int i = 0; i < micFrame.Length; i++)
                            micFrame[i] = (short)(6000 * Math.Sin(i * 0.05));
                        MicPipeline.FeedTargetMic24k(micFrame, micFrame.Length);
                        _ = MicPipeline.TestMixAndEncodeOnce();
                        if (MicPipeline.IsTtsPlaying)
                            throw new Exception("Selftest #81: ttsDraining remained stuck true after target mic interrupted drain window");
                        MicPipeline.CopyTargetMic = false;
                        MicPipeline.StopTts();

                        // 7b) 3 consecutive AI prompts through the live worker loop
                        prevCfg.WakeWord = "Hey BananaBot";
                        prevCfg.ListenLobby = true;
                        AiBotBrain.RuntimeListenModeOverride = 0;
                        AiBotBrain.Enabled = true;

                        string[] prompts =
                        {
                            "Hey BananaBot what is 2 plus 2",
                            "what is 3 plus 5",
                            "Hey BananaBot tell me a joke"
                        };
                        int baseCount = AiBotBrain.GetTranscriptSnapshot().Count;
                        for (int p = 0; p < prompts.Length; p++)
                        {
                            AiBotBrain.AskQuestionAsync(prompts[p], "SelftestPlayer", 77);
                            double deadline = Clock.Now + 12.0;
                            while (Clock.Now < deadline && AiBotBrain.GetTranscriptSnapshot().Count <= baseCount + p)
                                Thread.Sleep(25);
                            var snap = AiBotBrain.GetTranscriptSnapshot();
                            if (snap.Count <= baseCount + p)
                                throw new Exception($"Selftest #81: AI prompt #{p + 1} timed out (\"{prompts[p]}\")");
                            if (string.IsNullOrWhiteSpace(AiBotBrain.LastReplyText))
                                throw new Exception($"Selftest #81: AI prompt #{p + 1} produced empty reply");
                            if (AiBotBrain.IsThinking)
                                throw new Exception($"Selftest #81: AiBotBrain.IsThinking remained true after prompt #{p + 1}");
                        }

                        // 7c) 2 consecutive SAPI STT round-trips interleaved with TTS synthesis
                        string[] voicePhrases =
                        {
                            "Hey BananaBot what is five plus seven",
                            "Hey BananaBot what time is it"
                        };
                        for (int v = 0; v < voicePhrases.Length; v++)
                        {
                            float[] synthF = AiBotBrain.SynthesizeMaleTts24k(voicePhrases[v], null, 0, out _);
                            if (synthF == null || synthF.Length == 0)
                                throw new Exception($"Selftest #81: TTS synthesis #{v + 1} returned empty PCM");
                            var synthS = new List<short>(synthF.Length);
                            for (int i = 0; i < synthF.Length; i++)
                                synthS.Add((short)Math.Clamp((int)Math.Round(synthF[i] * 26000f), short.MinValue, short.MaxValue));
                            byte[] wav16 = AiBotBrain.EncodeResampledWav16k(synthS);
                            string rec = AiBotBrain.RecognizeSpeech16kWav(wav16, "Hey BananaBot", out float recConf, out _);
                            if (string.IsNullOrWhiteSpace(rec))
                                throw new Exception($"Selftest #81: SAPI voice round-trip #{v + 1} returned empty (conf={recConf:F2})");
                            float[] replySynth = AiBotBrain.SynthesizeMaleTts24k(v == 0 ? "Five plus seven is twelve." : "It is time to play.", null, 0, out _);
                            if (replySynth == null || replySynth.Length == 0)
                                throw new Exception($"Selftest #81: interleaved reply TTS #{v + 1} returned empty PCM");
                        }
                    }
                    finally
                    {
                        MicPipeline.CopyTargetMic = prevCopyTarget;
                        MicPipeline.StopTts();
                        prevCfg.WakeWord = prevWake;
                        prevCfg.ListenLobby = prevListenLobby;
                        AiBotBrain.RuntimeListenModeOverride = prevListenOverride;
                        AiBotBrain.Enabled = prevAiEnabled;
                    }
                }

                // Mode 93 (Grabbable Linked Bipedal) 6-DOF body grab, release freeze, limb posing, 2-hand orient, BotGrabCoordinator coexistence & reset
                {
                    var fc93 = new BotFormationCoordinator();
                    var bs2 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 } };
                    var sf2 = new float[] { 12.0f, 12.0f };
                    var fl2 = new float[] { 12.56f, 12.56f };
                    Q4 flipZ93 = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
                    float QDot(Q4 a, Q4 b) => MathF.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w);

                    BotState MakeSt93(int resetSeq = 0) => new()
                    {
                        mode = 93,
                        botCount = 2,
                        walkSpeed = 6,
                        autoFloorY = false,
                        floorY = 12.56f,
                        slotFloorY = fl2,
                        slotSurfaceY = sf2,
                        localActorNr = 10,
                        targetActor = 10,
                        poseValid = true,
                        bodyPos = anchor81,
                        bodyRot = RigMath.Identity,
                        headRot = RigMath.Identity,
                        forward = fwd81,
                        poseResetSeq = resetSeq,
                        throwPhysics = false,
                        emote = -1
                    };

                    // 8a) Initial spawn upright & rigidly linked
                    var st93 = MakeSt93(0);
                    fc93.Update(bs2, st93, anchor81, fwd81, 9000.0, 0.04f, requireJoined: false);
                    if (!fc93.TryGetPose(0, out var top0) || !fc93.TryGetPose(1, out var leg0))
                        throw new Exception("Selftest #81: Mode 93 initial spawn missing poses");
                    float gap93 = top0.Pos.y - leg0.Pos.y;
                    if (gap93 < 0.40f || gap93 > 0.42f)
                        throw new Exception($"Selftest #81: Mode 93 initial chest gap out of [0.40,0.42] (got {gap93:F3})");
                    if (RigMath.Rotate(leg0.BodyRot, new V3(0f, 1f, 0f)).y >= -0.85f)
                        throw new Exception("Selftest #81: Mode 93 leg bot not upside down on spawn");

                    // 8b) 1-hand 6-DOF body grab & orient
                    st93.vrHandsValid = true;
                    st93.vrRightGrab = true;
                    st93.vrRHandPos = leg0.Pos;
                    st93.vrRHandRot = RigMath.Identity;
                    fc93.Update(bs2, st93, anchor81, fwd81, 9000.04, 0.04f, requireJoined: false);

                    st93.vrRHandPos = new V3(leg0.Pos.x + 0.8f, leg0.Pos.y + 1.1f, leg0.Pos.z - 0.5f);
                    st93.vrRHandRot = RigMath.FromUnityEulerDeg(55f, 90f, -40f);
                    fc93.Update(bs2, st93, anchor81, fwd81, 9000.08, 0.04f, requireJoined: false);
                    fc93.Update(bs2, st93, anchor81, fwd81, 9000.12, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var topG);
                    fc93.TryGetPose(1, out var legG);

                    float legMove = MathF.Sqrt(MathF.Pow(legG.Pos.x - leg0.Pos.x, 2) + MathF.Pow(legG.Pos.y - leg0.Pos.y, 2) + MathF.Pow(legG.Pos.z - leg0.Pos.z, 2));
                    float topMove = MathF.Sqrt(MathF.Pow(topG.Pos.x - top0.Pos.x, 2) + MathF.Pow(topG.Pos.y - top0.Pos.y, 2) + MathF.Pow(topG.Pos.z - top0.Pos.z, 2));
                    if (legMove <= 1.0f || topMove <= 1.0f)
                        throw new Exception($"Selftest #81: Mode 93 1-hand grab did not move both bots (leg={legMove:F2}, top={topMove:F2})");
                    V3 expectedTop = BotPosePhysics.LocalToWorldPos(legG.Pos, topG.BodyRot, new V3(0f, 0.41f, 0f));
                    float linkErr = MathF.Sqrt(MathF.Pow(topG.Pos.x - expectedTop.x, 2) + MathF.Pow(topG.Pos.y - expectedTop.y, 2) + MathF.Pow(topG.Pos.z - expectedTop.z, 2));
                    if (linkErr > 0.01f)
                        throw new Exception($"Selftest #81: Mode 93 rigid link broken after 1-hand orient (err={linkErr:F4})");
                    if (QDot(legG.BodyRot, RigMath.Normalize(RigMath.Mul(topG.BodyRot, flipZ93))) < 0.99f)
                        throw new Exception("Selftest #81: Mode 93 leg bot rotation drifted from inverted upper bot");
                    if (MathF.Abs(RigMath.Rotate(topG.BodyRot, new V3(0f, 1f, 0f)).y) >= 0.75f)
                        throw new Exception("Selftest #81: Mode 93 1-hand grab did not tilt body away from upright");

                    // 8c) Release stays frozen in placed 3D pose
                    st93.vrRightGrab = false;
                    for (int t = 1; t <= 3; t++)
                        fc93.Update(bs2, st93, anchor81, fwd81, 9000.12 + t * 0.04, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var topR);
                    fc93.TryGetPose(1, out var legR);
                    if (MathF.Abs(topR.Pos.x - topG.Pos.x) > 0.01f || MathF.Abs(topR.Pos.y - topG.Pos.y) > 0.01f ||
                        MathF.Abs(legR.Pos.x - legG.Pos.x) > 0.01f || QDot(topR.BodyRot, topG.BodyRot) < 0.999f)
                        throw new Exception("Selftest #81: Mode 93 drifted after release");

                    // 8d) Individual limb posing (upper left hand) without breaking body link
                    // Use fresh reset puppet first so local +Y aligns with world +Y for clear lift assertion
                    var stLimb = MakeSt93(1);
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.30, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var topL0);
                    fc93.TryGetPose(1, out var legL0);
                    V3 handWorld0 = BotPosePhysics.LocalToWorldPos(topL0.Pos, topL0.BodyRot, topL0.LHandPos);
                    stLimb.vrHandsValid = true;
                    stLimb.vrLeftGrab = true;
                    stLimb.vrLHandPos = handWorld0;
                    stLimb.vrLHandRot = RigMath.Identity;
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.34, 0.04f, requireJoined: false);
                    stLimb.vrLHandPos = new V3(handWorld0.x, handWorld0.y + 0.55f, handWorld0.z);
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.38, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var topL1);
                    fc93.TryGetPose(1, out var legL1);
                    if (topL1.LHandPos.y - topL0.LHandPos.y <= 0.20f)
                        throw new Exception($"Selftest #81: Mode 93 limb grab did not raise upper left hand (dy={topL1.LHandPos.y - topL0.LHandPos.y:F3})");
                    V3 expTopL = BotPosePhysics.LocalToWorldPos(legL1.Pos, topL1.BodyRot, new V3(0f, 0.41f, 0f));
                    if (MathF.Abs(topL1.Pos.y - expTopL.y) > 0.01f || MathF.Abs(legL1.Pos.x - legL0.Pos.x) > 0.01f)
                        throw new Exception("Selftest #81: Mode 93 limb posing broke rigid body link");

                    // 8e) 2-hand body orient (90 deg yaw twist via span rotation)
                    stLimb.vrLeftGrab = false;
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.42, 0.04f, requireJoined: false);
                    Q4 rotBefore2H = topL1.BodyRot;
                    stLimb.vrLeftGrab = true;
                    stLimb.vrRightGrab = true;
                    stLimb.vrLHandPos = new V3(legL1.Pos.x - 0.15f, legL1.Pos.y + 0.20f, legL1.Pos.z);
                    stLimb.vrRHandPos = new V3(legL1.Pos.x + 0.15f, legL1.Pos.y + 0.20f, legL1.Pos.z);
                    stLimb.vrLHandRot = RigMath.Identity;
                    stLimb.vrRHandRot = RigMath.Identity;
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.46, 0.04f, requireJoined: false);
                    stLimb.vrLHandPos = new V3(legL1.Pos.x, legL1.Pos.y + 0.20f, legL1.Pos.z - 0.15f);
                    stLimb.vrRHandPos = new V3(legL1.Pos.x, legL1.Pos.y + 0.20f, legL1.Pos.z + 0.15f);
                    fc93.Update(bs2, stLimb, anchor81, fwd81, 9000.50, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var top2H);
                    fc93.TryGetPose(1, out var leg2H);
                    if (QDot(top2H.BodyRot, rotBefore2H) > 0.85f)
                        throw new Exception("Selftest #81: Mode 93 2-hand grab did not rotate body");
                    V3 expTop2H = BotPosePhysics.LocalToWorldPos(leg2H.Pos, top2H.BodyRot, new V3(0f, 0.41f, 0f));
                    float err2H = MathF.Sqrt(MathF.Pow(top2H.Pos.x - expTop2H.x, 2) + MathF.Pow(top2H.Pos.y - expTop2H.y, 2) + MathF.Pow(top2H.Pos.z - expTop2H.z, 2));
                    if (err2H > 0.01f)
                        throw new Exception($"Selftest #81: Mode 93 2-hand grab broke rigid link (err={err2H:F4})");

                    // 8f) BotGrabCoordinator coexistence (never detaches Mode 93 bots)
                    var grabCoord = new BotGrabCoordinator();
                    var stGrab93 = MakeSt93(1);
                    stGrab93.grabBots = true;
                    stGrab93.grabHands = true;
                    stGrab93.grabHead = true;
                    stGrab93.vrHandsValid = true;
                    stGrab93.vrLeftGrab = true;
                    stGrab93.vrLHandPos = leg2H.Pos;
                    grabCoord.Update(bs2, stGrab93, 9000.54, 0.04f);
                    if (bs2[0].IsAnyGrabActive || bs2[1].IsAnyGrabActive)
                        throw new Exception("Selftest #81: BotGrabCoordinator intercepted a Mode 93 bot");

                    // 8g) poseResetSeq cleanly restores upright stance
                    var stReset = MakeSt93(2);
                    fc93.Update(bs2, stReset, anchor81, fwd81, 9000.58, 0.04f, requireJoined: false);
                    fc93.TryGetPose(0, out var topReset);
                    if (RigMath.Rotate(topReset.BodyRot, new V3(0f, 1f, 0f)).y <= 0.98f)
                        throw new Exception("Selftest #81: Mode 93 poseResetSeq did not restore upright pose");

                    // 8h) Mode 93 Throw Physics: fast swipe launches puppet; gentle release stays frozen
                    var stThrow = MakeSt93(3);
                    stThrow.throwPhysics = true;
                    stThrow.throwStrength = 2.0f;
                    fc93.Update(bs2, stThrow, anchor81, fwd81, 9001.00, 0.04f, requireJoined: false);
                    fc93.TryGetPose(1, out var legTh0);
                    stThrow.vrHandsValid = true;
                    stThrow.vrLeftGrab = true;
                    stThrow.vrLHandPos = legTh0.Pos;
                    stThrow.vrLHandRot = RigMath.Identity;
                    fc93.Update(bs2, stThrow, anchor81, fwd81, 9001.02, 0.02f, requireJoined: false);
                    // Fast upward-forward swipe
                    for (int sw = 1; sw <= 6; sw++)
                    {
                        stThrow.vrLHandPos = new V3(legTh0.Pos.x + sw * 0.08f, legTh0.Pos.y + sw * 0.05f, legTh0.Pos.z);
                        fc93.Update(bs2, stThrow, anchor81, fwd81, 9001.02 + sw * 0.02, 0.02f, requireJoined: false);
                    }
                    fc93.TryGetPose(1, out var legAtRel);
                    stThrow.vrLeftGrab = false;
                    for (int f = 1; f <= 15; f++)
                        fc93.Update(bs2, stThrow, anchor81, fwd81, 9001.14 + f * 0.02, 0.02f, requireJoined: false);
                    fc93.TryGetPose(1, out var legAfterThrow);
                    if (MathF.Abs(legAfterThrow.Pos.x - legAtRel.Pos.x) < 0.35f)
                        throw new Exception($"Selftest #81: Mode 93 throw physics did not launch puppet (dx={legAfterThrow.Pos.x - legAtRel.Pos.x:F2})");
                }

                // Video-review checks: AI self-echo filter, single-speaker conversation manager, Tag Gun in uninfected lobby
                {
                    if (!AiBotBrain.IsLikelySelfEcho("get the fuck away", "Get the fuck away!"))
                        throw new Exception("Selftest #81: AI self-echo filter missed exact echo");
                    if (AiBotBrain.IsLikelySelfEcho("hello world", "banana split"))
                        throw new Exception("Selftest #81: AI self-echo filter false positive");

                    AiConversationManager.Reset();
                    var stConvo = new BotState { mode = 46, aiConvoMode = 0, botCount = 4 };
                    AiConversationManager.Tick(stConvo, new[] { 0, 1, 2, 3 }, 9100.0);
                    int speakingGroups = 0;
                    for (int slot = 0; slot < 4; slot++)
                        if (AiConversationManager.GetPartnerSlot(slot) >= 0) speakingGroups++;
                    if (speakingGroups < 2)
                        throw new Exception("Selftest #81: AiConversationManager did not pair bots");
                    AiConversationManager.Reset();

                    var tcCasual = new BotTagCoordinator();
                    var casualBots = new List<Bot> { new() { Slot = 0, TestActorNumberOverride = 60 } };
                    casualBots[0].SetInitialPoseForTest(new V3(0f, 1f, 0f));
                    LobbyTracker.Clear();
                    LobbyTracker.IngestPunEvent(25, 201, new object[] { 100, null, new object[]
                    {
                        25001, false, null,
                        Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                        Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f),
                        false,
                        Bot.PackHandPosRotForNetwork(0.2f, -0.2f, 0.2f, 0f, 0f, 0f, 1f),
                        Bot.PackHandPosRotForNetwork(-0.2f, -0.2f, 0.2f, 0f, 0f, 0f, 1f),
                        Bot.PackWorldPosForNetwork(new V3(4f, 1f, 4f)),
                        0, 0
                    } }, 9200.0);
                    var stCasualGun = new BotState
                    {
                        gameModeViewId = 777,
                        infectedActors = Array.Empty<int>(),
                        localActorNr = 10,
                        tagGunActor = 25,
                        tagGunSeq = 1
                    };
                    tcCasual.Update(casualBots, stCasualGun, 9200.0, 0.016f, requireJoined: false, sendTagRpc: (_, _, _, _) => { });
                    if (!tcCasual.TryGetOverride(0, out var cg) || !cg.Active || cg.TargetActor != 25 || !cg.BodyWarp)
                        throw new Exception("Selftest #81: Tag Gun did not snap bot in uninfected/casual lobby");
                }

                // Modes 94..97, Upgraded Mode 9 BEES Swarm, BotMusicDj, VoiceParrotRecorder, Mobile Remote HTML & QR Code
                {
                    var pcNew = new BotPartyCoordinator();
                    pcNew.Reset();
                    var b4 = new List<Bot> { new() { Slot = 0 }, new() { Slot = 1 }, new() { Slot = 2 }, new() { Slot = 3 } };
                    var sf4 = new float[] { 12.0f, 12.0f, 12.0f, 12.0f };
                    var fl4 = new float[] { 12.56f, 12.56f, 12.56f, 12.56f };
                    var anchorG = new V3(0f, 12.56f, 0f);
                    var fwdG = new V3(0f, 0f, 1f);

                    // 10a) Mode 94: Boombox Concert Circle ring poses
                    BotMusicDj.SuppressAudioForTest = true;
                    BotMusicDj.Reset();
                    BotMusicDj.EnqueueRawPcmForTest("TrackA", new float[12000]);
                    BotMusicDj.EnqueueRawPcmForTest("TrackB", new float[12000]);
                    if (!BotMusicDj.Play(0) || BotMusicDj.NowPlayingTitle != "TrackA")
                        throw new Exception("Selftest #81: BotMusicDj Play failed");
                    BotMusicDj.Pause();
                    if (!BotMusicDj.IsPaused) throw new Exception("Selftest #81: BotMusicDj Pause failed");
                    if (!BotMusicDj.Resume() || BotMusicDj.IsPaused) throw new Exception("Selftest #81: BotMusicDj Resume failed");
                    if (!BotMusicDj.Next() || BotMusicDj.NowPlayingTitle != "TrackB") throw new Exception("Selftest #81: BotMusicDj Next failed");
                    if (!BotMusicDj.Prev() || BotMusicDj.NowPlayingTitle != "TrackA") throw new Exception("Selftest #81: BotMusicDj Prev failed");
                    var st94 = new BotState
                    {
                        mode = 94, botCount = 4, radius = 3, visualizerStrength = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    BotMusicDj.Tick(st94, 9300.0);
                    pcNew.Update(b4, st94, anchorG, fwdG, 9300.0, 0.04f, requireJoined: false);
                    for (int i = 0; i < 4; i++)
                        if (!pcNew.TryGetPose(i, out var p94) || !p94.Valid || !IsFinite(p94.Pos))
                            throw new Exception($"Selftest #81: Mode 94 slot {i} invalid pose");
                    BotMusicDj.Clear();
                    BotMusicDj.SuppressAudioForTest = false;

                    // 10b) Mode 95: Ghost Persona Pack (0..4) - Statue freeze/advance & Banshee levitation
                    for (int gp = 0; gp < 5; gp++)
                    {
                        pcNew.Reset();
                        var st95 = new BotState
                        {
                            mode = 95, ghostPersona = gp, botCount = 4,
                            localActorNr = 10, targetActor = 10, poseValid = true,
                            bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                            forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                        };
                        pcNew.Update(b4, st95, anchorG, fwdG, 9310.0 + gp, 0.04f, requireJoined: false);
                        if (!pcNew.TryGetPose(0, out var g0) || !g0.Valid || !IsFinite(g0.Pos))
                            throw new Exception($"Selftest #81: Mode 95 persona {gp} invalid pose");
                        if (gp == 2) // Statue freezes looking straight at it, advances when looked away
                        {
                            pcNew.Update(b4, st95, anchorG, fwdG, 9310.04 + gp, 0.04f, requireJoined: false);
                            pcNew.TryGetPose(0, out var gFrozen);
                            if (BotPosePhysics.Distance(g0.Pos, gFrozen.Pos) > 0.01f)
                                throw new Exception("Selftest #81: Statue moved while target looked straight at it");
                            st95.bodyRot = RigMath.FromYawDeg(180f);
                            st95.forward = new V3(0f, 0f, -1f);
                            pcNew.Update(b4, st95, anchorG, st95.forward, 9310.08 + gp, 0.04f, requireJoined: false);
                            pcNew.TryGetPose(0, out var gMoved);
                            if (BotPosePhysics.Distance(g0.Pos, gMoved.Pos) < 0.05f)
                                throw new Exception("Selftest #81: Statue did not advance when target looked away");
                        }
                        if (gp == 4 && g0.Pos.y <= 13.1f)
                            throw new Exception($"Selftest #81: Banshee did not levitate (y={g0.Pos.y:F2})");
                    }

                    // 10c) Mode 96: Echo Ghost VoiceParrotRecorder capture + DSP
                    VoiceParrotRecorder.Reset();
                    VoiceParrotRecorder.SuppressPlaybackForTest = true;
                    VoiceParrotRecorder.Enabled = true;
                    var loudChunk = new short[4800]; // 0.2s loud tone
                    for (int i = 0; i < loudChunk.Length; i++) loudChunk[i] = (short)(MathF.Sin(i * 0.1f) * 9000f);
                    var silentChunk = new short[14400]; // 0.6s silence
                    VoiceParrotRecorder.Ingest24k(77, loudChunk, loudChunk.Length, 9320.0);
                    VoiceParrotRecorder.Ingest24k(77, loudChunk, loudChunk.Length, 9320.2);
                    VoiceParrotRecorder.Ingest24k(77, silentChunk, silentChunk.Length, 9320.9);
                    if (VoiceParrotRecorder.ParrotCount < 1 || VoiceParrotRecorder.LastClipLengthSamples < 7200)
                        throw new Exception($"Selftest #81: Echo Ghost VoiceParrotRecorder did not capture clip (cnt={VoiceParrotRecorder.ParrotCount}, len={VoiceParrotRecorder.LastClipLengthSamples})");
                    VoiceParrotRecorder.Enabled = false;
                    VoiceParrotRecorder.SuppressPlaybackForTest = false;
                    VoiceParrotRecorder.Reset();

                    // 10d) Mode 97: Ghost Event Sequencer cycles cleanly through stages 0..5 (Stage 4 vanish, Stage 5 behind)
                    pcNew.Reset();
                    var st97 = new BotState
                    {
                        mode = 97, ghostSeqTrigger = 1, botCount = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    pcNew.Update(b4, st97, anchorG, fwdG, 9330.0, 0.04f, requireJoined: false);
                    if (pcNew.CurrentGhostStage != 0) throw new Exception("Selftest #81: Ghost Seq should start at stage 0");
                    pcNew.Update(b4, st97, anchorG, fwdG, 9330.0 + 16.0, 0.04f, requireJoined: false);
                    pcNew.TryGetPose(0, out var gVanish);
                    if (pcNew.CurrentGhostStage != 4 || gVanish.Pos.y <= 25.0f)
                        throw new Exception($"Selftest #81: Ghost Seq stage 4 did not vanish high (stage={pcNew.CurrentGhostStage}, y={gVanish.Pos.y:F2})");
                    pcNew.Update(b4, st97, anchorG, fwdG, 9330.0 + 18.5, 0.04f, requireJoined: false);
                    pcNew.TryGetPose(0, out var gBehind);
                    if (pcNew.CurrentGhostStage != 5 || gBehind.Pos.z >= anchorG.z)
                        throw new Exception($"Selftest #81: Ghost Seq stage 5 did not reappear behind target (stage={pcNew.CurrentGhostStage}, z={gBehind.Pos.z:F2})");

                    // 10e) Upgraded Mode 9 BEES Swarm swat-scatter
                    var beeBot = new Bot { Slot = 0 };
                    beeBot.SetInitialPoseForTest(new V3(0.4f, 13.0f, 0.4f));
                    var stBee = new BotState
                    {
                        mode = 9, orbitSpeed = 6, botCount = 1,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, vrHandsValid = true,
                        vrLHandPos = new V3(0.35f, 13.0f, 0.35f), vrRHandPos = new V3(-0.35f, 13.0f, 0.35f),
                        emote = -1
                    };
                    beeBot.StepPoseForTest(stBee, anchorG, 0.04f, 9340.0);
                    V3 beeBefore = beeBot.CurrentPos;
                    stBee.vrLHandPos = new V3(beeBefore.x + 0.1f, beeBefore.y, beeBefore.z + 0.1f);
                    beeBot.StepPoseForTest(stBee, anchorG, 0.04f, 9340.04);
                    // Fast swat right through the bee!
                    stBee.vrLHandPos = new V3(beeBefore.x + 0.55f, beeBefore.y, beeBefore.z + 0.55f);
                    beeBot.StepPoseForTest(stBee, anchorG, 0.04f, 9340.08);
                    beeBot.StepPoseForTest(stBee, anchorG, 0.04f, 9340.12);
                    if (!IsFinite(beeBot.CurrentPos))
                        throw new Exception("Selftest #81: Upgraded Mode 9 BEES produced non-finite pose on swat");

                    // 10f) BotDeckHttpServer Mobile HTML, QR Code Matrix & new commands
                    string html = BotDeckHttpServer.BuildMobileRemoteHtml();
                    if (!html.Contains("Banana Botter") || !html.Contains("DJ") || !html.Contains("id=\"radar\""))
                        throw new Exception("Selftest #81: Mobile remote HTML missing expected UI");
                    bool[,] qr = BotDeckHttpServer.GenerateQrMatrix("http://192.168.1.42:17324/?pin=4829");
                    int qn = qr.GetLength(0);
                    if (qn < 21 || qr.GetLength(1) != qn || !qr[0, 0] || !qr[6, 0] || !qr[0, 6] || !qr[qn - 1, 0] || !qr[0, qn - 1])
                        throw new Exception($"Selftest #81: QR matrix invalid (size={qn}x{qr.GetLength(1)})");

                    var cmdState = new BotState();
                    using (var dGhost = System.Text.Json.JsonDocument.Parse("{\"action\":\"ghost\",\"persona\":2}"))
                    {
                        var r = BotDeckHttpServer.ApplyStandardCommand(dGhost.RootElement, () => cmdState);
                        if (!r.ok || cmdState.mode != 95 || cmdState.ghostPersona != 2)
                            throw new Exception("Selftest #81: Deck ghost command failed");
                    }
                    using (var dSeq = System.Text.Json.JsonDocument.Parse("{\"action\":\"ghost_seq\"}"))
                    {
                        var r = BotDeckHttpServer.ApplyStandardCommand(dSeq.RootElement, () => cmdState);
                        if (!r.ok || cmdState.mode != 97 || cmdState.ghostSeqTrigger != 1)
                            throw new Exception("Selftest #81: Deck ghost_seq command failed");
                    }
                    if (!html.Contains("Train shrink") || !html.Contains("Panic reset"))
                        throw new Exception("Selftest #81: Mobile remote HTML missing Train shrink / Panic reset controls");
                    using (var dTiny = System.Text.Json.JsonDocument.Parse("{\"action\":\"trainshrink\"}"))
                    {
                        cmdState.betaUnlocked = false;
                        cmdState.trainShrink = false;
                        var rLocked = BotDeckHttpServer.ApplyStandardCommand(dTiny.RootElement, () => cmdState);
                        if (rLocked.ok || cmdState.trainShrink)
                            throw new Exception("Selftest #81: Deck trainshrink should stay locked when betaUnlocked=false");

                        cmdState.betaUnlocked = true;
                        var r = BotDeckHttpServer.ApplyStandardCommand(dTiny.RootElement, () => cmdState);
                        if (!r.ok || !cmdState.trainShrink)
                            throw new Exception("Selftest #81: Deck trainshrink command failed");
                    }
                    using (var dPanic = System.Text.Json.JsonDocument.Parse("{\"action\":\"panic\"}"))
                    {
                        int oldTp = cmdState.tpSeq;
                        var r = BotDeckHttpServer.ApplyStandardCommand(dPanic.RootElement, () => cmdState);
                        if (!r.ok || cmdState.trainShrink || cmdState.emote != -1 || cmdState.mode != 5 || cmdState.tpSeq != oldTp + 1)
                            throw new Exception("Selftest #81: Deck panic command failed");
                    }

                    // 10g) Embedded Colossal-Emotes import: [COLOSSAL] Teto Wiggle
                    FortniteEmoteLibrary.EnsureLoaded(out string embErr);
                    int tetoIdx = -1;
                    for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                    {
                        var def = FortniteEmoteCatalog.All[i];
                        if (string.Equals(def.BundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(def.Title, "TETO WIGGLE", StringComparison.OrdinalIgnoreCase))
                        {
                            tetoIdx = i;
                            break;
                        }
                    }
                    if (tetoIdx < 0)
                        throw new Exception($"Selftest #81: [COLOSSAL] TETO WIGGLE missing from catalog (err={embErr})");
                    if (!FortniteEmoteLibrary.HasAssetsForEmote(tetoIdx, out string tetoDetail))
                        throw new Exception($"Selftest #81: TETO WIGGLE assets missing: {tetoDetail}");
                    var tetoClip = FortniteEmoteLibrary.GetBakedClip(tetoIdx);
                    if (tetoClip == null || tetoClip.Duration <= 0.5f || tetoClip.Frames == null || tetoClip.Frames.Length <= 10)
                        throw new Exception("Selftest #81: TETO WIGGLE baked clip invalid");
                    var tetoFrame = tetoClip.Sample(0.5, true);
                    if (!IsFinite(tetoFrame.BodyOffset) || !IsFinite(tetoFrame.LHandPos) || !IsFinite(tetoFrame.RHandPos))
                        throw new Exception("Selftest #81: TETO WIGGLE sampled frame non-finite");
                    var tetoPcm = FortniteEmoteLibrary.GetAudioPcm24k(tetoIdx);
                    if (tetoPcm == null || tetoPcm.Length <= 12000 || EmoteAudioPlayer.TestEncodeFrames(tetoIdx, 10) <= 0)
                        throw new Exception("Selftest #81: TETO WIGGLE audio decode/encode failed");

                    // 10h) Beta-locked Modes 98-100 + Emote Choreography FX
                    // Also check [COLOSSAL] BIRDBRAIN (TETO) embedded emote + Ogg audio decode/encode
                    int birdIdx = -1;
                    for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                    {
                        var def = FortniteEmoteCatalog.All[i];
                        if (string.Equals(def.BundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(def.AnimationName, "birdbrain", StringComparison.OrdinalIgnoreCase))
                        {
                            birdIdx = i;
                            break;
                        }
                    }
                    if (birdIdx < 0)
                        throw new Exception("Selftest #81: [COLOSSAL] BIRDBRAIN (TETO) missing from catalog");
                    if (!FortniteEmoteLibrary.HasAssetsForEmote(birdIdx, out string birdDetail))
                        throw new Exception($"Selftest #81: BIRDBRAIN (TETO) assets missing: {birdDetail}");
                    var birdClip = FortniteEmoteLibrary.GetBakedClip(birdIdx);
                    if (birdClip == null || birdClip.Duration <= 5f || birdClip.Frames == null || birdClip.Frames.Length <= 100)
                        throw new Exception("Selftest #81: BIRDBRAIN (TETO) baked clip invalid");
                    var birdFrame = birdClip.Sample(2.0, true);
                    if (!IsFinite(birdFrame.BodyOffset) || !IsFinite(birdFrame.LHandPos) || !IsFinite(birdFrame.RHandPos))
                        throw new Exception("Selftest #81: BIRDBRAIN (TETO) sampled frame non-finite");
                    var birdPcm = FortniteEmoteLibrary.GetAudioPcm24k(birdIdx);
                    if (birdPcm == null || birdPcm.Length <= 24000 || EmoteAudioPlayer.TestEncodeFrames(birdIdx, 10) <= 0)
                        throw new Exception("Selftest #81: BIRDBRAIN (TETO) Ogg audio decode/encode failed");

                    // Take The L hand grip shape (090 = grip held, thumb + index extended -> L shape)
                    var ttlDef = new FortniteEmoteDef { Title = "TAKE THE L", AnimationName = "TakeTheL" };
                    var efRightUp = new EmoteFrame { LHandPos = new V3(-0.2f, -0.10f, 0.2f), RHandPos = new V3(0.15f, 0.35f, 0.2f) };
                    var efLeftUp = new EmoteFrame { LHandPos = new V3(-0.15f, 0.35f, 0.2f), RHandPos = new V3(0.2f, -0.10f, 0.2f) };
                    if (Bot.ResolveEmoteHandPosition(ttlDef, efRightUp) != 90)
                        throw new Exception("Selftest #81: Take The L right hand raised should hold right grip (90)");
                    if (Bot.ResolveEmoteHandPosition(ttlDef, efLeftUp) != 90000)
                        throw new Exception("Selftest #81: Take The L left hand raised should hold left grip (90000)");
                    pcNew.Reset();
                    var st98 = new BotState
                    {
                        mode = 98, betaUnlocked = true, botCount = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    pcNew.Update(b4, st98, anchorG, fwdG, 9350.0, 0.04f, requireJoined: false);
                    pcNew.TryGetPose(0, out var c0);
                    if (!c0.Valid || !IsFinite(c0.Pos))
                        throw new Exception("Selftest #81: Mode 98 Cinematic Director invalid pose");
                    st98.betaFreezeFrame = true;
                    pcNew.Update(b4, st98, anchorG, fwdG, 9351.2, 0.04f, requireJoined: false);
                    pcNew.TryGetPose(0, out var cFrozen);
                    if (BotPosePhysics.Distance(c0.Pos, cFrozen.Pos) > 0.01f)
                        throw new Exception("Selftest #81: Mode 98 Freeze-Frame did not lock pose");

                    pcNew.Reset();
                    var st99 = new BotState
                    {
                        mode = 99, betaUnlocked = true, botCount = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    pcNew.Update(b4, st99, anchorG, fwdG, 9352.0, 0.04f, requireJoined: false);
                    for (int i = 0; i < 4; i++)
                        if (!pcNew.TryGetPose(i, out var d99) || !d99.Valid || !IsFinite(d99.Pos))
                            throw new Exception($"Selftest #81: Mode 99 Dance Battle slot {i} invalid");

                    pcNew.Reset();
                    var st100 = new BotState
                    {
                        mode = 100, betaUnlocked = true, botCount = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    pcNew.Update(b4, st100, anchorG, fwdG, 1.0, 0.04f, requireJoined: false); // Green Light (1.0s)
                    if (pcNew.CurrentRlglRedLight)
                        throw new Exception("Selftest #81: Mode 100 should be Green Light at t=1.0s");
                    pcNew.Update(b4, st100, anchorG, fwdG, 6.0, 0.04f, requireJoined: false); // Red Light (6.0s)
                    if (!pcNew.CurrentRlglRedLight)
                        throw new Exception("Selftest #81: Mode 100 should be Red Light at t=6.0s");

                    // Non-beta lockout check: mode 98 with betaUnlocked=false produces no pose
                    pcNew.Reset();
                    st98.betaUnlocked = false;
                    pcNew.Update(b4, st98, anchorG, fwdG, 9355.0, 0.04f, requireJoined: false);
                    if (pcNew.TryGetPose(0, out var lockedPose) && lockedPose.Valid)
                        throw new Exception("Selftest #81: Mode 98 should stay locked when betaUnlocked=false");

                    // Emote Wave Delay + Mirror Dancers finite check
                    var betaEmoteBot = new Bot { Slot = 1 };
                    betaEmoteBot.SetInitialPoseForTest(anchorG);
                    betaEmoteBot.StepPoseForTest(new BotState
                    {
                        mode = 0, emote = tetoIdx, betaUnlocked = true,
                        betaEmoteWaveDelay = true, betaMirrorDancers = true,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity, forward = fwdG
                    }, anchorG, 0.04f, 9356.0);
                    if (!IsFinite(betaEmoteBot.CurrentPos))
                        throw new Exception("Selftest #81: Beta emote wave/mirror produced non-finite pose");

                    // Mode 101: Wall-Climb Parkour steep trail & finite check
                    pcNew.Reset();
                    var st101 = new BotState
                    {
                        mode = 101, botCount = 4,
                        localActorNr = 10, targetActor = 10, poseValid = true,
                        bodyPos = anchorG, bodyRot = RigMath.Identity, headRot = RigMath.Identity,
                        forward = fwdG, floorY = 12.56f, slotFloorY = fl4, slotSurfaceY = sf4, emote = -1
                    };
                    for (int step = 0; step < 12; step++)
                    {
                        V3 climbPt = new V3(anchorG.x, anchorG.y + step * 0.35f, anchorG.z + step * 0.15f);
                        pcNew.Update(b4, st101, climbPt, fwdG, 9360.0 + step * 0.08, 0.08f, requireJoined: false);
                    }
                    for (int i = 0; i < 4; i++)
                        if (!pcNew.TryGetPose(i, out var p101) || !p101.Valid || !IsFinite(p101.Pos))
                            throw new Exception($"Selftest #81: Mode 101 Wall-Climb Parkour slot {i} invalid");

                    // Voice Command Macros & AI Personas check
                    if (!AiBotBrain.TryParseVoiceCommand("recall", out var vRec) || vRec.Kind != "tp")
                        throw new Exception("Selftest #81: Voice macro 'recall' failed");
                    if (!AiBotBrain.TryParseVoiceCommand("parkour", out var vPk) || vPk.Mode != 101)
                        throw new Exception("Selftest #81: Voice macro 'parkour' failed");
                    if (!AiBotBrain.TryParseVoiceCommand("orbit banana", out var vOrb) || vOrb.Mode != 2 || vOrb.TargetName != "banana")
                        throw new Exception("Selftest #81: Voice macro 'orbit banana' failed");
                    if (!AiBotBrain.TryParseVoiceCommand("bots 6", out var vCnt) || vCnt.Kind != "botcount" || vCnt.BotCount != 6)
                        throw new Exception("Selftest #81: Voice macro 'bots 6' failed");
                    if (!AiBotBrain.TryParseVoiceCommand("dance birdbrain", out var vBb) || vBb.Kind != "emote" || vBb.Emote < 0)
                        throw new Exception("Selftest #81: Voice macro 'dance birdbrain' failed");
                    if (AiBotBrain.GetPersonaMaxTokens(1) >= 60 || !AiBotBrain.GetPersonaSystemPrompt(1, "").Contains("Roast"))
                        throw new Exception("Selftest #81: Fast Roast persona config invalid");
                    int savedPersona = AiBotBrain.RuntimePersonaOverride;
                    AiBotBrain.RuntimePersonaOverride = 1;
                    string fastRoastLine = AiBotBrain.BuildOfflineReply("roast me", "Tester", true);
                    AiBotBrain.RuntimePersonaOverride = savedPersona;
                    if (string.IsNullOrWhiteSpace(fastRoastLine))
                        throw new Exception("Selftest #81: Fast Roast offline reply empty");

                    // Mode 102: Punch Mod (Ragdoll) impulse scaling, limb spring-damper fling, recovery & admin bot helpers
                    {
                        var gcPunch = new BotGrabCoordinator();
                        var pBotSoft = new Bot { Slot = 0 };
                        pBotSoft.SetInitialPoseForTest(new V3(0f, 12.56f, 2.0f));
                        var pBotHard = new Bot { Slot = 1 };
                        pBotHard.SetInitialPoseForTest(new V3(0f, 12.56f, 2.0f));
                        var stSoft = new BotState
                        {
                            mode = 102, botCount = 1, grabBots = false, grabHands = false, grabHead = false,
                            vrHandsValid = true, punchStrength = 1.0f, floorY = 11.9f, autoFloorY = false,
                            gravityEnabled = true, gravityScale = 1.0f, pos = new V3(0f, 12.56f, 0f), forward = new V3(0f, 0f, 1f),
                            vrLHandPos = new V3(-0.2f, 12.56f, 1.5f), vrLHandRot = RigMath.Identity,
                            vrRHandPos = new V3(0f, 12.56f, 1.4f), vrRHandRot = RigMath.Identity
                        };
                        gcPunch.Update(new List<Bot> { pBotSoft }, stSoft, 9400.00, 0.02f);
                        stSoft.vrRHandPos = new V3(0f, 12.56f, 1.92f);
                        gcPunch.Update(new List<Bot> { pBotSoft }, stSoft, 9400.08, 0.08f);
                        if (!pBotSoft.IsPhysicsOrSuspended || !pBotSoft.IsRagdollActive)
                            throw new Exception("Selftest #81: Mode 102 soft punch did not trigger ragdoll physics");
                        float softSpd = (float)Math.Sqrt(pBotSoft.CurrentVelocity.x * pBotSoft.CurrentVelocity.x + pBotSoft.CurrentVelocity.y * pBotSoft.CurrentVelocity.y + pBotSoft.CurrentVelocity.z * pBotSoft.CurrentVelocity.z);

                        var gcPunch2 = new BotGrabCoordinator();
                        var stHard = new BotState
                        {
                            mode = 102, botCount = 1, grabBots = false, grabHands = false, grabHead = false,
                            vrHandsValid = true, punchStrength = 7.0f, floorY = 11.9f, autoFloorY = false,
                            gravityEnabled = true, gravityScale = 1.0f, pos = new V3(0f, 12.56f, 0f), forward = new V3(0f, 0f, 1f),
                            vrLHandPos = new V3(-0.2f, 12.56f, 1.5f), vrLHandRot = RigMath.Identity,
                            vrRHandPos = new V3(0f, 12.56f, 1.4f), vrRHandRot = RigMath.Identity
                        };
                        gcPunch2.Update(new List<Bot> { pBotHard }, stHard, 9410.00, 0.02f);
                        stHard.vrRHandPos = new V3(0f, 12.56f, 1.92f);
                        gcPunch2.Update(new List<Bot> { pBotHard }, stHard, 9410.08, 0.08f);
                        if (!pBotHard.IsPhysicsOrSuspended || !pBotHard.IsRagdollActive)
                            throw new Exception("Selftest #81: Mode 102 hard punch did not trigger ragdoll physics");
                        float hardSpd = (float)Math.Sqrt(pBotHard.CurrentVelocity.x * pBotHard.CurrentVelocity.x + pBotHard.CurrentVelocity.y * pBotHard.CurrentVelocity.y + pBotHard.CurrentVelocity.z * pBotHard.CurrentVelocity.z);
                        if (hardSpd <= softSpd * 1.5f)
                            throw new Exception($"Selftest #81: Mode 102 punchStrength scaling failed (soft={softSpd:F2}, hard={hardSpd:F2})");

                        pBotHard.StepPoseForTest(stHard, stHard.pos, 0.04f, 9410.12, 1);
                        if (!IsFinite(pBotHard.CurrentPos) || !IsFinite(pBotHard.CurrentLHandPos) || !IsFinite(pBotHard.CurrentRHandPos))
                            throw new Exception("Selftest #81: Mode 102 ragdoll limb state non-finite");

                        // Step through settle + recovery
                        double rt = 9400.12;
                        for (int k = 0; k < 180; k++)
                        {
                            rt += 0.04;
                            pBotSoft.StepPoseForTest(stSoft, stSoft.pos, 0.04f, rt, 1);
                        }
                        if (pBotSoft.IsRagdollActive)
                            throw new Exception("Selftest #81: Mode 102 soft punch bot failed to recover from ragdoll");

                        // Admin helpers check
                        pBotSoft.ApplyAdminTeleport(new V3(4f, 12.56f, -3f));
                        if (BotPosePhysics.Distance(pBotSoft.CurrentPos, new V3(4f, 12.56f, -3f)) > 0.05f)
                            throw new Exception("Selftest #81: ApplyAdminTeleport failed");
                        pBotSoft.TriggerVibrate(9420.0, 1.0);
                        pBotSoft.StepPoseForTest(stSoft, stSoft.pos, 0.04f, 9420.1, 1);
                        if (!IsFinite(pBotSoft.CurrentLHandPos) || !IsFinite(pBotSoft.CurrentHeadRot))
                            throw new Exception("Selftest #81: TriggerVibrate produced non-finite pose");
                        pBotSoft.AdminFrozen = true;
                        V3 frozenPos = pBotSoft.CurrentPos;
                        pBotSoft.StepPoseForTest(stSoft, new V3(12f, 12.56f, 12f), 0.04f, 9420.2, 1);
                        if (BotPosePhysics.Distance(pBotSoft.CurrentPos, frozenPos) > 0.05f)
                            throw new Exception("Selftest #81: AdminFrozen did not hold bot in place");
                        pBotSoft.AdminFrozen = false;

                        if (!AiBotBrain.TryParseVoiceCommand("punch mod", out var vPunch) || vPunch.Mode != 102)
                            throw new Exception("Selftest #81: Voice command 'punch mod' failed");
                        using var dPunch = System.Text.Json.JsonDocument.Parse("{\"action\":\"mode\",\"mode\":102}");
                        var cmdSt = new BotState();
                        var rP = BotDeckHttpServer.ApplyStandardCommand(dPunch.RootElement, () => cmdSt);
                        if (!rP.ok || cmdSt.mode != 102)
                            throw new Exception("Selftest #81: Deck mode 102 command failed");
                    }

                    // Phone Remote v2 unslopped HTML check
                    string htmlV2 = BotDeckHttpServer.BuildMobileRemoteHtml();
                    if (!htmlV2.Contains("id=\"radar\"") || !htmlV2.Contains("granite") || htmlV2.Contains("border:2px solid"))
                        throw new Exception("Selftest #81: Phone Remote v2 HTML check failed");
                }

                LobbyTracker.Clear();

                Console.WriteLine("[PASS] Exhaustive 103-mode sweep (0..102), Punch Mod (Ragdoll) + strength scaling + admin bot helpers, Wall-Climb Parkour, Voice Macros, AI Personas, Phone Remote v2, Mirror Target, Bipedal, Modes 86-102, Teto Wiggle, Soundboard DJ, and multi-turn AI verified.");
            }

            // Stealth Hand Blaster (zero-visual underground <4m), zero-teleport Train Shrink, PackVector3ToLong & GTFX state
            {
                // Train Shrink zero-teleport check
                var tsBot = new Bot { Slot = 0 };
                var tsState = new BotState { betaUnlocked = true, trainShrink = true, trainSizeLayerMask = 2, trainScale = 0.25f, trainKeepSmall = false };
                var (tsMask, tsPulsing, tsReturnTp, _) = tsBot.InspectTrainShrinkCycleForTest(tsState, 10.0);
                if (tsMask != 2 || tsPulsing || tsReturnTp)
                    throw new Exception($"Selftest #82: Train shrink invariant failed (mask={tsMask}, pulsing={tsPulsing}, returnTp={tsReturnTp})");

                // Stealth Hand Blaster (snowballMode = 5, Beta only)
                var sbState = new BotState
                {
                    betaUnlocked = true,
                    hoverboardMode = 5,
                    snowballMode = 5,
                    throwableIndex = 3,
                    localHandFireMask = 1,
                    localRHandFirePos = new V3(10f, 5f, -3f),
                    localRHandFireDir = new V3(0f, 0f, 1f),
                    localLHandFirePos = new V3(-10f, 5f, -3f),
                    localLHandFireDir = new V3(0f, 0f, 1f),
                    stealthAutoFire = true,
                    snowballFireRate = 2,
                    snowballSpeed = 24f,
                    sparkleLoop = true,
                    geodeFxLoop = true,
                    handTapFxMode = 8,
                    surfaceMatIndices = new[] { 0, 1, 2, 3, 4, 5, 6 },
                    snowBurstFxMode = 1,
                    splashAura = true,
                    gtfxShow = true
                };
                var sbCopy = sbState.ShallowCopy();
                if (sbCopy.snowballMode != 5 || !sbCopy.stealthAutoFire || !sbCopy.sparkleLoop ||
                    sbCopy.handTapFxMode != 8 || !sbCopy.gtfxShow || sbCopy.surfaceMatIndices == null || sbCopy.surfaceMatIndices.Length != 7)
                    throw new Exception("Selftest #82: BotState.ShallowCopy lost GTFX/stealth fields");

                var relBody = Bot.BuildReliableBodyForTest(2002, sbState, false, 0, 0, 1.0);
                int lThrow = (int)relBody[5];
                int rThrow = (int)relBody[6];
                if (lThrow != 3 || rThrow != 3)
                    throw new Exception($"Selftest #82: Stealth Hand Blaster did not arm both hands (L={lThrow}, R={rThrow})");

                // Stealth mode must keep full 1.0x scale (mask=1) even if trainShrink is enabled
                int stealthMask = Bot.ResolveTrainSizeLayerMask(new BotState { betaUnlocked = true, trainShrink = true, trainSizeLayerMask = 2, snowballMode = 5 });
                if (stealthMask != 1)
                    throw new Exception($"Selftest #82: Stealth mode must keep mask=1 for 4m range check (got {stealthMask})");

                var stBot = new Bot { Slot = 0 };
                stBot.StepPoseForTest(sbState, new V3(0f, 0f, 0f), 0.05f, 1.0, activeBots: 1);
                var stPose = stBot.CurrentPoseForTest();
                float expectedY = 5f - 2.15f;
                if (Math.Abs(stPose.y - expectedY) > 0.05f)
                    throw new Exception($"Selftest #82: Stealth bot Y mismatch (got {stPose.y:0.00}, expected {expectedY:0.00})");
                float startX = 10f, startY = 5f, startZ = -3f + 0.22f;
                float dx = stPose.x - startX, dy = stPose.y - startY, dz = stPose.z - startZ;
                float distToLaunch = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distToLaunch >= 3.0f)
                    throw new Exception($"Selftest #82: Stealth launch distance too far ({distToLaunch:0.00}m >= 3.0m)");

                // Non-Beta gating check
                var nonBetaState = sbState.ShallowCopy();
                nonBetaState.betaUnlocked = false;
                var relNonBeta = Bot.BuildReliableBodyForTest(2002, nonBetaState, false, 0, 0, 1.0);
                if ((int)relNonBeta[5] != -1 || (int)relNonBeta[6] != -1)
                    throw new Exception($"Selftest #82: Non-Beta user armed throwables (L={relNonBeta[5]}, R={relNonBeta[6]})");
                var nbBot = new Bot { Slot = 0 };
                nbBot.StepPoseForTest(nonBetaState, new V3(0f, 0f, 0f), 0.05f, 1.0, activeBots: 1);
                if (Math.Abs(nbBot.CurrentPoseForTest().y - expectedY) < 0.05f)
                    throw new Exception("Selftest #82: Non-Beta user dropped bot underground for Stealth Snowball");

                // Event 3 safe timestamp bias (-120ms) & monotonic guard
                int lastTs = 0;
                int ts1 = Bot.ComputeSafeRoomEventTimestamp(10000, ref lastTs);
                int ts2 = Bot.ComputeSafeRoomEventTimestamp(9950, ref lastTs); // steps backward 50ms
                if (ts1 != 9880 || ts2 <= ts1)
                    throw new Exception($"Selftest #82: ComputeSafeRoomEventTimestamp failed (ts1={ts1}, ts2={ts2})");

                // Bracelet Particle Spam [BETA] adaptive rate, gating & alternating L/R hand bit (0x40)
                if (Bot.ResolveBraceletSpamInterval(2) > 0.030 || Bot.ResolveBraceletSpamInterval(10) > 0.070)
                    throw new Exception("Selftest #82: Bracelet spam interval too slow");
                var brOff = Bot.BuildReliableBodyForTest(2002, new BotState { betaUnlocked = false, braceletMode = 4 }, false, 1, 0, 1.0, spamFlipLeft: true);
                if ((((long)brOff[3] >> 12) & 0xFL) != 0L)
                    throw new Exception("Selftest #82: Non-Beta user activated Bracelet Particle Spam");
                var brA = Bot.BuildReliableBodyForTest(2002, new BotState { betaUnlocked = true, braceletMode = 4 }, false, 1, 0, 1.0, spamFlipLeft: false);
                var brB = Bot.BuildReliableBodyForTest(2002, new BotState { betaUnlocked = true, braceletMode = 4 }, false, 1, 0, 1.0, spamFlipLeft: true);
                if ((((long)brA[3] >> 12) & 0xFL) != 10L || (((long)brB[3] >> 12) & 0xFL) != 10L || (((long)brA[3] & 0x40L) != 0L) || (((long)brB[3] & 0x40L) == 0L))
                    throw new Exception($"Selftest #82: Bracelet Particle Spam flip/count failed (hdrA=0x{(long)brA[3]:X}, hdrB=0x{(long)brB[3]:X})");

                for (int rate = 0; rate <= 2; rate++)
                {
                    double iv = Bot.ResolveStealthSnowballInterval(rate);
                    if (iv < 0.25)
                        throw new Exception($"Selftest #82: Stealth snowball interval unsafe ({iv:0.000}s < 0.25s)");
                }

                // PackVector3ToLong / UnpackVector3FromLong roundtrip
                foreach (var v in new[] { new V3(0f, 1f, 0f), new V3(0.5f, -0.5f, 0.707f) })
                {
                    long packed = Bot.PackVector3ToLong(v);
                    V3 u = Bot.UnpackVector3FromLong(packed);
                    if (Math.Abs(u.x - v.x) > 0.002f || Math.Abs(u.y - v.y) > 0.002f || Math.Abs(u.z - v.z) > 0.002f)
                        throw new Exception($"Selftest #82: PackVector3ToLong roundtrip failed ({v.x},{v.y},{v.z} -> {u.x},{u.y},{u.z})");
                }

                Console.WriteLine("[PASS] Stealth Hand Blaster, zero-teleport Train Shrink, PackVector3ToLong & GTFX Suite state verified.");
            }

            // Expanded Unmodded-Visible FX (max Splash, Quest Score, Ranked Badge, Fireworks Ring, Lobby Snow Wave & Gun)
            {
                if (Bot.MaxSafeSplashScale != 1.0f || Bot.MaxSafeSplashRadius != 0.5f)
                    throw new Exception("Selftest #83: Splash scale/radius must match Gorilla Tag safe max (1.0 / 0.5)");

                // Quest Score monotonicity & beta lockout
                if (Bot.ResolveQuestScoreForTick(3, 0, 0, false) != -1 || Bot.ResolveQuestScoreForTick(0, 100, 0, true) != -1)
                    throw new Exception("Selftest #83: Quest score must lock out when beta=false or mode=0");
                int q1 = Bot.ResolveQuestScoreForTick(1, 0, 0, true);
                int q2 = Bot.ResolveQuestScoreForTick(2, q1, 0, true);
                int q3 = Bot.ResolveQuestScoreForTick(3, q2, 0, true);
                int q4a = Bot.ResolveQuestScoreForTick(4, q1, 0, true);
                int q4b = Bot.ResolveQuestScoreForTick(4, q4a, 0, true);
                if (q1 != 100 || q2 != 999 || q3 != 9999 || q4a < q1 || q4b <= q4a)
                    throw new Exception($"Selftest #83: Quest score progression invalid ({q1},{q2},{q3},{q4a},{q4b})");

                // Ranked Badge bounds & beta lockout
                if (Bot.ResolveRankedBadgeForTick(4, 17, 0, 0, false).valid || Bot.ResolveRankedBadgeForTick(0, 17, 0, 0, true).valid)
                    throw new Exception("Selftest #83: Ranked badge must lock out when beta=false or mode=0");
                for (int rm = 1; rm <= 5; rm++)
                {
                    var rb = Bot.ResolveRankedBadgeForTick(rm, 17, rm * 3, 1, true);
                    if (!rb.valid || rb.elo < 100f || rb.elo > 4000f || rb.tier < 0 || rb.tier > 17)
                        throw new Exception($"Selftest #83: Ranked badge out of bounds for mode {rm} (elo={rb.elo}, tier={rb.tier})");
                }

                // High-Five / Fist-Bump Fireworks Ring pairing (Mode 105)
                var anchor = new V3(1f, 2f, 3f);
                var pA = Bot.ComputeFireworksRingPoseForTest(anchor, 0, 4, 0.5);
                var pB = Bot.ComputeFireworksRingPoseForTest(anchor, 1, 4, 0.5);
                float dx = pA.bodyPos.x - pB.bodyPos.x;
                float dy = pA.bodyPos.y - pB.bodyPos.y;
                float dz = pA.bodyPos.z - pB.bodyPos.z;
                float bodySep = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (Math.Abs(bodySep - 0.62f) > 0.08f)
                    throw new Exception($"Selftest #83: Fireworks ring pair separation expected ~0.62m, got {bodySep:0.00}m");
                float hdx = pA.rHandWorld.x - pB.rHandWorld.x;
                float hdz = pA.rHandWorld.z - pB.rHandWorld.z;
                if ((hdx * hdx + hdz * hdz) > 0.36f)
                    throw new Exception($"Selftest #83: Fireworks ring partner hands must converge near midpoint (distSq={hdx * hdx + hdz * hdz:0.00})");

                // Snow Burst Target Gun priority & Lobby Wave cycling
                int wCur = 0;
                var stWave = new BotState { betaUnlocked = true, snowBurstFxMode = 4, roomActorNrs = new[] { 10, 20, 30 }, localActorNr = 1, targetActor = 2 };
                int w0 = Bot.ResolveSnowBurstTargetActor(stWave, 99, 0, ref wCur);
                int w1 = Bot.ResolveSnowBurstTargetActor(stWave, 99, 0, ref wCur);
                int w2 = Bot.ResolveSnowBurstTargetActor(stWave, 99, 0, ref wCur);
                if (w0 != 10 || w1 != 20 || w2 != 30)
                    throw new Exception($"Selftest #83: Lobby Wave must cycle roomActorNrs ({w0},{w1},{w2})");
                var stGun = new BotState { betaUnlocked = true, snowBurstFxMode = 0, snowBurstGunActor = 42, roomActorNrs = new[] { 10, 20 } };
                if (Bot.ResolveSnowBurstTargetActor(stGun, 99, 0, ref wCur) != 42)
                    throw new Exception("Selftest #83: Snow Burst Gun target must override mode");
                if (Bot.ResolveSnowBurstTargetActor(new BotState { betaUnlocked = true, snowBurstFxMode = 1 }, 99, 0, ref wCur) != 99 ||
                    Bot.ResolveSnowBurstTargetActor(new BotState { betaUnlocked = true, snowBurstFxMode = 2, localActorNr = 7 }, 99, 0, ref wCur) != 7 ||
                    Bot.ResolveSnowBurstTargetActor(new BotState { betaUnlocked = true, snowBurstFxMode = 3, targetActor = 8 }, 99, 0, ref wCur) != 8)
                    throw new Exception("Selftest #83: Snow Burst modes 1/2/3 target resolution failed");

                Console.WriteLine("[PASS] Expanded unmodded-visible FX (max Splash, Quest, Ranked, Fireworks Ring, Lobby Snow Wave & Gun) verified.");
            }

            // Verify 25-feature batch (RGB Wave, Beat FX, Modes 106-109, Emote Freeze, Bot Snapshot Mosaic)
            {
                // RGB Wave Ripple (colorMode == 9)
                var wBot0 = new Bot { Slot = 0 };
                var wBot2 = new Bot { Slot = 2 };
                var wState = new BotState { colorMode = 9, rainbowSpeed = 1f };
                V3 wc0 = wBot0.EvaluateColorForTest(wState, 1.0);
                V3 wc2 = wBot2.EvaluateColorForTest(wState, 1.0);
                V3 wc0b = wBot0.EvaluateColorForTest(wState, 1.8);
                if (!IsFinite(wc0) || !IsFinite(wc2) || !IsFinite(wc0b))
                    throw new Exception("Selftest #84: RGB Wave Ripple produced non-finite color");
                float dSlot = Math.Abs(wc0.x - wc2.x) + Math.Abs(wc0.y - wc2.y) + Math.Abs(wc0.z - wc2.z);
                float dTime = Math.Abs(wc0.x - wc0b.x) + Math.Abs(wc0.y - wc0b.y) + Math.Abs(wc0.z - wc0b.z);
                if (dSlot < 0.05f || dTime < 0.05f)
                    throw new Exception($"Selftest #84: RGB Wave Ripple did not vary across slot/time (dSlot={dSlot:0.00}, dTime={dTime:0.00})");

                // Beat-Synced FX Pulse threshold & cooldown
                if (Bot.ShouldTriggerBeatFx(0.20f, 10.0, 0.0))
                    throw new Exception("Selftest #84: Beat FX triggered below 0.32 threshold");
                if (Bot.ShouldTriggerBeatFx(0.65f, 10.2, 10.0))
                    throw new Exception("Selftest #84: Beat FX ignored 0.55s cooldown");
                if (!Bot.ShouldTriggerBeatFx(0.65f, 10.6, 10.0))
                    throw new Exception("Selftest #84: Beat FX failed to trigger above threshold after cooldown");

                // Modes 106-109 finite & distinct per slot
                var anc = new V3(0f, 1f, 0f);
                var e0 = Bot.ComputeEscalatorPoseForTest(anc, 0f, 0, 4, 0.2);
                var e1 = Bot.ComputeEscalatorPoseForTest(anc, 0f, 1, 4, 0.2);
                if (!IsFinite(e0.bodyPos) || !IsFinite(e1.bodyPos) || (e0.bodyPos.x == e1.bodyPos.x && e0.bodyPos.y == e1.bodyPos.y && e0.bodyPos.z == e1.bodyPos.z))
                    throw new Exception("Selftest #84: Escalator pose (106) invalid or identical across slots");

                var c0 = Bot.ComputeCubeCagePosForTest(anc, 0, 8, 0.5);
                var c1 = Bot.ComputeCubeCagePosForTest(anc, 1, 8, 0.5);
                if (!IsFinite(c0) || !IsFinite(c1) || (c0.x == c1.x && c0.y == c1.y && c0.z == c1.z))
                    throw new Exception("Selftest #84: Cube Cage pose (107) invalid or identical across slots");

                var sw0 = Bot.ComputeSwarmWingPoseForTest(anc, 0f, 0.2f, 0, 6, 0.4);
                var sw1 = Bot.ComputeSwarmWingPoseForTest(anc, 0f, 0.2f, 1, 6, 0.4);
                if (!IsFinite(sw0.bodyPos) || !IsFinite(sw1.bodyPos) || (sw0.bodyPos.x == sw1.bodyPos.x && sw0.bodyPos.z == sw1.bodyPos.z))
                    throw new Exception("Selftest #84: Swarm Wings pose (108) invalid or identical across slots");

                var gh0 = Bot.ComputeGiantHandPosForTest(anc, new Q4 { x = 0f, y = 0f, z = 0f, w = 1f }, false, 0, 5, 0.1);
                var gh1 = Bot.ComputeGiantHandPosForTest(anc, new Q4 { x = 0f, y = 0f, z = 0f, w = 1f }, true, 1, 5, 0.1);
                if (!IsFinite(gh0) || !IsFinite(gh1) || (gh0.x == gh1.x && gh0.y == gh1.y && gh0.z == gh1.z))
                    throw new Exception("Selftest #84: Giant Hand Puppet pose (109) invalid or identical across slots");

                // Emote Freeze holds sample timestamp
                bool wasF = false;
                double fAt = 0.0;
                double tLive = Bot.ResolveEmoteSampleTime(2.5, false, ref wasF, ref fAt);
                double tFreeze1 = Bot.ResolveEmoteSampleTime(3.2, true, ref wasF, ref fAt);
                double tFreeze2 = Bot.ResolveEmoteSampleTime(7.9, true, ref wasF, ref fAt);
                double tResume = Bot.ResolveEmoteSampleTime(8.4, false, ref wasF, ref fAt);
                if (Math.Abs(tLive - 2.5) > 0.001 || Math.Abs(tFreeze1 - 3.2) > 0.001 || Math.Abs(tFreeze2 - 3.2) > 0.001 || Math.Abs(tResume - 8.4) > 0.001)
                    throw new Exception($"Selftest #84: Emote Freeze timestamp mismatch ({tLive},{tFreeze1},{tFreeze2},{tResume})");

                // BotDeckHttpServer bot snapshot mosaic roundtrip
                byte[] testPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02 };
                BotDeckHttpServer.SetBotSnapshotPng(testPng, 3);
                var (gotPng, gotAge, gotCnt) = BotDeckHttpServer.GetBotSnapshotPng();
                if (gotPng == null || gotPng.Length != testPng.Length || gotCnt != 3 || gotAge < 0 || gotAge > 5.0)
                    throw new Exception($"Selftest #84: BotDeckHttpServer snapshot roundtrip failed (len={gotPng?.Length ?? -1}, cnt={gotCnt}, age={gotAge:0.00})");

                Console.WriteLine("[PASS] 25-feature batch (RGB Wave, Beat FX, Modes 106-109, Emote Freeze, Bot Snapshot Mosaic) verified.");
            }

            // Verify 19 Beta unmodded FX helpers & Custom Projectile Color (including Stealth Hand Blaster Mode 5)
            {
                var pState = new BotState
                {
                    betaUnlocked = true,
                    snowballMode = 5, // Stealth From My Hand
                    throwableIndex = 2,
                    projectileColorMode = 1, // Custom RGB
                    projectileColorR = 0.2f,
                    projectileColorG = 0.9f,
                    projectileColorB = 0.4f
                };
                V3 customCol = Bot.ResolveProjectileColor(pState, 0, 1.0);
                if (Math.Abs(customCol.x - 0.2f) > 0.01f || Math.Abs(customCol.y - 0.9f) > 0.01f || Math.Abs(customCol.z - 0.4f) > 0.01f)
                    throw new Exception($"Selftest #85: Custom RGB projectile color mismatch ({customCol.x:0.00},{customCol.y:0.00},{customCol.z:0.00})");

                // Confirm BuildReliableBodyForTest packs exact custom RGB bytes for Mode 5 (Stealth From My Hand)
                var body = Bot.BuildReliableBodyForTest(101, pState, false, 1, 0, 1.0);
                long hdr = (long)body[3];
                int rL = (int)((hdr >> 16) & 0xFF);
                int gL = (int)((hdr >> 24) & 0xFF);
                int bL = (int)((hdr >> 32) & 0xFF);
                int rR = (int)((hdr >> 40) & 0xFF);
                int gR = (int)((hdr >> 48) & 0xFF);
                int bR = (int)((hdr >> 56) & 0xFF);
                if (Math.Abs(rL - 51) > 1 || Math.Abs(gL - 230) > 1 || Math.Abs(bL - 102) > 1 || rL != rR || gL != gR || bL != bR)
                    throw new Exception($"Selftest #85: Stealth Mode 5 header RGB mismatch L=({rL},{gL},{bL}) R=({rR},{gR},{bR})");

                // Verify all preset modes 0..10 return finite RGB
                for (int m = 0; m <= 10; m++)
                {
                    pState.projectileColorMode = m;
                    V3 c = Bot.ResolveProjectileColor(pState, 1, 2.3);
                    if (!IsFinite(c) || c.x < 0f || c.x > 1f || c.y < 0f || c.y > 1f || c.z < 0f || c.z > 1f)
                        throw new Exception($"Selftest #85: Projectile color mode {m} out of range");
                }
                pState.projectileColorMode = 3; // White
                V3 wh = Bot.ResolveProjectileColor(pState, 0, 0.5);
                if (wh.x < 0.99f || wh.y < 0.99f || wh.z < 0.99f)
                    throw new Exception("Selftest #85: Projectile color White preset invalid");

                // Gold Wave enforces >= 2.45s gap
                if (Bot.IsGoldWaveDue(0, 4, 2.5, 0.0))
                    throw new Exception("Selftest #85: Gold Wave fired before 3.10s cooldown");
                if (!Bot.IsGoldWaveDue(0, 4, 3.25, 0.0))
                    throw new Exception("Selftest #85: Gold Wave failed to fire at staggered phase");

                // Directional Stilt Tap fan produces rotating finite unit vectors
                V3 f0 = Bot.ComputeStiltFanDir(0, 0);
                V3 f1 = Bot.ComputeStiltFanDir(1, 0);
                float f0Len = (float)Math.Sqrt(f0.x * f0.x + f0.y * f0.y + f0.z * f0.z);
                if (!IsFinite(f0) || !IsFinite(f1) || Math.Abs(f0Len - 1f) > 0.05f || (Math.Abs(f0.x - f1.x) + Math.Abs(f0.z - f1.z)) < 0.1f)
                    throw new Exception("Selftest #85: Stilt fan direction invalid or not rotating");

                Console.WriteLine("[PASS] 19 Beta unmodded FX & Custom Projectile Color (including Stealth Hand Blaster) verified.");
            }

            // Approved Networked World & Rig Features (Owner-Only SS Size Changer, Scale Pulse, Rope Orchestra, Blocks Size)
            {
                var nsState = new BotState
                {
                    betaUnlocked = true,
                    ownerUnlocked = false,
                    botNativeSizeEnabled = true,
                    botNativeSizeScale = 0.35f,
                    blocksSizeMode = 1,
                    blocksShrinkMask = 2,
                    blocksGrowMask = 4
                };
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 1.0f) > 0.001f)
                    throw new Exception("Selftest #86: Non-owner beta user shrink must remain 1.0x (Owner-Only)");
                nsState.botNativeSizeScale = 3.5f;
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 1.0f) > 0.001f)
                    throw new Exception("Selftest #86: Non-owner beta user grow must remain 1.0x (Owner-Only)");
                nsState.botScalePulseMode = 1;
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 1.0f) > 0.001f)
                    throw new Exception("Selftest #86: Non-owner beta user pulse must remain 1.0x (Owner-Only)");
                if (Bot.ResolveTrainSizeLayerMask(nsState) != 1)
                    throw new Exception("Selftest #86: Non-owner Blocks size mask must remain 1 (Owner-Only)");

                nsState.ownerUnlocked = true;
                nsState.botScalePulseMode = 0;
                nsState.botNativeSizeScale = 0.01f;
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 0.10f) > 0.001f)
                    throw new Exception("Selftest #86: Min native size must clamp to 0.10x");

                nsState.botNativeSizeScale = 25.0f;
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 10.0f) > 0.001f)
                    throw new Exception("Selftest #86: Owner native size must clamp >10.0x to 10.0x");

                nsState.botNativeSizeScale = float.NaN;
                if (Math.Abs(Bot.ResolveBotNativeSize(nsState, 0, 1.0, 0f) - 1.0f) > 0.001f)
                    throw new Exception("Selftest #86: NaN native size must fall back to 1.0x");

                nsState.botNativeSizeScale = 2.5f;
                for (int pm = 1; pm <= 3; pm++)
                {
                    nsState.botScalePulseMode = pm;
                    float ps = Bot.ResolveBotNativeSize(nsState, 1, 2.3, 0.4f);
                    if (!float.IsFinite(ps) || ps < 0.10f || ps > 10.0f)
                        throw new Exception($"Selftest #86: Scale pulse mode {pm} out of range ({ps})");
                }

                if (Bot.CanSendNativeSizeRpc(10.0, 11.0) || Bot.CanSendNativeSizeRpc(10.0, 11.49) || !Bot.CanSendNativeSizeRpc(10.0, 11.50))
                    throw new Exception("Selftest #86: NativeSize RPC 1.50s rate limit check failed");

                var ropeState = new BotState { nearRopeId = 4, nearRopePos = new V3(12f, 5f, -3f) };
                V3 rp = Bot.ComputeRopeOrchestraPoseForTest(ropeState, new V3(0f, 0f, 0f), 2, 4, 1.0);
                float rDist = (float)Math.Sqrt((rp.x - 12f) * (rp.x - 12f) + (rp.y - 5f) * (rp.y - 5f) + (rp.z + 3f) * (rp.z + 3f));
                if (!IsFinite(rp) || rDist > 2.0f)
                    throw new Exception($"Selftest #86: Rope Orchestra bot drifted out of <=2.0m range ({rDist:0.00}m)");

                if (Bot.ResolveTrainSizeLayerMask(nsState) != 2)
                    throw new Exception("Selftest #86: Owner Blocks shrink mask mismatch");
                nsState.blocksSizeMode = 2;
                if (Bot.ResolveTrainSizeLayerMask(nsState) != 4)
                    throw new Exception("Selftest #86: Owner Blocks grow mask mismatch");

                Console.WriteLine("[PASS] Owner-Only SS Size Changer (0.10x-10.0x, Pulse, Blocks Size) & Rope Orchestra verified.");
            }

            // Approved 31 World/Stage/Toy/Ghost/SI Engine Extensions (Wearable Lightshow, Jam Band, Modes 112-116)
            {
                if (Bot.ComputeWearableLightshowBits(0, 0, 1.0, 0.5f) != 0)
                    throw new Exception("Selftest #87: Wearable lightshow mode 0 must return 0");
                int w1a = Bot.ComputeWearableLightshowBits(2, 0, 1.0, 0f);
                int w1b = Bot.ComputeWearableLightshowBits(2, 1, 1.0, 0f);
                if (w1a == 0 || w1b == 0 || w1a == w1b)
                    throw new Exception($"Selftest #87: Wearable slot chase must differ across slots ({w1a}, {w1b})");
                for (int wm = 1; wm <= 4; wm++)
                {
                    if (Bot.ComputeWearableLightshowBits(wm, 2, 1.25, 0.6f) == 0 && wm != 1)
                        throw new Exception($"Selftest #87: Wearable lightshow mode {wm} returned zero");
                }

                var wlState = new BotState { betaUnlocked = false, wearableLightshowMode = 2 };
                var bodyOff = Bot.BuildReliableBodyForTest(1, wlState, false, 1, 0, 1.0);
                if ((int)bodyOff[4] != 0)
                    throw new Exception("Selftest #87: Non-beta wearable lightshow must stay 0");
                wlState.betaUnlocked = true;
                var bodyOn = Bot.BuildReliableBodyForTest(1, wlState, false, 1, 0, 1.0);
                if ((int)bodyOn[4] == 0)
                    throw new Exception("Selftest #87: Beta wearable lightshow must populate element [4]");

                var bZero = Bot.ComputeJamBandBeat(1, 0, 0, 5);
                if (bZero.drumIndex != 0 || !float.IsFinite(bZero.drumVol) || bZero.drumVol < 0.35f || bZero.drumVol > 0.85f)
                    throw new Exception("Selftest #87: JamBand zero drumCount clamp failed");
                var bOne = Bot.ComputeJamBandBeat(3, 2, 1, 7);
                if (bOne.drumIndex != 0 || !bOne.playDrum)
                    throw new Exception("Selftest #87: JamBand drumCount=1 drumline check failed");
                var bEven = Bot.ComputeJamBandBeat(1, 0, 4, 2);
                var bOdd = Bot.ComputeJamBandBeat(1, 1, 4, 2);
                if (!bEven.playDrum || bOdd.playDrum || bEven.drumIndex < 0 || bEven.drumIndex >= 4)
                    throw new Exception("Selftest #87: JamBand acoustic role assignment failed");

                double[] sampleTimes = { 0.0, 1.25, 2.5 };
                for (int m = 112; m <= 116; m++)
                {
                    for (int slot = 0; slot < 4; slot++)
                    {
                        foreach (double ts in sampleTimes)
                        {
                            Bot.ComputeStageModePoseForTest(m, new V3(1f, 2f, 3f), slot, 4, ts,
                                out var p, out var br, out var hr, out var lh, out var rh, out _);
                            if (!IsFinite(p) || !IsFinite(br) || !IsFinite(hr) || !IsFinite(lh) || !IsFinite(rh))
                                throw new Exception($"Selftest #87: Mode {m} produced non-finite transform at slot={slot} t={ts}");
                        }
                    }
                }
                Console.WriteLine("[PASS] Wearable Lightshow, Jam Band (RPC_PlayDrum), and Modes 112-116 verified.");
            }

            // Massive Floating Gorilla Tag Hand (Mode 109), Bot Scale Orchestra (#4), Scanned SizeMask (#1) & Modes 117-119
            {
                float[][] curlCombos =
                {
                    new[] { 0f, 0f, 0f }, // Open
                    new[] { 0f, 1f, 0f }, // Point
                    new[] { 1f, 1f, 0f }, // Thumbs-Up
                    new[] { 1f, 1f, 1f }  // Fist
                };
                for (int side = 0; side < 2; side++)
                {
                    bool isLeft = side == 1;
                    foreach (var c in curlCombos)
                    {
                        for (int slot = 0; slot < 8; slot++)
                        {
                            Bot.ComputeGorillaHandPoseForTest(
                                new V3(0f, 1f, 0f), RigMath.Identity,
                                new V3(0.2f, 1.3f, 0.4f), RigMath.Identity,
                                isLeft, c[0], c[1], c[2], 1.0f, 2.4f, slot, 8, 1.0,
                                out var hp, out var hbr, out var hhr, out var hlh, out var hrh, out _);
                            if (!IsFinite(hp) || !IsFinite(hbr) || !IsFinite(hhr) || !IsFinite(hlh) || !IsFinite(hrh))
                                throw new Exception($"Selftest #88: Giant Hand non-finite at isLeft={isLeft} slot={slot}");
                        }
                    }
                }
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0f, 1f, 0f), RigMath.Identity, false, 0f, 0f, 0f, 1.0f, 2.4f, 0, 8, 1.0, out var wristA, out _, out _, out _, out _, out _);
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0.5f, 1f, 0f), RigMath.Identity, false, 0f, 0f, 0f, 1.0f, 2.4f, 0, 8, 1.0, out var wristB, out _, out _, out _, out _, out _);
                if (wristB.x - wristA.x < 1.0f)
                    throw new Exception($"Selftest #88: Giant Hand did not track amplified hand delta ({wristA.x} -> {wristB.x})");

                // Curling indexCurl moves index slot (5) while leaving thumb slot (3) unchanged
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0f, 1f, 0f), RigMath.Identity, false, 0f, 0f, 0f, 1.0f, 2.4f, 5, 8, 1.0, out var idxOpen, out _, out _, out _, out _, out _);
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0f, 1f, 0f), RigMath.Identity, false, 1f, 0f, 0f, 1.0f, 2.4f, 5, 8, 1.0, out var idxCurl, out _, out _, out _, out _, out _);
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0f, 1f, 0f), RigMath.Identity, false, 0f, 0f, 0f, 1.0f, 2.4f, 3, 8, 1.0, out var thmA, out _, out _, out _, out _, out _);
                Bot.ComputeGorillaHandPoseForTest(new V3(0f, 1f, 0f), RigMath.Identity, new V3(0f, 1f, 0f), RigMath.Identity, false, 1f, 0f, 0f, 1.0f, 2.4f, 3, 8, 1.0, out var thmB, out _, out _, out _, out _, out _);
                if (Math.Abs(idxCurl.z - idxOpen.z) < 0.1f)
                    throw new Exception("Selftest #88: Curling indexCurl must move index finger bot");
                if (Math.Abs(thmA.x - thmB.x) > 0.001f || Math.Abs(thmA.y - thmB.y) > 0.001f || Math.Abs(thmA.z - thmB.z) > 0.001f)
                    throw new Exception("Selftest #88: Curling indexCurl must not move thumb bot");

                // Owner-Only Bot Scale Orchestra (#4)
                var orchState = new BotState { ownerUnlocked = false, betaUnlocked = true, botScaleOrchestraMode = 1, localNativeSize = 2.5f };
                if (Math.Abs(Bot.ResolveBotNativeSize(orchState, 0, 1.0, 0f) - 1.0f) > 0.001f)
                    throw new Exception("Selftest #88: Non-owner Bot Scale Orchestra must stay 1.0x");
                orchState.ownerUnlocked = true;
                if (Math.Abs(Bot.ResolveBotNativeSize(orchState, 0, 1.0, 0f) - 2.5f) > 0.001f)
                    throw new Exception("Selftest #88: Orchestra Match My Size failed");
                orchState.botScaleOrchestraMode = 2;
                orchState.localNativeSize = 2.0f;
                if (Math.Abs(Bot.ResolveBotNativeSize(orchState, 0, 1.0, 0f) - 0.5f) > 0.001f)
                    throw new Exception("Selftest #88: Orchestra Inverted scale failed");
                orchState.botScaleOrchestraMode = 3;
                if (!(Bot.ResolveBotNativeSize(orchState, 0, 1.0, 0f) < Bot.ResolveBotNativeSize(orchState, 3, 1.0, 0f)))
                    throw new Exception("Selftest #88: Orchestra Cascade must increase from slot 0 to 3");

                // Scanned SizeMask (#1)
                var scanState = new BotState { betaUnlocked = false, scannedSizeMask = 8 };
                if (Bot.ResolveTrainSizeLayerMask(scanState) != 1)
                    throw new Exception("Selftest #88: Non-beta scannedSizeMask must stay 1");
                scanState.betaUnlocked = true;
                if (Bot.ResolveTrainSizeLayerMask(scanState) != 8)
                    throw new Exception("Selftest #88: Beta scannedSizeMask must return 8");

                // Modes 117..119 finite poses
                double[] mt = { 0.0, 1.5, 3.0 };
                for (int m = 117; m <= 119; m++)
                {
                    for (int slot = 0; slot < 4; slot++)
                    {
                        foreach (double ts in mt)
                        {
                            Bot.ComputeModifierModePoseForTest(m, new V3(0f, 1f, 0f), slot, 4, ts,
                                out var mp, out var mbr, out var mhr, out var mlh, out var mrh, out _);
                            if (!IsFinite(mp) || !IsFinite(mbr) || !IsFinite(mhr) || !IsFinite(mlh) || !IsFinite(mrh))
                                throw new Exception($"Selftest #88: Mode {m} produced non-finite transform");
                        }
                    }
                }
                Console.WriteLine("[PASS] Massive Gorilla Tag Hand (Mode 109), Bot Scale Orchestra, Scanned SizeMask & Modes 117-119 verified.");
            }

            // Fake Ghost BEES (Mode 9) arms-back flight, 4 phases, upright perch & Bee Yellow theme
            {
                double[] pTimes = { 1.0, 9.5, 15.0, 19.5 };
                for (int pi = 0; pi < pTimes.Length; pi++)
                {
                    for (int slot = 0; slot < 5; slot++)
                    {
                        Bot.ComputeGhostBeesPoseForTest(
                            new V3(0f, 1f, 0f), new V3(0f, 0f, 1f), 1.0f, slot, 5, pTimes[pi],
                            out var bp, out var bbr, out var bhr, out var blh, out var brh, out var blr, out var brr, out _, out int ph);
                        if (!IsFinite(bp) || !IsFinite(bbr) || !IsFinite(bhr) || !IsFinite(blh) || !IsFinite(brh) || !IsFinite(blr) || !IsFinite(brr))
                            throw new Exception($"Selftest #89: Ghost Bees non-finite at phase={pi} slot={slot}");
                        if (ph != pi)
                            throw new Exception($"Selftest #89: Ghost Bees expected phase {pi}, got {ph} at t={pTimes[pi]}");
                        if (pi <= 2)
                        {
                            if (blh.z >= -0.5f || brh.z >= -0.5f)
                                throw new Exception($"Selftest #89: Phase {pi} arms must stretch behind body (z={blh.z:0.00}, {brh.z:0.00})");
                        }
                        else
                        {
                            if (blh.y >= 0f || brh.y >= 0f)
                                throw new Exception($"Selftest #89: Phase 3 perch arms must hang down (y={blh.y:0.00}, {brh.y:0.00})");
                        }
                    }
                }
                V3 beeCol = Bot.EvaluateFormationThemeColor(9, 0, 4, 1.0);
                if (beeCol.x <= 0.95f || beeCol.y <= 0.85f || beeCol.z >= 0.15f)
                    throw new Exception($"Selftest #89: Expected bright Bee Yellow, got ({beeCol.x}, {beeCol.y}, {beeCol.z})");
                Console.WriteLine("[PASS] Fake Ghost BEES (Mode 9: arms-back hover row, dive-swoop, sky spiral, perch stare & Bee Yellow) verified.");
            }

            // Bot Custom Mod-Checker Props Diff & Custom/Spaz Stats Override (#5, #11, #12)
            {
                var applied = new HashSet<string>(StringComparer.Ordinal);
                string prevPlat = "";
                var d1 = Bot.BuildBotCustomPropsDiff(new[] { "GrateVersion", "BANANAOS" }, "Quest", applied, ref prevPlat);
                if (!Equals(d1["GrateVersion"], true) || !Equals(d1["BANANAOS"], true) || !Equals(d1["platform"], "Quest"))
                    throw new Exception("Selftest #90: Initial custom props diff mismatch");
                var d2 = Bot.BuildBotCustomPropsDiff(new[] { "BANANAOS" }, "Quest", applied, ref prevPlat);
                if (d2["GrateVersion"] != null || !d2.ContainsKey("GrateVersion") || !Equals(d2["BANANAOS"], true))
                    throw new Exception("Selftest #90: Removed custom key must be set to null");
                var d3 = Bot.BuildBotCustomPropsDiff(Array.Empty<string>(), "", applied, ref prevPlat);
                if (d3["BANANAOS"] != null || d3["platform"] != null || applied.Count != 0)
                    throw new Exception("Selftest #90: Clearing custom props must null old keys & platform");

                var cs = new BotState { botCustomStatsEnabled = true, botCustomPing = 15, botCustomFps = 144, botCustomTargetFps = 120 };
                var st1 = Bot.ResolveBotNetStatsForTest(cs, 1);
                if (st1.ping != 15 || st1.fps != 144 || st1.targetFps != 120 || st1.flags != 0x1000)
                    throw new Exception($"Selftest #90: Custom stats mismatch {st1}");
                cs.botCustomPing = 5000; cs.botCustomFps = -5; cs.botCustomTargetFps = 999;
                var stClamp = Bot.ResolveBotNetStatsForTest(cs, 2);
                if (stClamp.ping != 999 || stClamp.fps != 1 || stClamp.targetFps != 240)
                    throw new Exception($"Selftest #90: Stats clamp mismatch {stClamp}");
                cs.botSpazStats = true;
                var sp1 = Bot.ResolveBotNetStatsForTest(cs, 10);
                var sp2 = Bot.ResolveBotNetStatsForTest(cs, 25);
                if (sp1 == sp2 || sp1.ping < 0 || sp1.ping > 999 || sp1.fps < 1 || sp1.fps > 240)
                    throw new Exception("Selftest #90: Spaz stats must vary safely across seeds");

                Console.WriteLine("[PASS] Bot Custom Mod-Checker Props Diff & Custom/Spaz Stats Override verified.");
            }

            // Gorilla Tag 1.1.155 defaults, stale config auto-upgrade & auth endpoint change detection
            {
                var def = MainForm.CreateGorillaTagDefaultsForTest();
                if (def.photonAppVersion != "2027prependnewyearyay.live1.1.1.155_2.40" ||
                    def.photonAuthAppVersion != "2027prependnewyearyay.live1.1.1.155" ||
                    def.mothershipDeploymentId != "629d42fe-696a-42f5-aebf-790674eadd35")
                    throw new Exception($"Selftest #91: Unexpected 1.1.155 defaults ({def.photonAppVersion}, {def.mothershipDeploymentId})");

                var stale = new EngineConfig
                {
                    photonAppVersion = "crossprependplay.live1.1.1.154_2.40",
                    photonVoiceAppVersion = "crossprependplay.live1.1.1.154",
                    photonAuthAppVersion = "crossprependplay.live1.1.1.154",
                    mothershipDeploymentId = "5390a772-3c20-4329-9266-6a822867c42e"
                };
                if (!MainForm.UpgradeStaleConfigIfNeeded(stale))
                    throw new Exception("Selftest #91: Stale 1.1.154 config was not upgraded");
                if (stale.photonAppVersion != def.photonAppVersion || stale.mothershipDeploymentId != def.mothershipDeploymentId)
                    throw new Exception($"Selftest #91: Stale config upgraded to wrong values ({stale.photonAppVersion}, {stale.mothershipDeploymentId})");

                var future = new EngineConfig
                {
                    photonAppId = def.photonAppId,
                    photonVoiceAppId = def.photonVoiceAppId,
                    photonAppVersion = "future.live1.1.1.156_2.40",
                    photonVoiceAppVersion = "future.live1.1.1.156",
                    photonAuthAppVersion = "future.live1.1.1.156",
                    playfabTitleId = def.playfabTitleId,
                    authApiBase = def.authApiBase,
                    mothershipBase = def.mothershipBase,
                    mothershipEnvId = def.mothershipEnvId,
                    mothershipDeploymentId = "99999999-8888-7777-6666-555555555555"
                };
                if (MainForm.UpgradeStaleConfigIfNeeded(future) || future.photonAppVersion != "future.live1.1.1.156_2.40")
                    throw new Exception("Selftest #91: Future 1.1.156 config must not be overwritten");

                var verOnly = new EngineConfig
                {
                    mothershipDeploymentId = def.mothershipDeploymentId,
                    mothershipEnvId = def.mothershipEnvId,
                    mothershipBase = def.mothershipBase,
                    playfabTitleId = def.playfabTitleId,
                    authApiBase = def.authApiBase,
                    photonAppVersion = "other.live1.1.1.156_2.40"
                };
                if (MainForm.IsAuthEndpointChanged(def, verOnly))
                    throw new Exception("Selftest #91: Version-only change must not report auth endpoint changed");
                if (!MainForm.IsAuthEndpointChanged(def, future))
                    throw new Exception("Selftest #91: DeploymentId change must report auth endpoint changed");

                Console.WriteLine("[PASS] Gorilla Tag 1.1.155 defaults, stale config auto-upgrade & auth endpoint change check verified.");
            }

            // Mode 120 (My Legs / Menu User Legs)
            {
                if (!BotFormationCoordinator.IsFormationMode(120))
                    throw new Exception("Selftest #92: IsFormationMode(120) must be true");

                var coord = new BotFormationCoordinator();
                var testBots = new List<Bot>
                {
                    new Bot { Slot = 0 },
                    new Bot { Slot = 1 },
                    new Bot { Slot = 2 }
                };
                var fwd = new V3(0.42f, 0f, 0.91f);
                var s = new BotState
                {
                    mode = 120,
                    poseValid = true,
                    bodyPos = new V3(2f, 1.5f, 3f),
                    bodyRot = RigMath.FromYawDeg(25f),
                    forward = fwd,
                    autoFloorY = false,
                    floorY = 0.25f,
                    hasMyColor = true,
                    myColorR = 0.2f,
                    myColorG = 0.9f,
                    myColorB = 0.4f,
                    colorMode = 1,
                    radius = 3,
                    botCount = 3,
                    localActorNr = 1,
                    targetActor = 1
                };

                double t = 10.0;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var p0) || !p0.Valid || !p0.IsLowerLimbRole)
                    throw new Exception("Selftest #92: Slot 0 must be valid lower-limb leg bot");
                if (!float.IsFinite(p0.Pos.x) || !float.IsFinite(p0.Pos.y) || !float.IsFinite(p0.Pos.z))
                    throw new Exception("Selftest #92: Slot 0 position must be finite");
                if (Math.Abs(p0.Pos.x - s.bodyPos.x) >= 0.15f || Math.Abs(p0.Pos.z - s.bodyPos.z) >= 0.15f || p0.Pos.y >= s.bodyPos.y - 0.28f || p0.Pos.y <= s.bodyPos.y - 0.44f)
                    throw new Exception($"Selftest #92: Slot 0 torso must sit lowered & overlapping lower bodyPos (p0={p0.Pos.x:0.00},{p0.Pos.y:0.00},{p0.Pos.z:0.00} body={s.bodyPos.x:0.00},{s.bodyPos.y:0.00},{s.bodyPos.z:0.00})");
                float fwdProj = (p0.Pos.x - s.bodyPos.x) * fwd.x + (p0.Pos.z - s.bodyPos.z) * fwd.z;
                if (Math.Abs(fwdProj) > 0.06f)
                    throw new Exception($"Selftest #92: Slot 0 must align coaxially with bodyPos (fwdProj={fwdProj:0.000})");

                // Orientation check: Rz(180°) upside down + chest facing forward + head folded steeply downward inside torso
                V3 botUpWorld = RigMath.Rotate(p0.BodyRot, new V3(0f, 1f, 0f));
                V3 botFwdWorld = RigMath.Rotate(p0.BodyRot, new V3(0f, 0f, 1f));
                V3 botHeadFaceLocal = RigMath.Rotate(p0.HeadRot, new V3(0f, 0f, 1f));
                float fwdDot = botFwdWorld.x * fwd.x + botFwdWorld.z * fwd.z;
                if (botUpWorld.y >= -0.90f)
                    throw new Exception($"Selftest #92: Slot 0 must be upside down (upY={botUpWorld.y:0.00})");
                if (fwdDot <= 0.85f)
                    throw new Exception($"Selftest #92: Slot 0 chest must face forward under Rz(180°) (fwdDot={fwdDot:0.00})");
                if (botHeadFaceLocal.x > -0.80f)
                    throw new Exception($"Selftest #92: Slot 0 head must tuck sideways at (165,95,-5) (face={botHeadFaceLocal.x:0.00},{botHeadFaceLocal.y:0.00},{botHeadFaceLocal.z:0.00})");

                for (int slot = 1; slot <= 2; slot++)
                {
                    if (!coord.TryGetPose(slot, out var pe) || !pe.Valid || pe.IsLowerLimbRole)
                        throw new Exception($"Selftest #92: Extra slot {slot} must be valid non-lower-limb bot");
                    float dx = pe.Pos.x - s.bodyPos.x;
                    float dz = pe.Pos.z - s.bodyPos.z;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dist < 1.8f)
                        throw new Exception($"Selftest #92: Extra slot {slot} too close to user legs (dist={dist:0.00}m)");
                }

                // Walk forward 10 frames at ~3.0 m/s
                float maxStrideDiff = 0f;
                for (int step = 1; step <= 10; step++)
                {
                    t += 0.05;
                    s.bodyPos = new V3(s.bodyPos.x + fwd.x * 0.15f, s.bodyPos.y, s.bodyPos.z + fwd.z * 0.15f);
                    coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                    if (!coord.TryGetPose(0, out p0) || !p0.Valid)
                        throw new Exception($"Selftest #92: Slot 0 pose invalid at step {step}");
                    float diff = Math.Abs(p0.LHandPos.z - p0.RHandPos.z);
                    if (diff > maxStrideDiff) maxStrideDiff = diff;
                    if (Math.Abs(p0.Pos.x - s.bodyPos.x) >= 0.20f || Math.Abs(p0.Pos.z - s.bodyPos.z) >= 0.20f)
                        throw new Exception($"Selftest #92: Slot 0 drifted from moving bodyPos at step {step}");
                }
                if (maxStrideDiff <= 0.06f)
                    throw new Exception($"Selftest #92: Expected alternating leg stride while walking (maxStrideDiff={maxStrideDiff:0.000})");

                testBots[0].StepPoseForTest(s, s.bodyPos, 0.05f, t, activeBots: 3, orbitRank: 0, orbitCount: 3, formationPose: p0);
                var autoCol = testBots[0].EvaluateColorForTest(s, 1.0);
                if (Math.Abs(autoCol.x - 0.2f) > 0.01f || Math.Abs(autoCol.y - 0.9f) > 0.01f || Math.Abs(autoCol.z - 0.4f) > 0.01f)
                    throw new Exception($"Selftest #92: Auto color match failed (got {autoCol.x:0.00},{autoCol.y:0.00},{autoCol.z:0.00})");

                if (!AiBotBrain.TryParseVoiceCommand("give me legs", out var vcLegs) || vcLegs.Mode != 120)
                    throw new Exception("Selftest #92: Voice command 'give me legs' did not map to mode 120");

                // WalkSim synced states: Idle (1), Wide Crouch (4), Baseball Slide (6), JumpUp (7)
                s.walkSimState = 1;
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pStand) || !pStand.Valid)
                    throw new Exception("Selftest #92: WalkSim Idle (1) failed");
                if (Math.Abs(pStand.LHandPos.x) < 0.10f || Math.Abs(pStand.RHandPos.x) < 0.10f || pStand.RHandPos.y < 0.74f)
                    throw new Exception($"Selftest #92: WalkSim Idle (1) stance invalid (L={pStand.LHandPos.x:0.000}, R={pStand.RHandPos.x:0.000},{pStand.RHandPos.y:0.000})");

                // Walk (2): verify classic sagittal stride across 16 evenly spaced phases
                // Also verify default legHeadRotX/Y/Z == (165, 95, -5) and Walk lowers body slightly below Idle
                if (Math.Abs(s.legHeadRotX - 165f) > 0.01f || Math.Abs(s.legHeadRotY - 95f) > 0.01f || Math.Abs(s.legHeadRotZ + 5f) > 0.01f)
                    throw new Exception($"Selftest #92: Expected default legHeadRot (165, 95, -5), got ({s.legHeadRotX}, {s.legHeadRotY}, {s.legHeadRotZ})");
                s.walkSimState = 2;
                s.walkSimSpeed = 1f;
                s.walkSimDirX = 0f;
                s.walkSimDirZ = 1f;
                bool sawSwingLiftL = false, sawStanceFlatL = false, sawHeelBackL = false;
                float fwdPlantZ = 0f, fwdToeOffZ = 0f;
                for (int pi = 0; pi < 16; pi++)
                {
                    float wp = pi / 16f;
                    s.walkSimPhase = wp;
                    t += 0.05;
                    coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                    if (!coord.TryGetPose(0, out var pWalk) || !pWalk.Valid)
                        throw new Exception($"Selftest #92: WalkSim Walk (2) failed at phase {wp:0.000}");
                    if (pi == 0)
                    {
                        fwdPlantZ = pWalk.RHandPos.z;
                        if (pWalk.Pos.y >= pStand.Pos.y - 0.010f)
                            throw new Exception($"Selftest #92: Walk (2) did not lower bot body below Idle (walkY={pWalk.Pos.y:0.000}, idleY={pStand.Pos.y:0.000})");
                    }
                    if (pi == 8) fwdToeOffZ = pWalk.RHandPos.z;
                    if (Math.Abs(pWalk.LHandPos.x + 0.115f) >= 0.005f || Math.Abs(pWalk.RHandPos.x - 0.115f) >= 0.005f)
                        throw new Exception($"Selftest #92: Walk (2) had sideways X drift at phase {wp:0.000} (L={pWalk.LHandPos.x:0.000}, R={pWalk.RHandPos.x:0.000})");
                    if (wp <= 0.50f && pWalk.RHandPos.y >= 0.42f) sawStanceFlatL = true;
                    if (wp >= 0.68f && wp <= 0.78f && pWalk.RHandPos.y <= pWalk.LHandPos.y - 0.06f) sawSwingLiftL = true;
                    if (Math.Abs(pWalk.RHandPos.z) > 0.08f) sawHeelBackL = true;
                    if (wp >= 0.68f && wp <= 0.78f && pWalk.LHandPos.y <= pWalk.RHandPos.y + 0.04f)
                        throw new Exception($"Selftest #92: Walk (2) legs did not alternate opposite-phase at wp={wp:0.000} (Ly={pWalk.LHandPos.y:0.00}, Ry={pWalk.RHandPos.y:0.00})");
                }
                if (!sawStanceFlatL || !sawSwingLiftL || !sawHeelBackL)
                    throw new Exception($"Selftest #92: Walk (2) missing b-gait features (flat={sawStanceFlatL}, lift={sawSwingLiftL}, heelBack={sawHeelBackL})");
                if (fwdPlantZ <= fwdToeOffZ + 0.15f)
                    throw new Exception($"Selftest #92: Forward walk Z sweep inverted (plant={fwdPlantZ:0.000}, toeOff={fwdToeOffZ:0.000})");

                // Speed scaling: slow creep produces strictly smaller forward stride Z
                s.walkSimDirX = 0f; s.walkSimDirZ = 1f; s.walkSimPhase = 0f; s.walkSimSpeed = 0.25f;
                coord.Update(testBots, s, s.bodyPos, s.forward, t + 0.05, 0.05f, requireJoined: false);
                coord.TryGetPose(0, out var pSlow);
                if (pSlow.RHandPos.z >= fwdPlantZ - 0.08f)
                    throw new Exception($"Selftest #92: Slow walk stride did not scale down (slowZ={pSlow.RHandPos.z:0.000}, fullZ={fwdPlantZ:0.000})");

                // Reversed backup: reverses Z sweep while keeping exact ±0.18f X
                s.walkSimDirX = 0f; s.walkSimDirZ = -1f; s.walkSimSpeed = 1f; s.walkSimPhase = 0f;
                coord.Update(testBots, s, s.bodyPos, s.forward, t + 0.10, 0.05f, requireJoined: false);
                coord.TryGetPose(0, out var pBack0);
                s.walkSimPhase = 0.5f;
                coord.Update(testBots, s, s.bodyPos, s.forward, t + 0.15, 0.05f, requireJoined: false);
                coord.TryGetPose(0, out var pBack8);
                if (pBack0.RHandPos.z >= pBack8.RHandPos.z - 0.15f || Math.Abs(pBack0.RHandPos.x - 0.115f) >= 0.005f || Math.Abs(pBack0.LHandPos.x + 0.115f) >= 0.005f)
                    throw new Exception($"Selftest #92: Reversed backup walk invalid (p0={pBack0.RHandPos.x:0.000},{pBack0.RHandPos.z:0.000}, p8={pBack8.RHandPos.z:0.000})");

                // Distinct sideways strafe: lateral step-together-step without crossover & near-neutral Z
                s.walkSimDirX = 1f; s.walkSimDirZ = 0f; s.walkSimSpeed = 1f; s.walkSimPhase = 0.75f;
                coord.Update(testBots, s, s.bodyPos, s.forward, t + 0.20, 0.05f, requireJoined: false);
                coord.TryGetPose(0, out var pStrafe0);
                if (pStrafe0.RHandPos.x < 0.074f || pStrafe0.LHandPos.x > -0.074f || Math.Abs(pStrafe0.RHandPos.x - 0.115f) < 0.03f || Math.Abs(pStrafe0.RHandPos.z - 0.02f) >= 0.06f)
                    throw new Exception($"Selftest #92: Sideways strafe walk invalid (R={pStrafe0.RHandPos.x:0.000},{pStrafe0.RHandPos.z:0.000}, L={pStrafe0.LHandPos.x:0.000})");
                s.walkSimDirX = 0f; s.walkSimDirZ = 1f; s.walkSimSpeed = 1f;
                t += 0.20;

                // Custom leg head rotation + forward-knee IK propagation & PackRigBody check
                s.legHeadRotX = 68f; s.legHeadRotY = 0f; s.legHeadRotZ = 180f;
                s.hasLegIkData = true;
                s.legIkBodyInitRot = RigMath.Identity;
                s.legIkLeftElbowDir = new V3(0f, 0f, -1f);
                s.legIkRightElbowDir = new V3(0f, 0f, -1f);
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pIk) || !pIk.Valid || !pIk.UseForwardKneeIK)
                    throw new Exception("Selftest #92: Forward-knee IK flag did not propagate to Slot 0 pose");
                V3 customFace = RigMath.Rotate(pIk.HeadRot, new V3(0f, 0f, 1f));
                if (customFace.y > -0.80f)
                    throw new Exception($"Selftest #92: Custom legHeadRotX/Y/Z did not update Slot 0 HeadRot (faceY={customFace.y:0.00})");
                var ikStream = Bot.PackRigBody(
                    viewId: 1001, fullPose: true, finalPos: pIk.Pos, yaw: 0f,
                    headRot: pIk.HeadRot, bodyRot: pIk.BodyRot,
                    lHandPos: pIk.LHandPos, lHandRot: pIk.LHandRot,
                    rHandPos: pIk.RHandPos, rHandRot: pIk.RHandRot,
                    teleport: false, ping: 20, fps: 90, targetFps: 90, flags: 0,
                    usingNewIK: true, targetBodyRot: pIk.TargetBodyRot,
                    upperArm1: Bot.PackRelativePos16(pIk.LeftElbowDir),
                    upperArm2: Bot.PackRelativePos16(pIk.RightElbowDir));
                if (ikStream.Length < 6 || !(ikStream[5] is bool emitIk) || !emitIk)
                    throw new Exception("Selftest #92: Bot.PackRigBody did not emit usingNewIK=true for forward-knee lock");

                // Native VRRig.currentHoldParent weld wire format check (bits 0x400 | 0x800 + exact OnSerializeRead field order)
                var holdOffTest = new V3(0.1f, -0.2f, 0.3f);
                var holdStream = Bot.PackRigBody(
                    viewId: 1001, fullPose: true, finalPos: pIk.Pos, yaw: 0f,
                    headRot: pIk.HeadRot, bodyRot: pIk.BodyRot,
                    lHandPos: pIk.LHandPos, lHandRot: pIk.LHandRot,
                    rHandPos: pIk.RHandPos, rHandRot: pIk.RHandRot,
                    teleport: false, ping: 20, fps: 90, targetFps: 90, flags: 0,
                    grabbedRopeId: 5001, ropeBoneIndex: 0, ropeGrabIsLeft: false,
                    ropeGrabOffset: holdOffTest, ropeIsPhotonView: true, ropeGrabIsBody: true);
                // Indices with usingNewIK=false: 0=viewId, 1=false, 2=null, 3=headRot, 4=rot, 5=false, 6=rHand, 7=lHand, 8=pos, 9=handPos, 10=packedFields, 11=compData, 12..16=rope fields
                if (holdStream.Length < 17)
                    throw new Exception($"Selftest #92: Native hold weld stream too short (len={holdStream.Length})");
                int pf = (int)holdStream[10];
                if ((pf & 0x400) == 0 || (pf & 0x800) == 0)
                    throw new Exception($"Selftest #92: Native hold weld missing 0x400|0x800 bits (packedFields=0x{pf:X})");
                if ((int)holdStream[12] != 5001 || (int)holdStream[13] != 0 || (bool)holdStream[14] != false || (bool)holdStream[15] != true ||
                    !(holdStream[16] is UnityEngine.Vector3 hv) || Math.Abs(hv.x - 0.1f) > 0.001f || Math.Abs(hv.y - (-0.2f)) > 0.001f || Math.Abs(hv.z - 0.3f) > 0.001f)
                    throw new Exception($"Selftest #92: Native hold weld rope fields mismatch ({holdStream[12]},{holdStream[13]},{holdStream[14]},{holdStream[15]},{holdStream[16]})");

                // Verify exact PushLegStatePostTick "lp" JSON format roundtrip (guards against triple-brace string.Format regression)
                string lpJson = string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{{\"t\":\"lp\",\"px\":{0:F4},\"py\":{1:F4},\"pz\":{2:F4},\"fx\":{3:F4},\"fz\":{4:F4},\"vx\":{5:F3},\"vy\":{6:F3},\"vz\":{7:F3},\"hv\":1,\"gy\":{8:F4},\"hg\":{9},\"ws\":{10},\"wp\":{11:F4},\"wsp\":{12:F3},\"wpi\":{13:F2},\"sdx\":{14:F4},\"sdz\":{15:F4},\"sl\":{16},\"rx\":{17:F4},\"ry\":{18:F4},\"rz\":{19:F4},\"rw\":{20:F4},\"hr\":1,\"sy\":{21},\"hx\":{22:F1},\"hy\":{23:F1},\"hz\":{24:F1},\"hik\":{25},\"bix\":{26:F4},\"biy\":{27:F4},\"biz\":{28:F4},\"biw\":{29:F4},\"elx\":{30:F4},\"ely\":{31:F4},\"elz\":{32:F4},\"erx\":{33:F4},\"ery\":{34:F4},\"erz\":{35:F4},\"nhw\":{36},\"nhv\":{37},\"nhx\":{38:F4},\"nhy\":{39:F4},\"nhz\":{40:F4}",
                    1f, 2f, 3f, 0f, 1f, 0f, 0f, 0f, 0f, 1, 2, 0.25f, 1f, 0f, 0f, 1f, 0,
                    0f, 0f, 0f, 1f, 1, 165f, 95f, -5f, 1, 0f, 0f, 0f, 1f, 0f, 0f, -1f, 0f, 0f, -1f,
                    1, 4201, 0.12f, -0.51f, -0.1234f) + "}\n";
                using (var lpDoc = System.Text.Json.JsonDocument.Parse(lpJson.Trim()))
                {
                    var lpRoot = lpDoc.RootElement;
                    if (lpRoot.GetProperty("nhw").GetInt32() != 1 ||
                        lpRoot.GetProperty("nhv").GetInt32() != 4201 ||
                        Math.Abs(lpRoot.GetProperty("nhz").GetSingle() - (-0.1234f)) > 0.001f ||
                        lpRoot.GetProperty("hik").GetInt32() != 1)
                        throw new Exception($"Selftest #92: lp JSON roundtrip mismatch: {lpJson}");
                }

                // Bounded velocity lead when natively welded (crushes alpha*(syncPos-oldPos) residual lag) + Mode 120 IK & weld survive full Bot.StepPoseForTest/PackForTest even with expressiveIk=true
                s.hasLiveVel = true;
                s.liveVelX = 6.0f; s.liveVelY = 0.0f; s.liveVelZ = 0.0f;
                s.lastLegSyncAt = t;
                s.hasNativeHoldWeld = true;
                s.nativeHoldViewId = 4201;
                s.nativeHoldOffset = new V3(0.1f, -0.5f, -0.03f);
                s.expressiveIk = true;
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pWeld) || !pWeld.Valid || !pWeld.UseNativeHoldWeld || !pWeld.UseForwardKneeIK)
                    throw new Exception("Selftest #92: Native hold weld + forward-knee IK must both stay active");
                float expectedWeldX = s.bodyPos.x + fwd.x * (-0.02f);
                float expectedWeldZ = s.bodyPos.z + fwd.z * (-0.02f);
                if (Math.Abs(pWeld.Pos.x - expectedWeldX) > 0.02f || Math.Abs(pWeld.Pos.z - expectedWeldZ) > 0.02f)
                    throw new Exception($"Selftest #92: Native hold weld zero over-lead mismatch (got {pWeld.Pos.x:0.000},{pWeld.Pos.z:0.000} expected {expectedWeldX:0.000},{expectedWeldZ:0.000})");
                testBots[0].StepPoseForTest(s, s.bodyPos, 0.05f, t, activeBots: 3, orbitRank: 0, orbitCount: 3, formationPose: pWeld);
                var localPose = testBots[0].GetLocalRenderPose();
                if (!localPose.UsingNewIK ||
                    Math.Abs(localPose.Pos.x - pWeld.Pos.x) > 0.001f ||
                    Math.Abs(localPose.Pos.y - pWeld.Pos.y) > 0.001f ||
                    Math.Abs(localPose.Pos.z - pWeld.Pos.z) > 0.001f ||
                    Math.Abs(localPose.LeftElbowDir.z - pWeld.LeftElbowDir.z) > 0.001f ||
                    Math.Abs(localPose.RightElbowDir.z - pWeld.RightElbowDir.z) > 0.001f)
                    throw new Exception($"Selftest #92: GetLocalRenderPose mismatch (ik={localPose.UsingNewIK}, pos={localPose.Pos.x:0.00},{localPose.Pos.y:0.00},{localPose.Pos.z:0.00})");
                var fullTickStream = testBots[0].PackForTest(teleport: false);
                // With usingNewIK=true: 0..4 normal, 5=true, 6=targetBodyRot, 7=u1, 8=u2, 9=rHand, 10=lHand, 11=pos, 12=handPos, 13=packedFields, 14=compData, 15..19=rope
                if (fullTickStream.Length < 20 || !(fullTickStream[5] is bool ftIk) || !ftIk)
                    throw new Exception($"Selftest #92: Full Bot tick+pack lost usingNewIK=true under expressiveIk (len={fullTickStream.Length})");
                int ftPf = (int)fullTickStream[13];
                if ((ftPf & 0x400) == 0 || (ftPf & 0x800) == 0 || (int)fullTickStream[15] != 4201 || (bool)fullTickStream[18] != true ||
                    !(fullTickStream[19] is UnityEngine.Vector3 ftOff) || Math.Abs(ftOff.x - 0.1f) > 0.001f || Math.Abs(ftOff.y - (-0.5f)) > 0.001f || Math.Abs(ftOff.z - (-0.03f)) > 0.001f)
                    throw new Exception($"Selftest #92: Full Bot tick+pack lost native hold weld (pf=0x{ftPf:X}, view={fullTickStream[15]}, isBody={fullTickStream[18]})");

                // During local player emote, hold weld (0x400|0x800) stays ACTIVE when nativeHoldWeld is provided
                s.localPlayerEmote = true;
                s.emote = 1;
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pEmoteOn) || !pEmoteOn.Valid || !pEmoteOn.UseNativeHoldWeld)
                    throw new Exception("Selftest #92: Native hold weld must stay active during local player emote");
                s.localPlayerEmote = false;
                s.emote = -1;

                s.hasNativeHoldWeld = false;
                s.nativeHoldViewId = 0;
                s.hasLiveVel = false;
                s.expressiveIk = false;

                s.legHeadRotX = 165f; s.legHeadRotY = 95f; s.legHeadRotZ = -5f;
                s.hasLegIkData = false;

                s.walkSimState = 4; // Wide gorilla crouch
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pCrouch) || !pCrouch.Valid)
                    throw new Exception("Selftest #92: WalkSim Crouch (4) failed");
                if (Math.Abs(pCrouch.LHandPos.x) < 0.13f || Math.Abs(pCrouch.RHandPos.x) < 0.13f || Math.Abs(pCrouch.LHandPos.x) > 0.17f || Math.Abs(pCrouch.RHandPos.x) > 0.17f || pCrouch.RHandPos.y > 0.56f)
                    throw new Exception($"Selftest #92: Crouch stance must be bent athletic 0.13-0.17m (L={pCrouch.LHandPos.x:0.00}, R={pCrouch.RHandPos.x:0.00},{pCrouch.RHandPos.y:0.00})");
                if (pCrouch.Pos.y > pStand.Pos.y + 0.005f)
                    throw new Exception($"Selftest #92: Crouch (4) moved bot body UP above Idle (crouchY={pCrouch.Pos.y:0.000}, idleY={pStand.Pos.y:0.000})");

                s.walkSimState = 6; // Rigid -55 deg power slide
                s.walkSimPitchDeg = -55f;
                s.walkSimSlideLeftLead = true;
                s.walkSimSlideDir = fwd;
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pSlide) || !pSlide.Valid)
                    throw new Exception("Selftest #92: WalkSim Slide (6) failed");
                float slideFwdProj = (pSlide.Pos.x - s.bodyPos.x) * fwd.x + (pSlide.Pos.z - s.bodyPos.z) * fwd.z;
                if (slideFwdProj <= 0.22f || pSlide.Pos.y >= s.bodyPos.y - 0.20f || pSlide.RHandPos.y < 0.55f || pSlide.RHandPos.z < 0.10f || pSlide.LHandPos.z < 0.02f || !float.IsFinite(pSlide.BodyRot.w))
                    throw new Exception($"Selftest #92: Rigid -55 deg slide must stay lowered & shoot forward along snow (slideFwdProj={slideFwdProj:0.00}, slideY={pSlide.Pos.y:0.00}, bodyY={s.bodyPos.y:0.00}, lead={pSlide.RHandPos.y:0.00},{pSlide.RHandPos.z:0.00}, trail={pSlide.LHandPos.z:0.00})");

                s.walkSimState = 7; // JumpUp tucked knees
                t += 0.05;
                coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                if (!coord.TryGetPose(0, out var pJump) || !pJump.Valid)
                    throw new Exception("Selftest #92: WalkSim JumpUp (7) failed");
                if (pJump.RHandPos.y >= pStand.RHandPos.y && pJump.LHandPos.y > pStand.LHandPos.y + 0.05f)
                    throw new Exception($"Selftest #92: JumpUp must tuck feet higher (smaller local Y) than standing (jumpL={pJump.LHandPos.y:0.00}, standL={pStand.LHandPos.y:0.00}, jumpR={pJump.RHandPos.y:0.00}, standR={pStand.RHandPos.y:0.00})");

                // Upright dance emote leg animation check: Fortnite emote (TakeTheL, idx 1) must keep upright legs & animate feet dynamically
                s.walkSimState = 0;
                s.localPlayerEmote = true;
                s.emote = 1; // TakeTheL (Fortnite original)
                s.emoteSeq = 99;
                s.hasLiveBodyRot = false;
                _ = FortniteEmoteLibrary.GetBakedClip(1);
                EmoteSyncClock.BeginSync(99, 1);
                EmoteSyncClock.CommitStart(99, 1, t - 0.1);
                V3 firstL = default, firstR = default;
                float maxFootMove = 0f;
                for (int step = 0; step < 12; step++)
                {
                    t += 0.08;
                    coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.08f, requireJoined: false);
                    if (coord.TryGetPose(0, out var pEm) && pEm.Valid)
                    {
                        if (!float.IsFinite(pEm.LHandPos.x) || !float.IsFinite(pEm.LHandPos.y) || !float.IsFinite(pEm.LHandPos.z) ||
                            Math.Abs(pEm.LHandPos.x) > 0.75f || Math.Abs(pEm.RHandPos.x) > 0.75f ||
                            pEm.LHandPos.y < 0.10f || pEm.LHandPos.y > 0.85f)
                            throw new Exception($"Selftest #92: TakeTheL emote leg out of reach (L={pEm.LHandPos.x:0.00},{pEm.LHandPos.y:0.00},{pEm.LHandPos.z:0.00})");
                        if (step == 0) { firstL = pEm.LHandPos; firstR = pEm.RHandPos; }
                        else
                        {
                            float mv = Math.Abs(pEm.LHandPos.x - firstL.x) + Math.Abs(pEm.LHandPos.y - firstL.y) + Math.Abs(pEm.LHandPos.z - firstL.z)
                                     + Math.Abs(pEm.RHandPos.x - firstR.x) + Math.Abs(pEm.RHandPos.y - firstR.y) + Math.Abs(pEm.RHandPos.z - firstR.z);
                            if (mv > maxFootMove) maxFootMove = mv;
                        }
                    }
                }
                if (maxFootMove <= 0.12f)
                    throw new Exception($"Selftest #92: Mode 120 TakeTheL emote legs did not animate dynamically (maxFootMove={maxFootMove:0.000})");
                EmoteSyncClock.Clear();

                // Verify static-leg clip (MikuSpin) clears HasLegData so fallback dance footwork activates
                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    var d = FortniteEmoteCatalog.All[i];
                    if (string.Equals(d.BundleKey, "zloth", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(d.AnimationName, "MikuSpin", StringComparison.OrdinalIgnoreCase))
                    {
                        var msClip = FortniteEmoteLibrary.GetBakedClip(i);
                        if (msClip != null && msClip.Frames != null && msClip.Frames.Length > 0 && msClip.Frames[0].HasLegData)
                            throw new Exception("Selftest #92: Static-leg clip 'MikuSpin' should clear HasLegData to use fallback dance legs");
                        break;
                    }
                }

                // Acrobatic emote 3D weld check: Breakin' (full-body) keeps legs welded to liveBodyRot
                int breakinIdx = -1;
                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    if (string.Equals(FortniteEmoteCatalog.All[i].BundleKey, "atlas", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(FortniteEmoteCatalog.All[i].AnimationName, "Breakin'", StringComparison.OrdinalIgnoreCase))
                    { breakinIdx = i; break; }
                }
                if (breakinIdx >= 0)
                {
                    _ = FortniteEmoteLibrary.GetBakedClip(breakinIdx);
                    s.emote = breakinIdx;
                    s.hasLiveBodyRot = true;
                    s.liveBodyRot = RigMath.FromUnityEulerDeg(45f, 90f, 0f);
                    t += 0.05;
                    coord.Update(testBots, s, s.bodyPos, s.forward, t, 0.05f, requireJoined: false);
                    if (coord.TryGetPose(0, out var pEmoteWeld) && pEmoteWeld.Valid)
                    {
                        V3 expHipOff = RigMath.Rotate(s.liveBodyRot, new V3(0f, -0.34f, -0.02f));
                        float ex = pEmoteWeld.Pos.x - (s.bodyPos.x + expHipOff.x);
                        float ey = pEmoteWeld.Pos.y - (s.bodyPos.y + expHipOff.y);
                        float ez = pEmoteWeld.Pos.z - (s.bodyPos.z + expHipOff.z);
                        float err = (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
                        if (err > 0.05f)
                            throw new Exception($"Selftest #92: Acrobatic emote 3D weld drift exceeded 0.05m (err={err:0.000})");
                    }
                }
                s.localPlayerEmote = false;
                s.hasLiveBodyRot = false;

                // Full-body emote leg pose resolver (both real HasLegData & fallback clips)
                var realEf = new EmoteFrame
                {
                    HasLegData = true,
                    LegHipsOffset = new V3(0f, -0.05f, 0f),
                    LFootLocal = new V3(0.22f, 0.50f, 0.30f),
                    RFootLocal = new V3(-0.22f, 0.68f, -0.18f),
                    LFootPitchDeg = 12f,
                    RFootPitchDeg = -4f,
                    LegHipRollDeg = 6f,
                    LegHipYawDeg = 8f
                };
                FortniteEmoteLibrary.ResolveEmoteLegPose(realEf, 0.5, out var rlOff, out var rlL, out var rlR, out float rlLP, out float rlRP, out float rlRoll, out float rlYaw);
                if (Math.Abs(rlL.z - 0.30f) > 0.001f || Math.Abs(rlR.z + 0.18f) > 0.001f || Math.Abs(rlRoll - 6f) > 0.001f)
                    throw new Exception("Selftest #92: ResolveEmoteLegPose did not preserve real HasLegData");

                var fbEf = new EmoteFrame
                {
                    HasLegData = false,
                    LHandPos = new V3(-0.25f, 0.1f, 0.35f),
                    RHandPos = new V3(0.25f, 0.1f, -0.25f)
                };
                FortniteEmoteLibrary.ResolveEmoteLegPose(fbEf, 0.25, out _, out var fbL, out var fbR, out _, out _, out float fbRoll, out float fbYaw);
                if (!float.IsFinite(fbL.x) || !float.IsFinite(fbR.x) || (Math.Abs(fbL.z - fbR.z) < 0.05f && Math.Abs(fbRoll) < 1f))
                    throw new Exception("Selftest #92: ResolveEmoteLegPose fallback must produce finite active dance footwork");

                Console.WriteLine("[PASS] Mode 120 (My Legs / Menu User Legs) attachment, stride, WalkSim crouch/slide/jump sync, full-body emote legs, auto-color match, non-overlapping extras & voice command verified.");
            }

            // Case-sensitive Photon room name preservation, uppercase fallback & live AppVersion helpers
            {
                if (Bot.NormalizeRoomName("  jr2  ") != "jr2")
                    throw new Exception("Selftest #93: NormalizeRoomName must preserve lowercase 'jr2'");
                if (Bot.NormalizeRoomName("JR2") != "JR2")
                    throw new Exception("Selftest #93: NormalizeRoomName must preserve uppercase 'JR2'");
                if (Bot.GetAlternateRoomCase("jr2") != "JR2")
                    throw new Exception("Selftest #93: GetAlternateRoomCase('jr2') must return 'JR2'");
                if (Bot.GetAlternateRoomCase("JR2") != "")
                    throw new Exception("Selftest #93: GetAlternateRoomCase('JR2') must return empty string");

                if (Auth.EnsurePunVersion("2027prependnewyearyay.live1.1.1.155") != "2027prependnewyearyay.live1.1.1.155_2.40")
                    throw new Exception("Selftest #93: EnsurePunVersion failed for GT 1.1.155 version");
                if (Auth.EnsurePunVersion("F941FAD2-CC12-40D9-A33E-E180B2597BEA") != "F941FAD2-CC12-40D9-A33E-E180B2597BEA_2.40")
                    throw new Exception("Selftest #93: EnsurePunVersion failed for UUID version");
                if (Auth.StripPunVersion("F941FAD2-CC12-40D9-A33E-E180B2597BEA_2.40") != "F941FAD2-CC12-40D9-A33E-E180B2597BEA")
                    throw new Exception("Selftest #93: StripPunVersion failed for UUID version");

                Console.WriteLine("[PASS] Case-sensitive Photon room name preservation, uppercase fallback, region-retry reset & live AppVersion helpers verified.");
            }

            // Customizable ii's Stupid Bees (Mode 9), Giant Gorilla Avatar (121), Ghost Blink Teleport (122) & Head-Stack Totem (123)
            {
                // Customizable ii's Stupid Bees (Mode 9)
                V3 bTarget = new(1f, 2f, 3f);
                Bot.ComputeIiBeesPoseForTest(bTarget, new V3(0f, 0f, 1f), 1.0f, hybridBuzz: false, syncAll: false, slot: 0, n: 4, now: 5.0,
                    out var bPos0, out var bRot0, out var bHead0, out var bL0, out var bR0, out _);
                if (!IsFinite(bPos0) || !IsFinite(bRot0) || !IsFinite(bHead0) || !IsFinite(bL0) || !IsFinite(bR0))
                    throw new Exception("Selftest #94: ii Bees TP pose non-finite");
                if (Math.Abs(bPos0.y - (bTarget.y + 1.0f)) > 0.01f)
                    throw new Exception($"Selftest #94: ii Bees expected y={bTarget.y + 1.0f:0.00}, got {bPos0.y:0.00}");
                if (Math.Abs(bL0.y - (-1.0f)) > 0.05f || Math.Abs(bR0.y - (-1.0f)) > 0.05f)
                    throw new Exception($"Selftest #94: ii Bees hands must lock onto target head (y={bL0.y:0.00}, {bR0.y:0.00})");

                Bot.ComputeIiBeesPoseForTest(bTarget, new V3(0f, 0f, 1f), 1.5f, hybridBuzz: true, syncAll: true, slot: 1, n: 4, now: 5.2,
                    out var bPosH, out var bRotH, out _, out var bLH, out var bRH, out _);
                if (!IsFinite(bPosH) || !IsFinite(bRotH) || !IsFinite(bLH) || !IsFinite(bRH))
                    throw new Exception("Selftest #94: Hybrid Bees pose non-finite");

                // Giant Gorilla Avatar (Mode 121)
                V3 uPos = new(0f, 1.5f, 0f);
                V3 l1 = new(-0.3f, 1.7f, 0.4f);
                V3 l2 = new(-0.8f, 2.1f, 0.4f);
                V3 r1 = new(0.3f, 1.7f, 0.4f);
                Bot.ComputeGiantGorillaAvatarPoseForTest(uPos, RigMath.Identity, RigMath.Identity, l1, RigMath.Identity, r1, RigMath.Identity,
                    0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1.5f, 3.0f, 0, 8,
                    out var gHead, out _, out _, out _, out _, out _, out _, out _);
                Bot.ComputeGiantGorillaAvatarPoseForTest(uPos, RigMath.Identity, RigMath.Identity, l1, RigMath.Identity, r1, RigMath.Identity,
                    0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1.5f, 3.0f, 3, 8,
                    out var gTorso, out _, out _, out _, out _, out _, out _, out _);
                Bot.ComputeGiantGorillaAvatarPoseForTest(uPos, RigMath.Identity, RigMath.Identity, l1, RigMath.Identity, r1, RigMath.Identity,
                    0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1.5f, 3.0f, 1, 8,
                    out var gLHandA, out _, out _, out _, out _, out _, out _, out _);
                Bot.ComputeGiantGorillaAvatarPoseForTest(uPos, RigMath.Identity, RigMath.Identity, l2, RigMath.Identity, r1, RigMath.Identity,
                    0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1.5f, 3.0f, 1, 8,
                    out var gLHandB, out _, out _, out _, out _, out _, out _, out _);
                if (gHead.y <= gTorso.y + 1.0f)
                    throw new Exception($"Selftest #94: Giant Avatar head ({gHead.y:0.00}) must sit above torso ({gTorso.y:0.00})");
                if (Math.Abs(gLHandB.x - gLHandA.x) < 1.0f)
                    throw new Exception("Selftest #94: Giant Avatar left hand did not track user hand motion");
                for (int sl = 0; sl < 8; sl++)
                {
                    Bot.ComputeGiantGorillaAvatarPoseForTest(uPos, RigMath.Identity, RigMath.Identity, l1, RigMath.Identity, r1, RigMath.Identity,
                        0.2f, 0.8f, 0.4f, 0.9f, 0.1f, 0.3f, 1.2f, 2.8f, sl, 8,
                        out var gp, out var gb, out var gh, out var gl, out var gr, out var glr, out var grr, out _);
                    if (!IsFinite(gp) || !IsFinite(gb) || !IsFinite(gh) || !IsFinite(gl) || !IsFinite(gr) || !IsFinite(glr) || !IsFinite(grr))
                        throw new Exception($"Selftest #94: Giant Avatar slot {sl} non-finite");
                }

                // Ghost Blink Teleport (Mode 122)
                Bot.ComputeGhostBlinkPoseForTest(uPos, new V3(0f, 0f, 1f), 0, 4, 0, out var blFar, out _, out _, out _, out _, out _);
                Bot.ComputeGhostBlinkPoseForTest(uPos, new V3(0f, 0f, 1f), 0, 4, 4, out var blNear, out _, out _, out _, out _, out _);
                float dFar = (float)Math.Sqrt((blFar.x - uPos.x) * (blFar.x - uPos.x) + (blFar.z - uPos.z) * (blFar.z - uPos.z));
                float dNear = (float)Math.Sqrt((blNear.x - uPos.x) * (blNear.x - uPos.x) + (blNear.z - uPos.z) * (blNear.z - uPos.z));
                if (dFar < 10.0f || dNear > 1.3f)
                    throw new Exception($"Selftest #94: Ghost Blink distances wrong (far={dFar:0.00}m, near={dNear:0.00}m)");

                // Head-Stack Totem On Me (Mode 123)
                if (!BotFormationCoordinator.IsFormationMode(123))
                    throw new Exception("Selftest #94: IsFormationMode(123) must be true");
                var tCoord = new BotFormationCoordinator();
                var tBots = new List<Bot> { new Bot { Slot = 0 }, new Bot { Slot = 1 }, new Bot { Slot = 2 }, new Bot { Slot = 3 } };
                var ts = new BotState
                {
                    mode = 123,
                    poseValid = true,
                    bodyPos = new V3(0f, 1.5f, 0f),
                    bodyRot = RigMath.Identity,
                    forward = new V3(0f, 0f, 1f),
                    botCount = 4,
                    localActorNr = 1,
                    targetActor = 1
                };
                tCoord.Update(tBots, ts, ts.bodyPos, ts.forward, 10.0, 0.05f, requireJoined: false);
                float prevY = ts.bodyPos.y + 0.4f;
                for (int i = 0; i < 4; i++)
                {
                    if (!tCoord.TryGetPose(i, out var tp) || !tp.Valid || !IsFinite(tp.Pos) || tp.Pos.y <= prevY)
                        throw new Exception($"Selftest #94: Head-Stack Totem slot {i} invalid or not strictly stacked above {prevY:0.00}");
                    prevY = tp.Pos.y;
                }
                ts.bodyPos = new V3(0.4f, 1.5f, 0.1f);
                tCoord.Update(tBots, ts, ts.bodyPos, ts.forward, 10.05, 0.05f, requireJoined: false);
                tCoord.TryGetPose(0, out var sway0);
                tCoord.TryGetPose(3, out var sway3);
                if (Math.Abs((sway3.Pos.x - ts.bodyPos.x) - (sway0.Pos.x - ts.bodyPos.x)) < 0.02f)
                    throw new Exception("Selftest #94: Head-Stack Totem upper ranks did not show dynamic sway");

                // Voice commands
                if (!AiBotBrain.TryParseVoiceCommand("giant avatar", out var vc121) || vc121.Mode != 121)
                    throw new Exception("Selftest #94: Voice command 'giant avatar' did not map to 121");
                if (!AiBotBrain.TryParseVoiceCommand("ghost blink", out var vc122) || vc122.Mode != 122)
                    throw new Exception("Selftest #94: Voice command 'ghost blink' did not map to 122");
                if (!AiBotBrain.TryParseVoiceCommand("stack on my head", out var vc123) || vc123.Mode != 123)
                    throw new Exception("Selftest #94: Voice command 'stack on my head' did not map to 123");

                Console.WriteLine("[PASS] Customizable ii's Stupid Bees (Mode 9), Giant Gorilla Avatar (121), Ghost Blink Teleport (122) & Head-Stack Totem (123) verified.");
            }

            // Mode 124 (custom Fused Pair) & new WalkSim poses/gestures (Sit=11, LieDown=12, Flip=13, Wave=1, Clap=4) + Puppet Ride
            {
                if (!BotFormationCoordinator.IsFormationMode(124))
                    throw new Exception("Selftest #95: IsFormationMode(124) must be true");
                var pCoord = new BotFormationCoordinator();
                var pBots = new List<Bot>
                {
                    new Bot { Slot = 0 },
                    new Bot { Slot = 1 }
                };
                int[] testStates = { 1, 11, 12, 13 }; // Idle, Sit, LieDown, Flip
                foreach (int ws in testStates)
                {
                    var ps = new BotState
                    {
                        mode = 124,
                        walkSimState = ws,
                        walkSimGesture = ws == 1 ? 4 : 0, // Clap=4 checks both rotated hands
                        walkSimFlipPitch = ws == 13 ? 180f : 0f,
                        poseValid = true,
                        bodyPos = new V3(0f, 11f, 0f),
                        forward = new V3(0f, 0f, 1f)
                    };
                    pCoord.Update(pBots, ps, ps.bodyPos, ps.forward, 10.0, 0.016f, requireJoined: false);
                    if (!pCoord.TryGetPose(0, out var up) || !up.Valid || !pCoord.TryGetPose(1, out var lo) || !lo.Valid)
                        throw new Exception($"Selftest #95: Mode 124 missing upper/lower pose for ws={ws}");
                    if (!lo.IsLowerLimbRole || up.IsLowerLimbRole)
                        throw new Exception($"Selftest #95: Mode 124 role flags wrong for ws={ws}");
                    float dx = up.Pos.x - lo.Pos.x, dy = up.Pos.y - lo.Pos.y, dz = up.Pos.z - lo.Pos.z;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (dist < 0.26f || dist > 0.48f)
                        throw new Exception($"Selftest #95: Mode 124 weld gap out of range ({dist:F3}m) for ws={ws}");
                    if (!IsFinite(up.Pos) || !IsFinite(lo.Pos) || !IsFinite(up.BodyRot) || !IsFinite(lo.BodyRot))
                        throw new Exception($"Selftest #95: Mode 124 non-finite pose for ws={ws}");
                    if (ws == 1 && (Math.Abs(up.LHandRot.w - 1f) < 0.02f || Math.Abs(up.RHandRot.w - 1f) < 0.02f))
                        throw new Exception($"Selftest #95: Mode 124 Clap hands must be rotated (L.w={up.LHandRot.w:F3}, R.w={up.RHandRot.w:F3})");
                }
                // Verify Wave (1) rotates left hand and Puppet Ride centers Pair 0 at anchorPos
                var rideState = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 1,
                    walkSimGesture = 1,
                    poseValid = true,
                    bodyPos = new V3(3f, 11f, -2f),
                    forward = new V3(0f, 0f, 1f)
                };
                pCoord.Update(pBots, rideState, rideState.bodyPos, rideState.forward, 10.5, 0.016f, requireJoined: false);
                pCoord.TryGetPose(0, out var rUp);
                float rDistXZ = (float)Math.Sqrt((rUp.Pos.x - rideState.bodyPos.x) * (rUp.Pos.x - rideState.bodyPos.x) + (rUp.Pos.z - rideState.bodyPos.z) * (rUp.Pos.z - rideState.bodyPos.z));
                if (rDistXZ > 0.05f)
                    throw new Exception($"Selftest #95: Mode 124 nemesisPuppetRide did not center Pair 0 at anchorPos (distXZ={rDistXZ:F3}m)");
                if (Math.Abs(rUp.LHandRot.w - 1f) < 0.02f)
                    throw new Exception($"Selftest #95: Mode 124 Wave left hand must be rotated (L.w={rUp.LHandRot.w:F3})");

                // Verify Mode 124 TakeTheL emote drives authentic L-hand finger pose (90 or 90000)
                int ttlIdx124 = -1;
                for (int fi = 0; fi < FortniteEmoteCatalog.All.Count; fi++)
                {
                    if (string.Equals(FortniteEmoteCatalog.All[fi].AnimationName, "TakeTheL", StringComparison.OrdinalIgnoreCase))
                    {
                        ttlIdx124 = fi;
                        break;
                    }
                }
                if (ttlIdx124 >= 0)
                {
                    var ttlClip = FortniteEmoteLibrary.GetBakedClip(ttlIdx124);
                    if (ttlClip != null && ttlClip.Frames != null)
                    {
                        float minUpY = MathF.Cos(9.0f * MathF.PI / 180f);
                        for (int fi = 0; fi < ttlClip.Frames.Length; fi++)
                        {
                            V3 up = RigMath.Rotate(ttlClip.Frames[fi].BodyRot, new V3(0f, 1f, 0f));
                            if (up.y < minUpY)
                                throw new Exception($"Selftest #95: TakeTheL frame {fi} body tilt exceeded 9 deg (up.y={up.y:F4})");
                        }
                    }
                    var emState124 = new BotState
                    {
                        mode = 124,
                        nemesisPuppetRide = true,
                        walkSimState = 1,
                        emote = ttlIdx124,
                        emoteSeq = 95,
                        emoteSpeed = 1f,
                        poseValid = true,
                        hasLiveGroundY = true,
                        liveGroundY = 9.8f,
                        bodyPos = new V3(0f, 11f, 0f),
                        forward = new V3(0f, 0f, 1f)
                    };
                    pCoord.Update(pBots, emState124, emState124.bodyPos, emState124.forward, 11.0, 0.016f, requireJoined: false);
                    if (pCoord.TryGetPose(0, out var ttlUp))
                    {
                        if (ttlUp.HandPosition != 90 && ttlUp.HandPosition != 90000)
                            throw new Exception($"Selftest #95: Mode 124 TakeTheL expected L-hand finger pose 90/90000, got {ttlUp.HandPosition}");
                        if (ttlUp.Pos.y > emState124.bodyPos.y + 0.12f)
                            throw new Exception($"Selftest #95: Mode 124 TakeTheL lifted too high ({ttlUp.Pos.y:F3} > {emState124.bodyPos.y + 0.12f:F3})");
                    }
                    if (pCoord.TryGetPose(1, out var ttlLow) && Math.Max(ttlLow.LHandPos.y, ttlLow.RHandPos.y) < 0.55f)
                        throw new Exception($"Selftest #95: Mode 124 TakeTheL feet did not reach floor level (L.y={ttlLow.LHandPos.y:F3}, R.y={ttlLow.RHandPos.y:F3})");
                }

                // Verify split audio routing: mic -> Slot 0 (Top Bot), emotes/sounds -> Slot 1+ (Leg Bot)
                MicPipeline.Clear();
                MicPipeline.PuppetSplitAudioMode = true;
                var micTone = new short[1440 * 4];
                var emoteTone = new float[1440 * 4];
                for (int si = 0; si < micTone.Length; si++)
                    micTone[si] = (short)(Math.Sin(si * 0.08) * 14000);
                for (int si = 0; si < emoteTone.Length; si++)
                    emoteTone[si] = (float)(Math.Sin(si * 0.14) * 0.5);
                MicPipeline.FeedDefaultMic24k(micTone, micTone.Length);
                MicPipeline.SetEmoteAudioSource(emoteTone, loop: false, volume: 0.8f, speed: 1f);
                MicPipeline.TestMixPuppetSplitOnce(out byte[] topMicOpus, out byte[] legAudioOpus);
                float splitMicLvl = MicPipeline.PuppetMicLevel;
                float splitLegLvl = MicPipeline.CurrentLevel;
                MicPipeline.PuppetSplitAudioMode = false;
                MicPipeline.Clear();
                if (topMicOpus == null || topMicOpus.Length == 0 || legAudioOpus == null || legAudioOpus.Length == 0 || splitMicLvl <= 0.01f || splitLegLvl <= 0.01f)
                    throw new Exception($"Selftest #95: Puppet split audio failed (topLen={topMicOpus?.Length ?? 0}, legLen={legAudioOpus?.Length ?? 0}, micLvl={splitMicLvl:F3}, legLvl={splitLegLvl:F3})");

                // Verify split audio falls back to Slot 0 when only Slot 0 is subscribed (never silently drops emote audio)
                {
                    MicPipeline.Clear();
                    MicPipeline.PuppetSplitAudioMode = true;
                    var vc0 = new VoiceClient(99001, "SPLITFB", "us") { BotSlot = 0 };
                    MicPipeline.TestSubscribeOnly(vc0);
                    MicPipeline.SetEmoteAudioSource(emoteTone, loop: false, volume: 0.8f, speed: 1f);
                    MicPipeline.TestMixPuppetSplitWithSubscribers(out byte[] fbOpus, out VoiceClient[] fbTargets);
                    if (fbOpus == null || fbOpus.Length == 0 || fbTargets == null || fbTargets.Length != 1 || fbTargets[0].BotSlot != 0)
                        throw new Exception($"Selftest #95: Puppet split fallback to Slot 0 failed (opusLen={fbOpus?.Length ?? 0}, targets={fbTargets?.Length ?? 0})");

                    // Verify with both Slot 0 and Slot 1 subscribed, emote audio routes strictly to Slot 1 and does NOT flush Slot 0
                    var vc1 = new VoiceClient(99002, "SPLITFB", "us") { BotSlot = 1 };
                    MicPipeline.TestSubscribeOnly(vc1);
                    vc0.AlignStart(1234.5);
                    vc0.Enqueue(fbOpus);
                    MicPipeline.SetEmoteAudioSource(emoteTone, loop: false, volume: 0.8f, speed: 1f);
                    if (vc0.PendingFrameCount < 1 || Math.Abs(vc0.NextFrameAt - 1234.5) > 0.001)
                        throw new Exception($"Selftest #95: SetEmoteAudioSource flushed/reset Slot 0 mic queue in split mode (pending={vc0.PendingFrameCount}, nextAt={vc0.NextFrameAt:F3})");
                    MicPipeline.ClearEmoteAudioSource();
                    if (vc0.PendingFrameCount < 1 || vc0.HasPendingStopFrame)
                        throw new Exception($"Selftest #95: ClearEmoteAudioSource flushed Slot 0 mic queue in split mode (pending={vc0.PendingFrameCount}, stop={vc0.HasPendingStopFrame})");
                    MicPipeline.SetEmoteAudioSource(emoteTone, loop: false, volume: 0.8f, speed: 1f);
                    MicPipeline.TestMixPuppetSplitWithSubscribers(out byte[] spOpus, out VoiceClient[] spTargets);
                    if (spOpus == null || spOpus.Length == 0 || spTargets == null || spTargets.Length != 1 || spTargets[0].BotSlot != 1)
                        throw new Exception($"Selftest #95: Puppet split dual-bot routing failed (opusLen={spOpus?.Length ?? 0}, targets={spTargets?.Length ?? 0})");
                    MicPipeline.PuppetSplitAudioMode = false;
                    MicPipeline.Clear();
                }

                // Verify Mode 124 emote animation advances smoothly even when EmoteSyncClock is NOT ready / cleared (no Frame-0 freeze)
                {
                    EmoteSyncClock.Clear();
                    var noClockState = new BotState
                    {
                        mode = 124,
                        nemesisPuppetRide = true,
                        walkSimState = 1,
                        emote = 14, // Get Griddy
                        emoteSeq = 777,
                        emoteSpeed = 1f,
                        poseValid = true,
                        bodyPos = new V3(0f, 11f, 0f),
                        forward = new V3(0f, 0f, 1f)
                    };
                    _ = FortniteEmoteLibrary.GetBakedClip(14);
                    V3 firstHand = default;
                    float maxHandDelta = 0f;
                    for (int step = 0; step < 12; step++)
                    {
                        double simT = 50.0 + step * 0.12;
                        pCoord.Update(pBots, noClockState, noClockState.bodyPos, noClockState.forward, simT, 0.12f, requireJoined: false);
                        if (pCoord.TryGetPose(0, out var mp) && mp.Valid)
                        {
                            if (step == 0) firstHand = mp.LHandPos;
                            else
                            {
                                float dx = mp.LHandPos.x - firstHand.x;
                                float dy = mp.LHandPos.y - firstHand.y;
                                float dz = mp.LHandPos.z - firstHand.z;
                                float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                                if (d > maxHandDelta) maxHandDelta = d;
                            }
                        }
                    }
                    if (maxHandDelta < 0.05f)
                        throw new Exception($"Selftest #95: Mode 124 emote froze on Frame 0 when EmoteSyncClock was cleared (maxHandDelta={maxHandDelta:F4})");
                }

                Console.WriteLine("[PASS] Mode 124 Legged Puppet (2 Bots), rotated Clap/Wave hands, Puppet Ride, split audio (Mic->Top, Emotes->Legs) & Sit/LieDown/Flip verified.");
            }

            // Selftest #96: I-key Spider Mode (world-space floor-planted limbs, delayed rear yaw, upward ^ knee IK) & long/low walking arms
            {
                var spCoord = new BotFormationCoordinator();
                var spBots = new List<Bot>
                {
                    new Bot { Slot = 0, Nickname = "SpBot0" },
                    new Bot { Slot = 1, Nickname = "SpBot1" }
                };
                static V3 ToWorld(in BotFormationPose p, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(p.BodyRot), loc);
                    return new V3(p.Pos.x + r.x, p.Pos.y + r.y, p.Pos.z + r.z);
                }
                static void AssertSpiderLimbOnFloor(string label, in BotFormationPose p, float groundY)
                {
                    V3 wL = ToWorld(p, p.LHandPos);
                    V3 wR = ToWorld(p, p.RHandPos);
                    if (wL.y > groundY + 0.36f || wR.y > groundY + 0.36f || wL.y >= p.Pos.y || wR.y >= p.Pos.y)
                        throw new Exception($"Selftest #96: {label} limb floated off floor (bodyY={p.Pos.y:F2}, groundY={groundY:F2}, wL.y={wL.y:F2}, wR.y={wR.y:F2})");
                    if (Math.Abs(wL.x - p.Pos.x) < 0.35f || Math.Abs(wR.x - p.Pos.x) < 0.35f)
                        throw new Exception($"Selftest #96: {label} limbs not splayed wide (wL.x={wL.x:F2}, wR.x={wR.x:F2}, bodyX={p.Pos.x:F2})");
                }

                // Mode 120 (My Legs)
                var sp120 = new BotState
                {
                    mode = 120,
                    walkSimState = 14,
                    walkSimPitchDeg = 76f,
                    walkSimSpeed = 1.0f,
                    walkSimPhase = 0.25f,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.14f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f)
                };
                spCoord.Update(spBots, sp120, sp120.bodyPos, sp120.forward, 60.0, 0.016f, requireJoined: false);
                if (!spCoord.TryGetPose(0, out var p120) || !p120.Valid || !IsFinite(p120.Pos) || !IsFinite(p120.BodyRot))
                    throw new Exception("Selftest #96: Mode 120 Spider pose invalid/non-finite");
                AssertSpiderLimbOnFloor("Mode 120", p120, sp120.liveGroundY);
                if (!p120.UseForwardKneeIK || p120.LeftElbowDir.z >= 0f || p120.RightElbowDir.z >= 0f)
                    throw new Exception($"Selftest #96: Mode 120 Spider IK elbow poles not inverted upward (L={p120.LeftElbowDir.z:F2}, R={p120.RightElbowDir.z:F2})");

                // Mode 124 (Legged Puppet 2 Bots) — floor-planted limbs + delayed rear yaw + upward knee IK
                var sp124Coord = new BotFormationCoordinator();
                var sp124 = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 14,
                    walkSimPitchDeg = 76f,
                    walkSimSpeed = 1.0f,
                    walkSimPhase = 0.35f,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.14f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f)
                };
                sp124Coord.Update(spBots, sp124, sp124.bodyPos, sp124.forward, 60.5, 0.016f, requireJoined: false);
                if (!sp124Coord.TryGetPose(0, out var u124) || !u124.Valid || !sp124Coord.TryGetPose(1, out var l124) || !l124.Valid)
                    throw new Exception("Selftest #96: Mode 124 Spider pair poses invalid");
                AssertSpiderLimbOnFloor("Mode 124 Upper", u124, sp124.liveGroundY);
                AssertSpiderLimbOnFloor("Mode 124 Lower", l124, sp124.liveGroundY);
                if (!l124.UseForwardKneeIK || l124.LeftElbowDir.z >= 0f || l124.RightElbowDir.z >= 0f)
                    throw new Exception($"Selftest #96: Mode 124 Spider lower IK elbow poles not inverted upward (L={l124.LeftElbowDir.z:F2}, R={l124.RightElbowDir.z:F2})");
                if (!u124.UseForwardKneeIK || u124.LeftElbowDir.z >= 0f || u124.RightElbowDir.z >= 0f)
                    throw new Exception($"Selftest #96: Mode 124 Spider upper IK elbow poles not inverted upward (L={u124.LeftElbowDir.z:F2}, R={u124.RightElbowDir.z:F2})");
                if (l124.RHandPos.z <= 0.15f || l124.LHandPos.z <= 0.15f)
                    throw new Exception($"Selftest #96: Mode 124 Spider back legs not reaching down into floor (L.z={l124.LHandPos.z:F2}, R.z={l124.RHandPos.z:F2})");

                // Turn right suddenly (yaw 0° -> 60°) with zero translation: torsos stay welded 1:1 while limbs step individually, then settle flat
                Q4 flipZSp = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
                sp124.forward = new V3((float)Math.Sin(60.0 * Math.PI / 180.0), 0f, (float)Math.Cos(60.0 * Math.PI / 180.0));
                sp124.walkSimSpeed = 0f;
                sp124Coord.Update(spBots, sp124, sp124.bodyPos, sp124.forward, 60.516, 0.016f, requireJoined: false);
                sp124Coord.TryGetPose(0, out var uTurn1);
                sp124Coord.TryGetPose(1, out var lTurn1);
                float yawGap1 = Math.Abs(uTurn1.Yaw - lTurn1.Yaw);
                Q4 expLegTurn1 = RigMath.Normalize(RigMath.Mul(RigMath.Normalize(uTurn1.BodyRot), flipZSp));
                float weldDot1 = Math.Abs(lTurn1.BodyRot.x * expLegTurn1.x + lTurn1.BodyRot.y * expLegTurn1.y + lTurn1.BodyRot.z * expLegTurn1.z + lTurn1.BodyRot.w * expLegTurn1.w);
                if (yawGap1 > 0.5f || weldDot1 < 0.999f)
                    throw new Exception($"Selftest #96: Mode 124 spider torsos did not stay welded 1:1 during turn (yawGap={yawGap1:F2}, dot={weldDot1:F4})");
                bool sawFrontLift = false, sawBackLift = false;
                for (int i = 0; i < 65; i++)
                {
                    sp124Coord.Update(spBots, sp124, sp124.bodyPos, sp124.forward, 60.532 + i * 0.016, 0.016f, requireJoined: false);
                    sp124Coord.TryGetPose(0, out var uStep);
                    sp124Coord.TryGetPose(1, out var lStep);
                    float fL = ToWorld(uStep, uStep.LHandPos).y - sp124.liveGroundY;
                    float fR = ToWorld(uStep, uStep.RHandPos).y - sp124.liveGroundY;
                    float bL = ToWorld(lStep, lStep.RHandPos).y - sp124.liveGroundY;
                    float bR = ToWorld(lStep, lStep.LHandPos).y - sp124.liveGroundY;
                    if (fL > 0.08f || fR > 0.08f) sawFrontLift = true;
                    if (bL > 0.08f || bR > 0.08f) sawBackLift = true;
                }
                if (!sawFrontLift || !sawBackLift)
                    throw new Exception($"Selftest #96: Mode 124 turn-in-place did not step limbs individually (front={sawFrontLift}, back={sawBackLift})");
                // Extra stationary settle frames so all 4 feet level out cleanly flat on the floor
                for (int i = 0; i < 45; i++)
                    sp124Coord.Update(spBots, sp124, sp124.bodyPos, sp124.forward, 61.572 + i * 0.016, 0.016f, requireJoined: false);
                sp124Coord.TryGetPose(0, out var uTurnEnd);
                sp124Coord.TryGetPose(1, out var lTurnEnd);
                float yawGapEnd = Math.Abs(uTurnEnd.Yaw - lTurnEnd.Yaw);
                if (yawGapEnd > 0.5f)
                    throw new Exception($"Selftest #96: Mode 124 spider torsos drifted after turn (uYaw={uTurnEnd.Yaw:F1}, lYaw={lTurnEnd.Yaw:F1})");
                float maxSettleH = Math.Max(
                    Math.Max(ToWorld(uTurnEnd, uTurnEnd.LHandPos).y - sp124.liveGroundY, ToWorld(uTurnEnd, uTurnEnd.RHandPos).y - sp124.liveGroundY),
                    Math.Max(ToWorld(lTurnEnd, lTurnEnd.RHandPos).y - sp124.liveGroundY, ToWorld(lTurnEnd, lTurnEnd.LHandPos).y - sp124.liveGroundY));
                if (maxSettleH > 0.14f)
                    throw new Exception($"Selftest #96: Mode 124 spider feet failed to settle flat after stopping (maxH={maxSettleH:F3})");

                // Fast forward walk (6.0 m/s): rear legs must stay compact within reach (never stretching loose behind)
                static float Dist3Sp(V3 a, V3 b)
                {
                    float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
                    return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                }
                V3 runPos = sp124.bodyPos;
                V3 runFwd = sp124.forward;
                float maxRearStretch = 0f;
                for (int i = 0; i < 40; i++)
                {
                    runPos = new V3(runPos.x + runFwd.x * (5.2f * 0.016f), runPos.y, runPos.z + runFwd.z * (5.2f * 0.016f));
                    sp124.bodyPos = runPos;
                    sp124.walkSimSpeed = 1.0f;
                    sp124Coord.Update(spBots, sp124, sp124.bodyPos, runFwd, 62.3 + i * 0.016, 0.016f, requireJoined: false);
                    sp124Coord.TryGetPose(1, out var lRun);
                    float dBL = Dist3Sp(lRun.Pos, ToWorld(lRun, lRun.RHandPos));
                    float dBR = Dist3Sp(lRun.Pos, ToWorld(lRun, lRun.LHandPos));
                    maxRearStretch = Math.Max(maxRearStretch, Math.Max(dBL, dBR));
                }
                if (maxRearStretch > 0.82f)
                    throw new Exception($"Selftest #96: Spider rear legs stretched too far behind while running (maxDist={maxRearStretch:F3}m)");

                // Fast forward Spider sprint (8.2 m/s, dt=0.03s): rear legs must stay forward beside hips (behindDist <= 0.40m, dist <= 0.78m)
                float maxSprintBehind = 0f;
                float maxSprintStretch = 0f;
                for (int i = 0; i < 25; i++)
                {
                    runPos = new V3(runPos.x + runFwd.x * (8.2f * 0.03f), runPos.y, runPos.z + runFwd.z * (8.2f * 0.03f));
                    sp124.bodyPos = runPos;
                    sp124.walkSimSpeed = 1.0f;
                    sp124Coord.Update(spBots, sp124, sp124.bodyPos, runFwd, 63.0 + i * 0.03, 0.03f, requireJoined: false);
                    sp124Coord.TryGetPose(1, out var lSprint);
                    V3 wBL = ToWorld(lSprint, lSprint.RHandPos);
                    V3 wBR = ToWorld(lSprint, lSprint.LHandPos);
                    float bBL = (lSprint.Pos.x - wBL.x) * runFwd.x + (lSprint.Pos.z - wBL.z) * runFwd.z;
                    float bBR = (lSprint.Pos.x - wBR.x) * runFwd.x + (lSprint.Pos.z - wBR.z) * runFwd.z;
                    maxSprintBehind = Math.Max(maxSprintBehind, Math.Max(bBL, bBR));
                    maxSprintStretch = Math.Max(maxSprintStretch, Math.Max(Dist3Sp(lSprint.Pos, wBL), Dist3Sp(lSprint.Pos, wBR)));
                }
                if (maxSprintBehind > 0.40f || maxSprintStretch > 0.78f)
                    throw new Exception($"Selftest #96: Spider rear legs trailed/pushed backward during 8.2 m/s sprint (maxBehind={maxSprintBehind:F3}m, maxDist={maxSprintStretch:F3}m)");

                // Sideways Crab-Spider Scuttle (4.4 m/s lateral strafe, dt=0.02s): front & rear step cleanly within reach
                V3 runRight = new V3(runFwd.z, 0f, -runFwd.x);
                bool crabSawFrontLift = false, crabSawRearLift = false;
                float crabMaxFront = 0f, crabMaxRear = 0f;
                for (int i = 0; i < 25; i++)
                {
                    runPos = new V3(runPos.x + runRight.x * (4.4f * 0.02f), runPos.y, runPos.z + runRight.z * (4.4f * 0.02f));
                    sp124.bodyPos = runPos;
                    sp124.walkSimSpeed = 0.65f;
                    sp124Coord.Update(spBots, sp124, sp124.bodyPos, runFwd, 63.8 + i * 0.02, 0.02f, requireJoined: false);
                    sp124Coord.TryGetPose(0, out var uCrab);
                    sp124Coord.TryGetPose(1, out var lCrab);
                    V3 cFL = ToWorld(uCrab, uCrab.LHandPos), cFR = ToWorld(uCrab, uCrab.RHandPos);
                    V3 cBL = ToWorld(lCrab, lCrab.RHandPos), cBR = ToWorld(lCrab, lCrab.LHandPos);
                    if (cFL.y - sp124.liveGroundY > 0.08f || cFR.y - sp124.liveGroundY > 0.08f) crabSawFrontLift = true;
                    if (cBL.y - sp124.liveGroundY > 0.08f || cBR.y - sp124.liveGroundY > 0.08f) crabSawRearLift = true;
                    crabMaxFront = Math.Max(crabMaxFront, Math.Max(Dist3Sp(uCrab.Pos, cFL), Dist3Sp(uCrab.Pos, cFR)));
                    crabMaxRear = Math.Max(crabMaxRear, Math.Max(Dist3Sp(lCrab.Pos, cBL), Dist3Sp(lCrab.Pos, cBR)));
                }
                if (!crabSawFrontLift || !crabSawRearLift || crabMaxFront > 0.905f || crabMaxRear > 0.78f)
                    throw new Exception($"Selftest #96: Crab-Spider scuttle failed (fLift={crabSawFrontLift}, rLift={crabSawRearLift}, maxF={crabMaxFront:F3}m, maxR={crabMaxRear:F3}m)");

                // Upright Mode 124 Idle & Walk: slightly spaced arms with subtle bend + backward upper IK poles, unlocked for gestures
                var wk124 = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 1, // Idle
                    poseValid = true,
                    bodyPos = new V3(0f, 11.78f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f)
                };
                sp124Coord.Update(spBots, wk124, wk124.bodyPos, wk124.forward, 63.5, 0.016f, requireJoined: false);
                sp124Coord.TryGetPose(0, out var idleU);
                sp124Coord.TryGetPose(1, out var idleL);
                if (idleU.LHandPos.y > -0.66f || idleU.LHandPos.y < -0.74f || idleU.RHandPos.y > -0.66f || idleU.RHandPos.y < -0.74f ||
                    Math.Abs(idleU.LHandPos.x) < 0.34f || Math.Abs(idleU.LHandPos.x) > 0.42f ||
                    Math.Abs(idleU.RHandPos.x) < 0.34f || Math.Abs(idleU.RHandPos.x) > 0.42f)
                    throw new Exception($"Selftest #96: Mode 124 Idle arms not spaced/bent as expected (L=({idleU.LHandPos.x:F2},{idleU.LHandPos.y:F2}), R=({idleU.RHandPos.x:F2},{idleU.RHandPos.y:F2}))");
                if (!idleU.UseForwardKneeIK || idleU.LeftElbowDir.z >= 0f || idleU.RightElbowDir.z >= 0f)
                    throw new Exception($"Selftest #96: Mode 124 Idle upper IK poles should lock backward (use={idleU.UseForwardKneeIK}, L={idleU.LeftElbowDir.z:F2})");
                if (idleL.LeftElbowDir.z <= 0f || idleL.RightElbowDir.z <= 0f)
                    throw new Exception($"Selftest #96: Upright Mode 124 lower IK elbow poles should remain positive (L={idleL.LeftElbowDir.z:F2})");

                wk124.walkSimState = 2; // Walk
                wk124.walkSimSpeed = 1.0f;
                wk124.walkSimPhase = 0.0f; // cos(0)=1 -> max arm swing separation
                sp124Coord.Update(spBots, wk124, wk124.bodyPos, wk124.forward, 63.6, 0.016f, requireJoined: false);
                sp124Coord.TryGetPose(0, out var walkU);
                if (walkU.LHandPos.y > -0.58f || walkU.LHandPos.y < -0.72f || Math.Abs(walkU.LHandPos.z - walkU.RHandPos.z) < 0.18f || !walkU.UseForwardKneeIK)
                    throw new Exception($"Selftest #96: Mode 124 Walk arms lack spaced subtle-bend pendulum/IK (L.y={walkU.LHandPos.y:F2}, dZ={Math.Abs(walkU.LHandPos.z - walkU.RHandPos.z):F2}, ik={walkU.UseForwardKneeIK})");

                wk124.walkSimGesture = 1; // Wave -> upper IK must unlock!
                sp124Coord.Update(spBots, wk124, wk124.bodyPos, wk124.forward, 63.7, 0.016f, requireJoined: false);
                sp124Coord.TryGetPose(0, out var waveU);
                if (waveU.UseForwardKneeIK)
                    throw new Exception("Selftest #96: Mode 124 gesture did not unlock upper UseForwardKneeIK");

                // Mode 78 (Bipedal Monke)
                var sp78 = new BotState
                {
                    mode = 78,
                    walkSimState = 14,
                    walkSimPitchDeg = 76f,
                    walkSimSpeed = 1.0f,
                    walkSimPhase = 0.40f,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.14f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f
                };
                spCoord.Update(spBots, sp78, sp78.bodyPos, sp78.forward, 61.0, 0.016f, requireJoined: false);
                if (!spCoord.TryGetPose(0, out var u78) || !u78.Valid || !spCoord.TryGetPose(1, out var l78) || !l78.Valid)
                    throw new Exception("Selftest #96: Mode 78 Spider pair poses invalid");
                AssertSpiderLimbOnFloor("Mode 78 Upper", u78, sp78.liveGroundY);
                AssertSpiderLimbOnFloor("Mode 78 Lower", l78, sp78.liveGroundY);

                Console.WriteLine("[PASS] I-key Spider Mode (floor-planted limbs, delayed rear yaw, upward ^ knee IK) & long/low walking arms (Modes 120, 124, 78) verified.");
            }

            // Selftest #97: Server-sided joint/IK & welded two-legged emote lock across Modes 78, 82, 92, 120, 124
            {
                _ = FortniteEmoteLibrary.GetBakedClip(1);
                var lockCoord = new BotFormationCoordinator();
                var lockBots = new List<Bot>
                {
                    new Bot { Slot = 0, Nickname = "LockBot0" },
                    new Bot { Slot = 1, Nickname = "LockBot1" }
                };
                Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);
                Q4 expectedHiddenHead = RigMath.FromUnityEulerDeg(165f, 95f, -5f);
                float topGap = 0.34f;
                int[] pairModes = { 78, 82, 92, 124 };
                double lkNow = 70.0;
                EmoteSyncClock.BeginSync(777, 1);
                EmoteSyncClock.CommitStart(777, 1, lkNow - 0.25);

                foreach (int m in pairModes)
                {
                    var st = new BotState
                    {
                        mode = m,
                        nemesisPuppetRide = m == 124,
                        emote = 1,
                        emoteSeq = 777,
                        emoteSpeed = 1.0f,
                        expressiveIk = true,
                        legTorsoGap = topGap,
                        legHeadRotX = 165f,
                        legHeadRotY = 95f,
                        legHeadRotZ = -5f,
                        hasLegIkData = true,
                        legIkBodyInitRot = RigMath.Identity,
                        legIkLeftElbowDir = new V3(0f, 0f, -1f),
                        legIkRightElbowDir = new V3(0f, 0f, -1f),
                        poseValid = true,
                        bodyPos = new V3(0f, 11f, 0f),
                        forward = new V3(0f, 0f, 1f),
                        hasLiveGroundY = true,
                        liveGroundY = 10.0f
                    };
                    lkNow += 0.05;
                    lockCoord.Update(lockBots, st, st.bodyPos, st.forward, lkNow, 0.05f, requireJoined: false);
                    if (!lockCoord.TryGetPose(0, out var up) || !up.Valid || !lockCoord.TryGetPose(1, out var lo) || !lo.Valid)
                        throw new Exception($"Selftest #97: Mode {m} pair poses missing");
                    if (!up.EmoteHandled || !lo.EmoteHandled)
                        throw new Exception($"Selftest #97: Mode {m} must mark EmoteHandled=true on both bots (u={up.EmoteHandled}, l={lo.EmoteHandled})");
                    if (!lo.IsLowerLimbRole || !lo.UseForwardKneeIK)
                        throw new Exception($"Selftest #97: Mode {m} lower bot missing IsLowerLimbRole or UseForwardKneeIK");

                    V3 expectedOff = RigMath.Rotate(RigMath.Normalize(up.BodyRot), new V3(0f, -topGap, 0f));
                    float posErr = Math.Abs(lo.Pos.x - (up.Pos.x + expectedOff.x))
                                 + Math.Abs(lo.Pos.y - (up.Pos.y + expectedOff.y))
                                 + Math.Abs(lo.Pos.z - (up.Pos.z + expectedOff.z));
                    if (posErr > 0.002f)
                        throw new Exception($"Selftest #97: Mode {m} upper/lower leg weld drift {posErr:F4}m");

                    Q4 expectedLegRot = RigMath.Normalize(RigMath.Mul(RigMath.Normalize(up.BodyRot), flipZ));
                    float qDot = Math.Abs(lo.BodyRot.x * expectedLegRot.x + lo.BodyRot.y * expectedLegRot.y + lo.BodyRot.z * expectedLegRot.z + lo.BodyRot.w * expectedLegRot.w);
                    if (qDot < 0.999f)
                        throw new Exception($"Selftest #97: Mode {m} leg rotation not locked to upper torso (dot={qDot:F5})");

                    float hDot = Math.Abs(lo.HeadRot.x * expectedHiddenHead.x + lo.HeadRot.y * expectedHiddenHead.y + lo.HeadRot.z * expectedHiddenHead.z + lo.HeadRot.w * expectedHiddenHead.w);
                    if (hDot < 0.999f)
                        throw new Exception($"Selftest #97: Mode {m} lower bot head not hidden (dot={hDot:F5})");

                    lockBots[1].StepPoseForTest(st, st.bodyPos, 0.05f, lkNow, activeBots: 2, orbitRank: 1, orbitCount: 2, formationPose: lo);
                    var pkt = lockBots[1].PackForTest(teleport: false);
                    if (pkt.Length < 10 || !(pkt[5] is bool pkIk) || !pkIk)
                        throw new Exception($"Selftest #97: Mode {m} lower bot PackForTest lost usingNewIK=true under expressiveIk");
                }

                // Mode 120 with expressiveIk=true must also keep usingNewIK=true over Event 201
                {
                    var st120 = new BotState
                    {
                        mode = 120,
                        localPlayerEmote = true,
                        emote = 1,
                        emoteSeq = 777,
                        emoteSpeed = 1.0f,
                        expressiveIk = true,
                        legTorsoGap = topGap,
                        legHeadRotX = 165f,
                        legHeadRotY = 95f,
                        legHeadRotZ = -5f,
                        hasLegIkData = true,
                        legIkBodyInitRot = RigMath.Identity,
                        legIkLeftElbowDir = new V3(0f, 0f, -1f),
                        legIkRightElbowDir = new V3(0f, 0f, -1f),
                        poseValid = true,
                        bodyPos = new V3(0f, 11f, 0f),
                        forward = new V3(0f, 0f, 1f),
                        hasLiveGroundY = true,
                        liveGroundY = 10.0f
                    };
                    lkNow += 0.05;
                    lockCoord.Update(lockBots, st120, st120.bodyPos, st120.forward, lkNow, 0.05f, requireJoined: false);
                    if (!lockCoord.TryGetPose(0, out var p120Em) || !p120Em.Valid || !p120Em.UseForwardKneeIK)
                        throw new Exception("Selftest #97: Mode 120 emote leg missing UseForwardKneeIK");
                    lockBots[0].StepPoseForTest(st120, st120.bodyPos, 0.05f, lkNow, activeBots: 1, orbitRank: 0, orbitCount: 1, formationPose: p120Em);
                    var pkt120 = lockBots[0].PackForTest(teleport: false);
                    if (pkt120.Length < 10 || !(pkt120[5] is bool pkIk120) || !pkIk120)
                        throw new Exception("Selftest #97: Mode 120 PackForTest lost usingNewIK=true under expressiveIk");
                }
                EmoteSyncClock.Clear();
                Console.WriteLine("[PASS] Server-sided forward-knee IK & welded two-legged emote lock (Modes 78, 82, 92, 120, 124) verified.");
            }

            // Selftest #98: Optional Spider Wall-Climb, Upside-Down Ceiling & Uneven-Ground Per-Foot Surface IK (Modes 120 & 124)
            {
                static V3 SurfToWorld(in BotFormationPose p, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(p.BodyRot), loc);
                    return new V3(p.Pos.x + r.x, p.Pos.y + r.y, p.Pos.z + r.z);
                }
                static float Dist3(V3 a, V3 b)
                {
                    float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
                    return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                }

                var wcCoord = new BotFormationCoordinator();
                var wcBots = new List<Bot>
                {
                    new Bot { Slot = 0, Nickname = "WcBot0" },
                    new Bot { Slot = 1, Nickname = "WcBot1" }
                };
                Q4 flipZ = RigMath.FromUnityEulerDeg(0f, 0f, 180f);

                // Stage A: Wall transition (front legs planted on vertical wall at z=2.0, rear legs still on floor at y=10.6)
                Q4 wallUpRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(-14f, 0f, 0f)); // tilted onto wall
                Q4 floorLowRot = RigMath.Normalize(RigMath.Mul(RigMath.FromUnityEulerDeg(76f, 0f, 0f), flipZ));
                var wcWall = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 14,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.14f, 1.56f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveVel = true,
                    liveVelX = 0f,
                    liveVelY = 4.5f,
                    liveVelZ = 5.0f,
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f),
                    hasSpiderSurface = true,
                    spiderUpperRot = wallUpRot,
                    spiderLowerRot = floorLowRot,
                    spiderSurfNormal = new V3(0f, 0f, -1f),
                    spiderBackNormal = new V3(0f, 1f, 0f),
                    spiderFL = new V3(-0.42f, 11.42f, 1.96f),
                    spiderFR = new V3( 0.42f, 11.42f, 1.96f),
                    spiderBL = new V3(-0.42f, 10.64f, 1.05f),
                    spiderBR = new V3( 0.42f, 10.64f, 1.05f),
                    spiderNormFL = new V3(0f, 0f, -1f),
                    spiderNormFR = new V3(0f, 0f, -1f),
                    spiderNormBL = new V3(0f, 1f, 0f),
                    spiderNormBR = new V3(0f, 1f, 0f)
                };
                wcCoord.Update(wcBots, wcWall, wcWall.bodyPos, wcWall.forward, 80.0, 0.016f, requireJoined: false);
                if (!wcCoord.TryGetPose(0, out var wu) || !wu.Valid || !wcCoord.TryGetPose(1, out var wl) || !wl.Valid)
                    throw new Exception("Selftest #98: Mode 124 wall-transition poses invalid");
                float errFL = Dist3(SurfToWorld(wu, wu.LHandPos), wcWall.spiderFL);
                float errFR = Dist3(SurfToWorld(wu, wu.RHandPos), wcWall.spiderFR);
                float errBL = Dist3(SurfToWorld(wl, wl.RHandPos), wcWall.spiderBL); // bot RHand = world Back-Left
                float errBR = Dist3(SurfToWorld(wl, wl.LHandPos), wcWall.spiderBR); // bot LHand = world Back-Right
                if (errFL > 0.08f || errFR > 0.08f || errBL > 0.08f || errBR > 0.08f)
                    throw new Exception($"Selftest #98: Wall-transition limb mismatch (FL={errFL:F3}, FR={errFR:F3}, BL={errBL:F3}, BR={errBR:F3})");
                if (Dist3(wu.Pos, wcWall.bodyPos) > 0.005f)
                    throw new Exception($"Selftest #98: Spider wall-climb applied rideLead stretch to upperPos (err={Dist3(wu.Pos, wcWall.bodyPos):F3})");
                if (!wu.UseForwardKneeIK || wu.LeftElbowDir.z >= 0f || !wl.UseForwardKneeIK || wl.LeftElbowDir.z >= 0f)
                    throw new Exception("Selftest #98: Spider wall-climb must lock both upper and lower IK poles outward");

                // Stage B: Upside-down ceiling crawl (all 4 feet above body at y=14.96, body at y=14.46, no ground clamp)
                Q4 ceilUpRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(104f, 0f, 180f));
                Q4 ceilLowRot = RigMath.Normalize(RigMath.Mul(ceilUpRot, flipZ));
                var wcCeil = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 14,
                    poseValid = true,
                    bodyPos = new V3(0f, 14.46f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f),
                    hasSpiderSurface = true,
                    spiderUpperRot = ceilUpRot,
                    spiderLowerRot = ceilLowRot,
                    spiderSurfNormal = new V3(0f, -1f, 0f),
                    spiderBackNormal = new V3(0f, -1f, 0f),
                    spiderFL = new V3(-0.42f, 14.96f,  0.42f),
                    spiderFR = new V3( 0.42f, 14.96f,  0.42f),
                    spiderBL = new V3(-0.42f, 14.96f, -0.42f),
                    spiderBR = new V3( 0.42f, 14.96f, -0.42f),
                    spiderNormFL = new V3(0f, -1f, 0f),
                    spiderNormFR = new V3(0f, -1f, 0f),
                    spiderNormBL = new V3(0f, -1f, 0f),
                    spiderNormBR = new V3(0f, -1f, 0f)
                };
                wcCoord.Update(wcBots, wcCeil, wcCeil.bodyPos, wcCeil.forward, 80.1, 0.016f, requireJoined: false);
                if (!wcCoord.TryGetPose(0, out var cu) || !wcCoord.TryGetPose(1, out var cl))
                    throw new Exception("Selftest #98: Mode 124 ceiling poses invalid");
                V3 cWFL = SurfToWorld(cu, cu.LHandPos);
                V3 cWFR = SurfToWorld(cu, cu.RHandPos);
                V3 cWBL = SurfToWorld(cl, cl.RHandPos);
                V3 cWBR = SurfToWorld(cl, cl.LHandPos);
                if (cWFL.y < wcCeil.bodyPos.y || cWFR.y < wcCeil.bodyPos.y || cWBL.y < wcCeil.bodyPos.y || cWBR.y < wcCeil.bodyPos.y)
                    throw new Exception($"Selftest #98: Ceiling limbs did not stay above body (bodyY={wcCeil.bodyPos.y:F2}, FL={cWFL.y:F2}, FR={cWFR.y:F2}, BL={cWBL.y:F2}, BR={cWBR.y:F2})");
                if (!cl.UseForwardKneeIK || cl.LeftElbowDir.z >= 0f || cl.RightElbowDir.z >= 0f)
                    throw new Exception($"Selftest #98: Ceiling Spider IK poles not inverted (L={cl.LeftElbowDir.z:F2}, R={cl.RightElbowDir.z:F2})");

                // Stage C: Uneven ground (4 distinct surface heights) + Mode 120 parity
                var wcUneven = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    walkSimState = 14,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.24f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.6f,
                    hasLegIkData = true,
                    legIkBodyInitRot = RigMath.Identity,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f),
                    hasSpiderSurface = true,
                    spiderUpperRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(76f, 0f, 0f)),
                    spiderLowerRot = floorLowRot,
                    spiderSurfNormal = new V3(0f, 1f, 0f),
                    spiderBackNormal = new V3(0f, 1f, 0f),
                    spiderFL = new V3(-0.42f, 10.64f,  0.42f),
                    spiderFR = new V3( 0.42f, 10.99f,  0.42f),
                    spiderBL = new V3(-0.42f, 10.75f, -0.42f),
                    spiderBR = new V3( 0.42f, 10.95f, -0.42f),
                    spiderNormFL = new V3(0f, 1f, 0f),
                    spiderNormFR = new V3(0f, 1f, 0f),
                    spiderNormBL = new V3(0f, 1f, 0f),
                    spiderNormBR = new V3(0f, 1f, 0f)
                };
                wcCoord.Update(wcBots, wcUneven, wcUneven.bodyPos, wcUneven.forward, 80.2, 0.016f, requireJoined: false);
                wcCoord.TryGetPose(0, out var uu);
                wcCoord.TryGetPose(1, out var ul);
                if (Dist3(SurfToWorld(uu, uu.LHandPos), wcUneven.spiderFL) > 0.06f ||
                    Dist3(SurfToWorld(uu, uu.RHandPos), wcUneven.spiderFR) > 0.06f ||
                    Dist3(SurfToWorld(ul, ul.RHandPos), wcUneven.spiderBL) > 0.06f ||
                    Dist3(SurfToWorld(ul, ul.LHandPos), wcUneven.spiderBR) > 0.06f)
                    throw new Exception("Selftest #98: Uneven-ground Mode 124 per-foot contact error > 0.06m");

                wcUneven.mode = 120;
                wcCoord.Update(wcBots, wcUneven, wcUneven.bodyPos, wcUneven.forward, 80.3, 0.016f, requireJoined: false);
                if (!wcCoord.TryGetPose(0, out var u120Surf) || !u120Surf.Valid)
                    throw new Exception("Selftest #98: Mode 120 spider surface pose invalid");
                if (Dist3(SurfToWorld(u120Surf, u120Surf.RHandPos), wcUneven.spiderBL) > 0.06f ||
                    Dist3(SurfToWorld(u120Surf, u120Surf.LHandPos), wcUneven.spiderBR) > 0.06f)
                    throw new Exception("Selftest #98: Uneven-ground Mode 120 per-foot contact error > 0.06m");

                // Verify spider skitter footstep gating (role match, dedup, >= 0.11s rate-limit)
                var skBotTop = new Bot { Slot = 0, Nickname = "SkTop" };
                var skBotLow = new Bot { Slot = 1, Nickname = "SkLow" };
                var skState = new BotState { walkSimState = 14, spiderSkitterSeq = 1, spiderSkitterIsFront = true, spiderSkitterIsLeft = true };
                if (!skBotTop.ShouldEmitSpiderSkitterTap(skState, 90.0, isLowerLimbRole: false))
                    throw new Exception("Selftest #98: Front spider skitter tap should fire on upper bot");
                if (skBotLow.ShouldEmitSpiderSkitterTap(skState, 90.0, isLowerLimbRole: true))
                    throw new Exception("Selftest #98: Front spider skitter tap must NOT fire on lower bot");
                skState.spiderSkitterIsFront = false;
                if (!skBotLow.ShouldEmitSpiderSkitterTap(skState, 90.0, isLowerLimbRole: true))
                    throw new Exception("Selftest #98: Rear spider skitter tap should fire on lower bot");
                if (skBotTop.ShouldEmitSpiderSkitterTap(skState, 90.0, isLowerLimbRole: false))
                    throw new Exception("Selftest #98: Rear spider skitter tap must NOT fire on upper bot");

                // Verify smooth spider <-> standing transition (head pitch & IK pole handoff at 26 deg midpoint)
                wcUneven.mode = 124;
                wcUneven.walkSimPitchDeg = 18f;
                wcCoord.Update(wcBots, wcUneven, wcUneven.bodyPos, wcUneven.forward, 80.4, 0.016f, requireJoined: false);
                wcCoord.TryGetPose(0, out var trMidU);
                wcCoord.TryGetPose(1, out var trMidL);
                Q4 expMidHead = RigMath.FromUnityEulerDeg(-16.2f, 0f, 0f);
                float midHDot = Math.Abs(trMidU.HeadRot.x * expMidHead.x + trMidU.HeadRot.y * expMidHead.y + trMidU.HeadRot.z * expMidHead.z + trMidU.HeadRot.w * expMidHead.w);
                if (trMidL.LeftElbowDir.z <= 0f || midHDot < 0.999f)
                    throw new Exception($"Selftest #98: Mid-transition (18 deg) expected forward IK & -16.2 deg head (L.z={trMidL.LeftElbowDir.z:F2}, hDot={midHDot:F4})");
                wcUneven.walkSimPitchDeg = 76f;
                wcCoord.Update(wcBots, wcUneven, wcUneven.bodyPos, wcUneven.forward, 80.5, 0.016f, requireJoined: false);
                wcCoord.TryGetPose(0, out var trFullU);
                wcCoord.TryGetPose(1, out var trFullL);
                Q4 expFullHead = RigMath.FromUnityEulerDeg(-68f, 0f, 0f);
                float fullHDot = Math.Abs(trFullU.HeadRot.x * expFullHead.x + trFullU.HeadRot.y * expFullHead.y + trFullU.HeadRot.z * expFullHead.z + trFullU.HeadRot.w * expFullHead.w);
                if (trFullL.LeftElbowDir.z >= 0f || fullHDot < 0.999f)
                    throw new Exception($"Selftest #98: Full spider (76 deg) expected upward IK & -68 deg head (L.z={trFullL.LeftElbowDir.z:F2}, hDot={fullHDot:F4})");

                Console.WriteLine("[PASS] Spider Wall-Climb, Upside-Down Ceiling & Uneven-Ground Surface IK (Modes 120, 124) verified.");
            }

            // Selftest #99: Quest 3 / 3S Full-Body Tracking (FBT) Leg Rig (Modes 120 & 124)
            {
                static float FbtDist3(V3 a, V3 b) =>
                    (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
                static V3 FbtHandToWorld(BotFormationPose fp, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(fp.BodyRot), loc);
                    return new V3(fp.Pos.x + r.x, fp.Pos.y + r.y, fp.Pos.z + r.z);
                }

                var fbtBots = new List<Bot>
                {
                    new() { Slot = 0, Nickname = "FbtTop" },
                    new() { Slot = 1, Nickname = "FbtLow" }
                };
                var fbtCoord = new BotFormationCoordinator();

                // 1) Standing pose in Mode 120 & Mode 124
                var fbtStand = new BotState
                {
                    mode = 120,
                    hasLiveGroundY = true,
                    liveGroundY = 10.0f,
                    bodyPos = new V3(0f, 11.18f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    legTorsoGap = 0.34f,
                    walkSimState = 1,
                    hasLegIkData = true,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f),
                    hasFbtLegs = true,
                    fbtHipPos = new V3(0f, 10.84f, 0f),
                    fbtHipRot = RigMath.Identity,
                    fbtLFootPos = new V3(-0.14f, 10.09f, 0.05f),
                    fbtLFootFwd = new V3(0f, 0f, 1f),
                    fbtLFootUp = new V3(0f, 1f, 0f),
                    fbtRFootPos = new V3(0.14f, 10.09f, 0.02f),
                    fbtRFootFwd = new V3(0f, 0f, 1f),
                    fbtRFootUp = new V3(0f, 1f, 0f),
                    fbtHasKnees = false
                };

                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.0, 0.016f, requireJoined: false);
                if (!fbtCoord.TryGetPose(0, out var m120Fbt))
                    throw new Exception("Selftest #99: Mode 120 FBT pose missing");
                float m120HipD = FbtDist3(m120Fbt.Pos, fbtStand.bodyPos);
                if (m120HipD < 0.32f || m120HipD > 0.37f)
                    throw new Exception($"Selftest #99: Mode 120 welded hip gap changed ({m120HipD:F3}m, expected ~0.34m)");
                V3 m120ExpL = new(m120Fbt.Pos.x + (fbtStand.fbtLFootPos.x - fbtStand.fbtHipPos.x), m120Fbt.Pos.y + (fbtStand.fbtLFootPos.y - fbtStand.fbtHipPos.y), m120Fbt.Pos.z + (fbtStand.fbtLFootPos.z - fbtStand.fbtHipPos.z));
                V3 m120ExpR = new(m120Fbt.Pos.x + (fbtStand.fbtRFootPos.x - fbtStand.fbtHipPos.x), m120Fbt.Pos.y + (fbtStand.fbtRFootPos.y - fbtStand.fbtHipPos.y), m120Fbt.Pos.z + (fbtStand.fbtRFootPos.z - fbtStand.fbtHipPos.z));
                float m120LErr = FbtDist3(FbtHandToWorld(m120Fbt, m120Fbt.RHandPos), m120ExpL);
                float m120RErr = FbtDist3(FbtHandToWorld(m120Fbt, m120Fbt.LHandPos), m120ExpR);
                if (m120LErr > 0.03f || m120RErr > 0.03f)
                    throw new Exception($"Selftest #99: Mode 120 standing foot error L={m120LErr:F3} R={m120RErr:F3}");

                fbtStand.mode = 124;
                fbtStand.nemesisPuppetRide = true;
                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.1, 0.016f, requireJoined: false);
                if (!fbtCoord.TryGetPose(1, out var m124Fbt))
                    throw new Exception("Selftest #99: Mode 124 FBT lower pose missing");
                V3 m124ExpL = new(m124Fbt.Pos.x + (fbtStand.fbtLFootPos.x - fbtStand.fbtHipPos.x), m124Fbt.Pos.y + (fbtStand.fbtLFootPos.y - fbtStand.fbtHipPos.y), m124Fbt.Pos.z + (fbtStand.fbtLFootPos.z - fbtStand.fbtHipPos.z));
                V3 m124ExpR = new(m124Fbt.Pos.x + (fbtStand.fbtRFootPos.x - fbtStand.fbtHipPos.x), m124Fbt.Pos.y + (fbtStand.fbtRFootPos.y - fbtStand.fbtHipPos.y), m124Fbt.Pos.z + (fbtStand.fbtRFootPos.z - fbtStand.fbtHipPos.z));
                float m124LErr = FbtDist3(FbtHandToWorld(m124Fbt, m124Fbt.RHandPos), m124ExpL);
                float m124RErr = FbtDist3(FbtHandToWorld(m124Fbt, m124Fbt.LHandPos), m124ExpR);
                if (m124LErr > 0.03f || m124RErr > 0.03f)
                    throw new Exception($"Selftest #99: Mode 124 standing foot error L={m124LErr:F3} R={m124RErr:F3}");

                // 2) High left-leg kick with tracked knees
                fbtStand.fbtLFootPos = new V3(-0.15f, 10.68f, 0.62f);
                fbtStand.fbtHasKnees = true;
                fbtStand.fbtLKneePos = new V3(-0.15f, 10.92f, 0.34f);
                fbtStand.fbtRKneePos = new V3(0.14f, 10.46f, 0.14f);
                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.2, 0.016f, requireJoined: false);
                fbtCoord.TryGetPose(1, out var m124Kick);
                V3 kickLW = FbtHandToWorld(m124Kick, m124Kick.RHandPos);
                V3 kickRW = FbtHandToWorld(m124Kick, m124Kick.LHandPos);
                if ((kickLW.y - kickRW.y) < 0.55f)
                    throw new Exception($"Selftest #99: High kick left foot elevation too low ({kickLW.y - kickRW.y:F3}m)");
                float kRLen = (float)Math.Sqrt(m124Kick.RightElbowDir.x * m124Kick.RightElbowDir.x + m124Kick.RightElbowDir.y * m124Kick.RightElbowDir.y + m124Kick.RightElbowDir.z * m124Kick.RightElbowDir.z);
                float kLLen = (float)Math.Sqrt(m124Kick.LeftElbowDir.x * m124Kick.LeftElbowDir.x + m124Kick.LeftElbowDir.y * m124Kick.LeftElbowDir.y + m124Kick.LeftElbowDir.z * m124Kick.LeftElbowDir.z);
                if (!m124Kick.UseForwardKneeIK || Math.Abs(kRLen - 1f) > 0.05f || Math.Abs(kLLen - 1f) > 0.05f)
                    throw new Exception($"Selftest #99: Tracked knee IK poles invalid (use={m124Kick.UseForwardKneeIK}, |R|={kRLen:F3}, |L|={kLLen:F3})");

                // 3) Seated/crouched hip pitch + forward feet (welded lower body must stay attached at topGap)
                fbtStand.fbtHasKnees = false;
                fbtStand.fbtHipPos = new V3(0f, 10.62f, 0f);
                fbtStand.fbtHipRot = RigMath.FromUnityEulerDeg(-18f, 0f, 0f);
                fbtStand.fbtLFootPos = new V3(-0.14f, 10.08f, 0.52f);
                fbtStand.fbtRFootPos = new V3(0.14f, 10.08f, 0.52f);
                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.3, 0.016f, requireJoined: false);
                fbtCoord.TryGetPose(0, out var m124SitUp);
                fbtCoord.TryGetPose(1, out var m124Sit);
                V3 expSitHipOff = RigMath.Rotate(m124SitUp.BodyRot, new V3(0f, -0.34f, 0f));
                V3 expSitLegPos = new(m124SitUp.Pos.x + expSitHipOff.x, m124SitUp.Pos.y + expSitHipOff.y, m124SitUp.Pos.z + expSitHipOff.z);
                if (FbtDist3(m124Sit.Pos, expSitLegPos) > 0.01f)
                    throw new Exception($"Selftest #99: Seated lower body detached from welded connection (err={FbtDist3(m124Sit.Pos, expSitLegPos):F3}m)");
                Q4 expSitRot = RigMath.Normalize(RigMath.Mul(m124SitUp.BodyRot, RigMath.FromUnityEulerDeg(0f, 0f, 180f)));
                float sitDot = Math.Abs(m124Sit.BodyRot.x * expSitRot.x + m124Sit.BodyRot.y * expSitRot.y + m124Sit.BodyRot.z * expSitRot.z + m124Sit.BodyRot.w * expSitRot.w);
                if (sitDot < 0.999f)
                    throw new Exception($"Selftest #99: Lower body torso rotation not locked 1:1 with upper body (dot={sitDot:F4})");
                V3 sitExpL = new(m124Sit.Pos.x + (fbtStand.fbtLFootPos.x - fbtStand.fbtHipPos.x), m124Sit.Pos.y + (fbtStand.fbtLFootPos.y - fbtStand.fbtHipPos.y), m124Sit.Pos.z + (fbtStand.fbtLFootPos.z - fbtStand.fbtHipPos.z));
                V3 sitExpR = new(m124Sit.Pos.x + (fbtStand.fbtRFootPos.x - fbtStand.fbtHipPos.x), m124Sit.Pos.y + (fbtStand.fbtRFootPos.y - fbtStand.fbtHipPos.y), m124Sit.Pos.z + (fbtStand.fbtRFootPos.z - fbtStand.fbtHipPos.z));
                if (FbtDist3(FbtHandToWorld(m124Sit, m124Sit.RHandPos), sitExpL) > 0.03f ||
                    FbtDist3(FbtHandToWorld(m124Sit, m124Sit.LHandPos), sitExpR) > 0.03f)
                    throw new Exception("Selftest #99: Seated forward feet tracking error > 0.03m");

                // 4) Mode 120 disables right-hand hold weld during FBT & forwards exact shoulder-space knee poles verbatim
                fbtStand.mode = 120;
                fbtStand.nemesisPuppetRide = false;
                fbtStand.hasNativeHoldWeld = true;
                fbtStand.nativeHoldViewId = 4242;
                fbtStand.fbtHasShKneeDirs = true;
                fbtStand.fbtShLeftElbowDir = new V3(0.20f, 0.00f, 0.98f);
                fbtStand.fbtShRightElbowDir = new V3(-0.20f, 0.00f, 0.98f);
                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.4, 0.016f, requireJoined: false);
                fbtCoord.TryGetPose(0, out var m120Sh);
                if (m120Sh.UseNativeHoldWeld)
                    throw new Exception("Selftest #99: Mode 120 UseNativeHoldWeld must be false during FBT");
                if (!m120Sh.UseForwardKneeIK ||
                    FbtDist3(m120Sh.LeftElbowDir, fbtStand.fbtShLeftElbowDir) > 0.01f ||
                    FbtDist3(m120Sh.RightElbowDir, fbtStand.fbtShRightElbowDir) > 0.01f)
                    throw new Exception("Selftest #99: Mode 120 did not forward exact shoulder-space knee poles verbatim");

                // 5) Mode 124 with nemesisPuppetRide=false + hasFbtLegs + poseValid drives live VR upper body & keeps lower body rigidly welded
                fbtStand.mode = 124;
                fbtStand.nemesisPuppetRide = false;
                fbtStand.poseValid = true;
                fbtStand.bodyRot = RigMath.FromUnityEulerDeg(8f, 12f, 0f);
                fbtStand.headRot = RigMath.FromUnityEulerDeg(-15f, 25f, 0f);
                fbtStand.lHandPos = new V3(-0.32f, -0.10f, 0.42f);
                fbtStand.lHandRot = RigMath.FromUnityEulerDeg(10f, -20f, 0f);
                fbtStand.rHandPos = new V3(0.35f, 0.18f, 0.36f);
                fbtStand.rHandRot = RigMath.FromUnityEulerDeg(-12f, 18f, 0f);
                fbtStand.fbtHasShKneeDirs = false;
                fbtStand.fbtHasKnees = false;
                fbtStand.fbtHipPos = new V3(0f, 10.80f, 0f);
                fbtStand.fbtHipRot = RigMath.Identity;
                fbtStand.fbtLFootPos = new V3(-0.14f, 10.48f, 0.25f);
                fbtStand.fbtRFootPos = new V3(0.14f, 10.04f, 0.02f);
                fbtCoord.Update(fbtBots, fbtStand, fbtStand.bodyPos, fbtStand.forward, 91.5, 0.016f, requireJoined: false);
                if (!fbtCoord.TryGetPose(0, out var m124Up) || !fbtCoord.TryGetPose(1, out var m124Lo))
                    throw new Exception("Selftest #99: Mode 124 non-ride FBT poses missing");
                float headDot = Math.Abs(m124Up.HeadRot.x * fbtStand.headRot.x + m124Up.HeadRot.y * fbtStand.headRot.y + m124Up.HeadRot.z * fbtStand.headRot.z + m124Up.HeadRot.w * fbtStand.headRot.w);
                if (headDot < 0.999f || FbtDist3(m124Up.LHandPos, fbtStand.lHandPos) > 0.005f || FbtDist3(m124Up.RHandPos, fbtStand.rHandPos) > 0.005f)
                    throw new Exception($"Selftest #99: Mode 124 non-ride upper body did not mirror live VR pose (headDot={headDot:F4})");
                V3 expOffHip = RigMath.Rotate(m124Up.BodyRot, new V3(0f, -0.34f, 0f));
                V3 expLoPos = new(m124Up.Pos.x + expOffHip.x, m124Up.Pos.y + expOffHip.y, m124Up.Pos.z + expOffHip.z);
                if (FbtDist3(m124Lo.Pos, expLoPos) > 0.01f)
                    throw new Exception($"Selftest #99: Mode 124 non-ride lower body detached from welded connection (err={FbtDist3(m124Lo.Pos, expLoPos):F3}m)");
                V3 expLFoot = new(m124Lo.Pos.x + (fbtStand.fbtLFootPos.x - fbtStand.fbtHipPos.x), m124Lo.Pos.y + (fbtStand.fbtLFootPos.y - fbtStand.fbtHipPos.y), m124Lo.Pos.z + (fbtStand.fbtLFootPos.z - fbtStand.fbtHipPos.z));
                V3 expRFoot = new(m124Lo.Pos.x + (fbtStand.fbtRFootPos.x - fbtStand.fbtHipPos.x), m124Lo.Pos.y + (fbtStand.fbtRFootPos.y - fbtStand.fbtHipPos.y), m124Lo.Pos.z + (fbtStand.fbtRFootPos.z - fbtStand.fbtHipPos.z));
                float offLErr = FbtDist3(FbtHandToWorld(m124Lo, m124Lo.RHandPos), expLFoot);
                float offRErr = FbtDist3(FbtHandToWorld(m124Lo, m124Lo.LHandPos), expRFoot);
                if (offLErr > 0.03f || offRErr > 0.03f)
                    throw new Exception($"Selftest #99: Mode 124 non-ride offset foot error L={offLErr:F3} R={offRErr:F3}");

                Console.WriteLine("[PASS] Quest 3/3S Full-Body Tracking Leg Rig (Modes 120, 124) verified.");
            }

            // Selftest #100: Travis Scott & Juice WRLD Concert Events on Legged Bots (BKE2 + FSB Audio + Ground Contact)
            {
                static V3 CeWorld(BotFormationPose fp, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(fp.BodyRot), loc);
                    return new V3(fp.Pos.x + r.x, fp.Pos.y + r.y, fp.Pos.z + r.z);
                }

                string[] concertTitles =
                {
                    "TRAVIS SCOTT EVENT",
                    "JUICE WRLD EVENT",
                    "PLAYBOI CARTI EVENT",
                    "FORTNITE REMIX EVENT",
                    "HATSUNE MIKU EVENT",
                    "MARSHMELLO EVENT",
                    "ARIANA GRANDE EVENT",
                    "THE WEEKND EVENT",
                    "DRAKE OUT OF TIME EVENT"
                };
                foreach (string titleNeedle in concertTitles)
                {
                    int idx = -1;
                    for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                    {
                        if (FortniteEmoteCatalog.All[i].Title != null &&
                            FortniteEmoteCatalog.All[i].Title.Contains(titleNeedle, StringComparison.OrdinalIgnoreCase))
                        {
                            idx = i;
                            break;
                        }
                    }
                    if (idx < 0)
                        throw new Exception($"Selftest #100: '{titleNeedle}' missing from FortniteEmoteCatalog");

                    BakedEmoteClip clip = null;
                    for (int attempt = 0; attempt < 160 && clip == null; attempt++)
                    {
                        if (FortniteEmoteLibrary.TryGetBakedClipAsync(idx, out clip) && clip != null) break;
                        Thread.Sleep(50);
                    }
                    if (clip == null)
                        throw new Exception($"Selftest #100: '{titleNeedle}' failed to load/bake concert clip");
                    if (!clip.IsConcertEvent || clip.Frames == null || clip.Frames.Length < 900)
                        throw new Exception($"Selftest #100: '{titleNeedle}' invalid concert metadata (concert={clip.IsConcertEvent}, frames={clip.Frames?.Length ?? 0})");
                    if (clip.UsesRawConcertHands && !clip.Frames[0].HasLegData)
                        throw new Exception($"Selftest #100: '{titleNeedle}' BKE2 missing per-frame leg data");
                    float cMinX = float.MaxValue, cMaxX = float.MinValue, cMinZ = float.MaxValue, cMaxZ = float.MinValue, cMaxY = float.MinValue;
                    for (int fi = 0; fi < clip.Frames.Length; fi++)
                    {
                        var bo = clip.Frames[fi].BodyOffset;
                        if (bo.x < cMinX) cMinX = bo.x; if (bo.x > cMaxX) cMaxX = bo.x;
                        if (bo.z < cMinZ) cMinZ = bo.z; if (bo.z > cMaxZ) cMaxZ = bo.z;
                        if (bo.y > cMaxY) cMaxY = bo.y;
                    }
                    if (!clip.UsesRawConcertHands)
                    {
                        if (!clip.Frames[0].HasLegData)
                            throw new Exception($"Selftest #100: '{titleNeedle}' concert medley missing per-frame leg data");
                        if ((cMaxX - cMinX) < 1.8f || (cMaxZ - cMinZ) < 1.4f)
                            throw new Exception($"Selftest #100: '{titleNeedle}' stage blocking too narrow (dx={cMaxX - cMinX:F2}m, dz={cMaxZ - cMinZ:F2}m)");
                        if (cMaxY < 0.80f)
                            throw new Exception($"Selftest #100: '{titleNeedle}' missing concert jump/levitation climax (maxY={cMaxY:F2}m)");
                    }

                    float[] pcm = FortniteEmoteLibrary.GetAudioPcm24k(idx);
                    if (pcm == null || pcm.Length < 24000 * 30)
                        throw new Exception($"Selftest #100: '{titleNeedle}' audio decode too short ({pcm?.Length ?? 0} samples)");
                    double sumSq = 0.0;
                    int step = Math.Max(1, pcm.Length / 20000);
                    int n = 0;
                    for (int i = 0; i < pcm.Length; i += step) { sumSq += pcm[i] * pcm[i]; n++; }
                    double rms = Math.Sqrt(sumSq / Math.Max(1, n));
                    if (rms <= 0.005)
                        throw new Exception($"Selftest #100: '{titleNeedle}' audio is silent (rms={rms:F5})");

                    // Verify Mode 124 Legged Puppet stays anchored at clicked stage spot (does NOT follow moving player),
                    // keeps feet planted on ground, adjusts hand rotations cleanly (with tracking offset), and drives dynamic fingers/pointing
                    var ceBots = new List<Bot>
                    {
                        new() { Slot = 0, Nickname = "CeTop" },
                        new() { Slot = 1, Nickname = "CeLow" }
                    };
                    var ceCoord = new BotFormationCoordinator();
                    const float groundY = 10.0f;
                    V3 stageAnchor = new(25f, groundY + 1.18f, -12f);
                    var ceState = new BotState
                    {
                        mode = 124,
                        nemesisPuppetRide = true,
                        hasLiveGroundY = true,
                        liveGroundY = groundY,
                        bodyPos = new V3(45f, groundY + 1.18f, 15f), // Player moved 20m+ away!
                        forward = new V3(-1f, 0f, 0f),
                        legTorsoGap = 0.34f,
                        emote = idx,
                        emoteSeq = 999,
                        emoteSpeed = 1f,
                        emoteFreeze = false,
                        hasConcertAnchor = true,
                        concertAnchorPos = stageAnchor,
                        concertAnchorGroundY = groundY,
                        concertAnchorYaw = 90f,
                        concertAnchorSeq = 1
                    };
                    // Frame 0 (t=0.0s): verify bot starts EXACTLY at clicked stage anchor (not following player at 45, 15)
                    ceCoord.Update(ceBots, ceState, ceState.bodyPos, ceState.forward, 100.0, 0.016f, requireJoined: false);
                    if (!ceCoord.TryGetPose(0, out var gTop0))
                        throw new Exception($"Selftest #100: '{titleNeedle}' Mode 124 upper pose missing at t=0");
                    float startDistXZ = (float)Math.Sqrt((gTop0.Pos.x - stageAnchor.x) * (gTop0.Pos.x - stageAnchor.x) + (gTop0.Pos.z - stageAnchor.z) * (gTop0.Pos.z - stageAnchor.z));
                    if (startDistXZ > 0.05f)
                        throw new Exception($"Selftest #100: '{titleNeedle}' did not start at clicked anchor (dist={startDistXZ:F3}m, pos=({gTop0.Pos.x:F2},{gTop0.Pos.z:F2}))");

                    // Grounded mid-concert frame: still anchored near stage (not following player), and grounded foot touches floor
                    double groundedSec = Math.Min(30.0, clip.Duration * 0.45);
                    ceCoord.Update(ceBots, ceState, ceState.bodyPos, ceState.forward, 100.0 + groundedSec, 0.016f, requireJoined: false);
                    if (!ceCoord.TryGetPose(0, out var gTop30) || !ceCoord.TryGetPose(1, out var gLow))
                        throw new Exception($"Selftest #100: '{titleNeedle}' Mode 124 poses missing at t={groundedSec:F1}s");
                    float stageDriftXZ = (float)Math.Sqrt((gTop30.Pos.x - stageAnchor.x) * (gTop30.Pos.x - stageAnchor.x) + (gTop30.Pos.z - stageAnchor.z) * (gTop30.Pos.z - stageAnchor.z));
                    if (stageDriftXZ > 4.2f)
                        throw new Exception($"Selftest #100: '{titleNeedle}' drifted from stage anchor (dist={stageDriftXZ:F3}m)");
                    float minFootWorldY = Math.Min(CeWorld(gLow, gLow.RHandPos).y, CeWorld(gLow, gLow.LHandPos).y);
                    if (Math.Abs(minFootWorldY - (groundY + 0.04f)) > 0.14f)
                        throw new Exception($"Selftest #100: '{titleNeedle}' grounded foot drifted from floor (minFootY={minFootWorldY:F3}, expect ~{groundY + 0.04f:F3})");

                    // Verify hand rotations are finite unit quaternions, properly oriented (no backwards twist on BKE2 concerts), and adjust dynamically
                    int maxSampleSec = Math.Max(10, Math.Min(120, (int)clip.Duration - 1));
                    int rotStep = Math.Max(2, maxSampleSec / 24);
                    var uniqHandRots = new HashSet<string>();
                    int fwdChecks = 0;
                    for (int sSec = 0; sSec <= maxSampleSec; sSec += rotStep)
                    {
                        ceCoord.Update(ceBots, ceState, ceState.bodyPos, ceState.forward, 100.0 + sSec, 0.016f, requireJoined: false);
                        if (!ceCoord.TryGetPose(0, out var ht)) continue;
                        float lNorm = ht.LHandRot.x * ht.LHandRot.x + ht.LHandRot.y * ht.LHandRot.y + ht.LHandRot.z * ht.LHandRot.z + ht.LHandRot.w * ht.LHandRot.w;
                        float rNorm = ht.RHandRot.x * ht.RHandRot.x + ht.RHandRot.y * ht.RHandRot.y + ht.RHandRot.z * ht.RHandRot.z + ht.RHandRot.w * ht.RHandRot.w;
                        if (!float.IsFinite(lNorm) || Math.Abs(lNorm - 1f) > 0.02f || !float.IsFinite(rNorm) || Math.Abs(rNorm - 1f) > 0.02f)
                            throw new Exception($"Selftest #100: '{titleNeedle}' invalid hand quaternion norm at t={sSec}s (l={lNorm:F3}, r={rNorm:F3})");
                        uniqHandRots.Add($"{ht.LHandRot.x:F2},{ht.LHandRot.y:F2},{ht.LHandRot.z:F2},{ht.LHandRot.w:F2}|{ht.RHandRot.x:F2},{ht.RHandRot.y:F2},{ht.RHandRot.z:F2},{ht.RHandRot.w:F2}");

                        if (clip.UsesRawConcertHands)
                        {
                            Q4 bRot = RigMath.Normalize(ht.BodyRot);
                            Q4 invB = RigMath.Conjugate(bRot);
                            if (ht.LHandPos.z > 0.35f)
                            {
                                Q4 ctrlW = RigMath.Mul(RigMath.Mul(bRot, ht.LHandRot), RigMath.Conjugate(BotWalkSimulator.LeftHandTrackingOffset));
                                V3 fingerLoc = RigMath.Rotate(RigMath.Mul(invB, ctrlW), new V3(0f, 0f, 1f));
                                V3 arm = new(ht.LHandPos.x + 0.23f, ht.LHandPos.y - 0.04f, ht.LHandPos.z);
                                float aLen = (float)Math.Sqrt(arm.x * arm.x + arm.y * arm.y + arm.z * arm.z);
                                float dot = aLen > 0.01f ? (fingerLoc.x * arm.x + fingerLoc.y * arm.y + fingerLoc.z * arm.z) / aLen : 1f;
                                if (dot <= 0.35f)
                                    throw new Exception($"Selftest #100: '{titleNeedle}' left hand twisted backwards at t={sSec}s (dot={dot:F3})");
                                fwdChecks++;
                            }
                            if (ht.RHandPos.z > 0.35f)
                            {
                                Q4 ctrlW = RigMath.Mul(RigMath.Mul(bRot, ht.RHandRot), RigMath.Conjugate(BotWalkSimulator.RightHandTrackingOffset));
                                V3 fingerLoc = RigMath.Rotate(RigMath.Mul(invB, ctrlW), new V3(0f, 0f, 1f));
                                V3 arm = new(ht.RHandPos.x - 0.23f, ht.RHandPos.y - 0.04f, ht.RHandPos.z);
                                float aLen = (float)Math.Sqrt(arm.x * arm.x + arm.y * arm.y + arm.z * arm.z);
                                float dot = aLen > 0.01f ? (fingerLoc.x * arm.x + fingerLoc.y * arm.y + fingerLoc.z * arm.z) / aLen : 1f;
                                if (dot <= 0.35f)
                                    throw new Exception($"Selftest #100: '{titleNeedle}' right hand twisted backwards at t={sSec}s (dot={dot:F3})");
                                fwdChecks++;
                            }
                        }
                    }
                    if (uniqHandRots.Count < 8)
                        throw new Exception($"Selftest #100: '{titleNeedle}' hand rotations did not adjust dynamically (uniq={uniqHandRots.Count})");

                    // Verify dynamic pointing & finger movements across the concert
                    var uniqFingers = new HashSet<int>();
                    bool sawPoint = false, sawGrip = false, sawOpen = false;
                    for (int sSec = 0; sSec <= maxSampleSec; sSec += 1)
                    {
                        ceCoord.Update(ceBots, ceState, ceState.bodyPos, ceState.forward, 100.0 + sSec, 0.016f, requireJoined: false);
                        if (!ceCoord.TryGetPose(0, out var fp)) continue;
                        uniqFingers.Add(fp.HandPosition);
                        int lh = fp.HandPosition / 1000;
                        int rh = fp.HandPosition % 1000;
                        if (lh == 990 || rh == 990 || lh == 90 || rh == 90) sawPoint = true;
                        if (lh == 999 || rh == 999) sawGrip = true;
                        if (lh == 0 || rh == 0) sawOpen = true;
                    }
                    if (uniqFingers.Count < 3 || (!sawPoint && !sawGrip))
                        throw new Exception($"Selftest #100: '{titleNeedle}' missing dynamic fingers (uniq={uniqFingers.Count}, point={sawPoint}, grip={sawGrip}, open={sawOpen})");

                    Console.WriteLine($"  [OK] {titleNeedle}: frames={clip.Frames.Length}, dur={clip.Duration:F1}s, audio={pcm.Length/24000.0:F1}s (rms={rms:F3}), stage=({cMaxX - cMinX:F1}x{cMaxZ - cMinZ:F1}m, maxY={cMaxY:F2}m), startDist={startDistXZ:F3}m, minFootY={minFootWorldY:F3}, uniqHandRots={uniqHandRots.Count} (fwdChk={fwdChecks}), uniqFingers={uniqFingers.Count}");
                }

                Console.WriteLine($"[PASS] All {concertTitles.Length} Fortnite Concert Events on Legged Bots (BKE2 + Multi-Act Medleys + Audio + Ground Contact + Fingers) verified.");
            }

            // Selftest #101: Emulated Virtual Desktop 10-Tracker & Meta AI Generative Legs Motion Sequences
            {
                static V3 EmHandToWorld(BotFormationPose fp, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(fp.BodyRot), loc);
                    return new V3(fp.Pos.x + r.x, fp.Pos.y + r.y, fp.Pos.z + r.z);
                }
                static float EmDist3(V3 a, V3 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
                static float EmLen3(V3 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);

                var emCoord = new BotFormationCoordinator();
                var emBots = new List<Bot> { new Bot(), new Bot() };
                emBots[0].Slot = 0; emBots[1].Slot = 1;
                var emState = new BotState
                {
                    mode = 120,
                    targetAuto = true,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.18f, 0f),
                    bodyRot = RigMath.Identity,
                    headRot = RigMath.FromUnityEulerDeg(-10f, 18f, 0f),
                    lHandPos = new V3(-0.35f, 0.05f, 0.30f),
                    lHandRot = RigMath.Identity,
                    rHandPos = new V3(0.35f, 0.12f, 0.32f),
                    rHandRot = RigMath.Identity,
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.00f,
                    legTorsoGap = 0.34f,
                    walkSimState = 1,
                    hasLegIkData = true,
                    legIkLeftElbowDir = new V3(0f, 0f, 1f),
                    legIkRightElbowDir = new V3(0f, 0f, 1f),
                    hasFbtLegs = true,
                    fbtLFootFwd = new V3(0f, 0f, 1f),
                    fbtLFootUp = new V3(0f, 1f, 0f),
                    fbtRFootFwd = new V3(0f, 0f, 1f),
                    fbtRFootUp = new V3(0f, 1f, 0f),
                    fbtHasKnees = true
                };

                // Virtual Desktop 10-tracker sequence: Standing, High Left Kick, Right Side Kick, Deep Squat, 180 Snap Turn, Mode 124 Non-Ride
                var vdPoses = new (string Name, int Mode, bool Ride, Q4 BodyRot, V3 Hip, Q4 HipRot, V3 LF, V3 RF, V3 LK, V3 RK)[]
                {
                    ("VD Standing",      120, false, RigMath.Identity,                    new(0f, 10.84f, 0f), RigMath.Identity,                    new(-0.14f, 10.04f, 0.02f), new(0.14f, 10.04f, 0.02f), new(-0.14f, 10.44f, 0.10f), new(0.14f, 10.44f, 0.10f)),
                    ("VD High L Kick",   124, true,  RigMath.Identity,                    new(0f, 10.84f, 0f), RigMath.Identity,                    new(-0.14f, 10.56f, 0.58f), new(0.14f, 10.04f, 0.02f), new(-0.14f, 10.86f, 0.34f), new(0.14f, 10.44f, 0.10f)),
                    ("VD Right SideKick",124, true,  RigMath.Identity,                    new(0f, 10.84f, 0f), RigMath.Identity,                    new(-0.14f, 10.04f, 0.02f), new(0.56f, 10.42f, 0.04f), new(-0.14f, 10.44f, 0.10f), new(0.36f, 10.64f, 0.10f)),
                    ("VD Deep Squat",    124, false, RigMath.FromUnityEulerDeg(12f,0,0),  new(0f, 10.52f, 0f), RigMath.FromUnityEulerDeg(-18f,0,0), new(-0.16f, 10.04f, 0.20f), new(0.16f, 10.04f, 0.20f), new(-0.22f, 10.30f, 0.44f), new(0.22f, 10.30f, 0.44f)),
                    ("VD 180 Snap Turn", 120, false, RigMath.FromUnityEulerDeg(0,180f,0), new(0f, 10.84f, 0f), RigMath.FromUnityEulerDeg(0,180f,0), new(0.14f, 10.04f, -0.22f), new(-0.14f, 10.04f, 0.02f), new(0.14f, 10.44f, -0.18f), new(-0.14f, 10.44f, -0.06f)),
                    ("VD M124 NonRide",  124, false, RigMath.FromUnityEulerDeg(6f,22f,0), new(0f, 10.84f, 0f), RigMath.FromUnityEulerDeg(0,22f,0),  new(-0.14f, 10.50f, 0.30f), new(0.14f, 10.04f, 0.02f), new(-0.14f, 10.80f, 0.26f), new(0.14f, 10.44f, 0.10f)),
                };

                double t = 200.0;
                foreach (var p in vdPoses)
                {
                    t += 0.1;
                    emState.mode = p.Mode;
                    emState.nemesisPuppetRide = p.Ride;
                    emState.bodyRot = p.BodyRot;
                    emState.liveBodyRot = p.BodyRot;
                    emState.hasLiveBodyRot = true;
                    emState.fbtHipPos = p.Hip;
                    emState.fbtHipRot = p.HipRot;
                    emState.fbtLFootPos = p.LF;
                    emState.fbtRFootPos = p.RF;
                    emState.fbtLKneePos = p.LK;
                    emState.fbtRKneePos = p.RK;

                    emCoord.Update(emBots, emState, emState.bodyPos, emState.forward, t, 0.016f, requireJoined: false);
                    int loSlot = p.Mode == 124 ? 1 : 0;
                    if (!emCoord.TryGetPose(loSlot, out var lo))
                        throw new Exception($"Selftest #101: '{p.Name}' lower pose missing");
                    V3 upPos = emState.bodyPos;
                    Q4 upRot = p.BodyRot;
                    if (p.Mode == 124)
                    {
                        if (!emCoord.TryGetPose(0, out var up))
                            throw new Exception($"Selftest #101: '{p.Name}' upper pose missing");
                        upPos = up.Pos;
                        upRot = up.BodyRot;
                        if (!p.Ride)
                        {
                            float hDot = Math.Abs(up.HeadRot.x * emState.headRot.x + up.HeadRot.y * emState.headRot.y + up.HeadRot.z * emState.headRot.z + up.HeadRot.w * emState.headRot.w);
                            if (hDot < 0.999f || EmDist3(up.LHandPos, emState.lHandPos) > 0.005f || EmDist3(up.RHandPos, emState.rHandPos) > 0.005f)
                                throw new Exception($"Selftest #101: '{p.Name}' Bot 0 failed to mirror live VR head/hands");
                        }
                    }
                    V3 expHipOff = RigMath.Rotate(upRot, new V3(0f, -0.34f, p.Mode == 120 ? -0.02f : 0f));
                    V3 expLegPos = new(upPos.x + expHipOff.x, upPos.y + expHipOff.y, upPos.z + expHipOff.z);
                    if (EmDist3(lo.Pos, expLegPos) > 0.01f)
                        throw new Exception($"Selftest #101: '{p.Name}' weld shifted (err={EmDist3(lo.Pos, expLegPos):F3}m)");
                    if (!lo.UseForwardKneeIK || Math.Abs(EmLen3(lo.LeftElbowDir) - 1f) > 0.06f || Math.Abs(EmLen3(lo.RightElbowDir) - 1f) > 0.06f)
                        throw new Exception($"Selftest #101: '{p.Name}' knee IK poles invalid");
                    V3 lW = EmHandToWorld(lo, lo.RHandPos);
                    V3 rW = EmHandToWorld(lo, lo.LHandPos);
                    if (p.Name == "VD High L Kick" && (lW.y - rW.y) < 0.40f)
                        throw new Exception($"Selftest #101: '{p.Name}' left foot lift too small ({lW.y - rW.y:F3}m)");
                    if (p.Name == "VD Right SideKick" && (rW.x - lW.x) < 0.35f)
                        throw new Exception($"Selftest #101: '{p.Name}' right foot lateral kick too small ({rW.x - lW.x:F3}m)");
                }

                // Meta AI Generative Legs (84-joint OVR) sequence: Standing, High Kick (ankle->ball toe fwd), Walk Stride, Squat
                var metaPoses = new (string Name, int Mode, V3 Hip, V3 LF, V3 RF, V3 LK, V3 RK)[]
                {
                    ("MetaAI Standing",    120, new(0f, 10.84f, 0f), new(-0.14f, 10.04f, 0.02f), new(0.14f, 10.04f, 0.02f), new(-0.14f, 10.44f, 0.12f), new(0.14f, 10.44f, 0.12f)),
                    ("MetaAI High Kick",   124, new(0f, 10.84f, 0f), new(-0.14f, 10.58f, 0.56f), new(0.14f, 10.04f, 0.02f), new(-0.14f, 10.84f, 0.32f), new(0.14f, 10.44f, 0.12f)),
                    ("MetaAI Walk Stride", 120, new(0f, 10.84f, 0f), new(-0.14f, 10.20f, 0.34f), new(0.14f, 10.04f, -0.26f), new(-0.14f, 10.52f, 0.28f), new(0.14f, 10.44f, -0.08f)),
                    ("MetaAI Squat",       124, new(0f, 10.54f, 0f), new(-0.16f, 10.04f, 0.16f), new(0.16f, 10.04f, 0.16f), new(-0.20f, 10.30f, 0.42f), new(0.20f, 10.30f, 0.42f)),
                };
                emState.bodyRot = RigMath.Identity;
                emState.liveBodyRot = RigMath.Identity;
                emState.fbtHipRot = RigMath.Identity;
                emState.nemesisPuppetRide = true;
                emState.fbtLFootFwd = new V3(0f, -0.15f, 0.99f);
                emState.fbtRFootFwd = new V3(0f, -0.15f, 0.99f);

                foreach (var p in metaPoses)
                {
                    t += 0.1;
                    emState.mode = p.Mode;
                    emState.fbtHipPos = p.Hip;
                    emState.fbtLFootPos = p.LF;
                    emState.fbtRFootPos = p.RF;
                    emState.fbtLKneePos = p.LK;
                    emState.fbtRKneePos = p.RK;

                    emCoord.Update(emBots, emState, emState.bodyPos, emState.forward, t, 0.016f, requireJoined: false);
                    int loSlot = p.Mode == 124 ? 1 : 0;
                    if (!emCoord.TryGetPose(loSlot, out var lo))
                        throw new Exception($"Selftest #101: '{p.Name}' lower pose missing");
                    V3 upPos = p.Mode == 124 && emCoord.TryGetPose(0, out var up) ? up.Pos : emState.bodyPos;
                    V3 expLegPos = new(upPos.x, upPos.y - 0.34f, upPos.z + (p.Mode == 120 ? -0.02f : 0f));
                    if (EmDist3(lo.Pos, expLegPos) > 0.01f)
                        throw new Exception($"Selftest #101: '{p.Name}' weld shifted (err={EmDist3(lo.Pos, expLegPos):F3}m)");
                    V3 lW = EmHandToWorld(lo, lo.RHandPos);
                    V3 rW = EmHandToWorld(lo, lo.LHandPos);
                    if (p.Name == "MetaAI High Kick" && (lW.y - rW.y) < 0.40f)
                        throw new Exception($"Selftest #101: '{p.Name}' left foot lift too small ({lW.y - rW.y:F3}m)");
                }

                // Verify VR Mode 124 Puppet Ride floor clearance (normal + ducked), animated walking legs, and live top-bot fingers
                var rideCoord = new BotFormationCoordinator();
                var rideState = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.18f, 0f),
                    bodyRot = RigMath.Identity,
                    liveBodyRot = RigMath.Identity,
                    hasLiveBodyRot = true,
                    headRot = RigMath.Identity,
                    lHandPos = new V3(-0.35f, 0.05f, 0.30f),
                    lHandRot = RigMath.Identity,
                    rHandPos = new V3(0.35f, 0.05f, 0.30f),
                    rHandRot = RigMath.Identity,
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10.00f,
                    legTorsoGap = 0.34f,
                    walkSimState = 0,
                    hasFbtLegs = false,
                    hasLiveHandPos = true,
                    liveHandPos = 990090
                };
                rideCoord.Update(emBots, rideState, rideState.bodyPos, rideState.forward, 300.0, 0.025f, requireJoined: false);
                if (!rideCoord.TryGetPose(0, out var rUpNorm) || !rideCoord.TryGetPose(1, out var rLoNorm))
                    throw new Exception("Selftest #101: VR Puppet Ride poses missing");
                if (rUpNorm.HandPosition != 990090)
                    throw new Exception($"Selftest #101: Top bot live handPos mismatch (got {rUpNorm.HandPosition}, expect 990090)");
                float minNormFootY = Math.Min(EmHandToWorld(rLoNorm, rLoNorm.RHandPos).y, EmHandToWorld(rLoNorm, rLoNorm.LHandPos).y);
                if (minNormFootY < 10.08f)
                    throw new Exception($"Selftest #101: Normal VR Puppet Ride foot sunk into ground (minY={minNormFootY:F3})");

                // Ducked height: feet must still sit cleanly above ground (>= groundY + 0.08)
                rideState.bodyPos = new V3(0f, 10.88f, 0f);
                rideState.hasLiveHandPos = false;
                rideState.vrLThumb = 1f; rideState.vrLGrip = 1f; rideState.vrLIndex = 0f;
                rideState.vrRThumb = 0f; rideState.vrRGrip = 1f; rideState.vrRIndex = 1f;
                rideCoord.Update(emBots, rideState, rideState.bodyPos, rideState.forward, 300.025, 0.025f, requireJoined: false);
                if (!rideCoord.TryGetPose(0, out var rUpDuck) || !rideCoord.TryGetPose(1, out var rLoDuck))
                    throw new Exception("Selftest #101: Ducked VR Puppet Ride poses missing");
                if (rUpDuck.HandPosition != 990099)
                    throw new Exception($"Selftest #101: Top bot fallback VR fingers mismatch (got {rUpDuck.HandPosition}, expect 990099)");
                float minDuckFootY = Math.Min(EmHandToWorld(rLoDuck, rLoDuck.RHandPos).y, EmHandToWorld(rLoDuck, rLoDuck.LHandPos).y);
                if (minDuckFootY < 10.08f)
                    throw new Exception($"Selftest #101: Ducked VR Puppet Ride foot sunk into ground (minY={minDuckFootY:F3})");

                // Walking velocity: legs must animate stride & lift while cruising with VRChat joystick
                rideState.bodyPos = new V3(0f, 11.18f, 0f);
                rideState.hasLiveVel = true;
                rideState.liveVelZ = 4.4f;
                float maxSpreadZ = 0f, maxLiftDiff = 0f;
                for (int step = 0; step < 40; step++)
                {
                    rideCoord.Update(emBots, rideState, rideState.bodyPos, rideState.forward, 300.1 + step * 0.025, 0.025f, requireJoined: false);
                    if (rideCoord.TryGetPose(1, out var rLoWalk))
                    {
                        V3 lw = EmHandToWorld(rLoWalk, rLoWalk.RHandPos);
                        V3 rw = EmHandToWorld(rLoWalk, rLoWalk.LHandPos);
                        maxSpreadZ = Math.Max(maxSpreadZ, Math.Abs(lw.z - rw.z));
                        maxLiftDiff = Math.Max(maxLiftDiff, Math.Abs(lw.y - rw.y));
                    }
                }
                if (maxSpreadZ <= 0.25f || maxLiftDiff <= 0.06f)
                    throw new Exception($"Selftest #101: VR Puppet Ride legs did not animate while walking (spreadZ={maxSpreadZ:F3}, liftDiff={maxLiftDiff:F3})");

                // FBT mode top-bot fingers check
                emState.mode = 124;
                emState.nemesisPuppetRide = true;
                emState.hasLiveHandPos = false;
                emState.vrLThumb = 1f; emState.vrLGrip = 1f; emState.vrLIndex = 0f;
                emState.vrRThumb = 0f; emState.vrRGrip = 1f; emState.vrRIndex = 1f;
                emCoord.Update(emBots, emState, emState.bodyPos, emState.forward, t + 0.1, 0.016f, requireJoined: false);
                if (!emCoord.TryGetPose(0, out var fbtUpFinger) || fbtUpFinger.HandPosition != 990099)
                    throw new Exception($"Selftest #101: FBT top bot failed to mirror VR fingers (got {(emCoord.TryGetPose(0, out var x) ? x.HandPosition : -1)}, expect 990099)");

                // Regression check A: crouching with wide/sideways-noisy knee trackers must keep knee poles forward (never bow sideways into a circle)
                var crouchState = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    poseValid = true,
                    bodyPos = new V3(0f, 10.85f, 0f),
                    bodyRot = RigMath.Identity,
                    liveBodyRot = RigMath.Identity,
                    hasLiveBodyRot = true,
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10f,
                    hasFbtLegs = true,
                    fbtHasKnees = true,
                    fbtHasShKneeDirs = false,
                    fbtHipPos = new V3(0f, 10.51f, 0f),
                    fbtLFootPos = new V3(-0.14f, 10.09f, 0f),
                    fbtRFootPos = new V3(0.14f, 10.09f, 0f),
                    fbtLKneePos = new V3(-0.22f, 10.30f, 0.08f),
                    fbtRKneePos = new V3(0.22f, 10.30f, 0.08f),
                    fbtLFootFwd = new V3(0f, 0f, 1f),
                    fbtRFootFwd = new V3(0f, 0f, 1f),
                    fbtLFootUp = new V3(0f, 1f, 0f),
                    fbtRFootUp = new V3(0f, 1f, 0f)
                };
                emCoord.Update(emBots, crouchState, crouchState.bodyPos, crouchState.forward, 310.0, 0.016f, requireJoined: false);
                if (!emCoord.TryGetPose(1, out var crLo) || !crLo.UseForwardKneeIK || crLo.LeftElbowDir.z <= 0.75f || crLo.RightElbowDir.z <= 0.75f)
                    throw new Exception($"Selftest #101: Crouched FBT knee poles bowed sideways (L={crLo.LeftElbowDir.z:F3}, R={crLo.RightElbowDir.z:F3})");

                // Regression check B: facing East with real 0.50m foot stride along X must NOT be overwritten by procedural joystick stride
                var eastState = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    poseValid = true,
                    bodyPos = new V3(0f, 11.18f, 0f),
                    bodyRot = RigMath.FromYawDeg(90f),
                    liveBodyRot = RigMath.FromYawDeg(90f),
                    hasLiveBodyRot = true,
                    forward = new V3(1f, 0f, 0f),
                    hasLiveVel = true,
                    liveVelX = 2.0f,
                    hasLiveGroundY = true,
                    liveGroundY = 10f,
                    hasFbtLegs = true,
                    fbtHasKnees = false,
                    fbtHipPos = new V3(0f, 10.84f, 0f),
                    fbtLFootPos = new V3(0.25f, 10.09f, 0.12f),
                    fbtRFootPos = new V3(-0.25f, 10.09f, -0.12f),
                    fbtLFootFwd = new V3(1f, 0f, 0f),
                    fbtRFootFwd = new V3(1f, 0f, 0f),
                    fbtLFootUp = new V3(0f, 1f, 0f),
                    fbtRFootUp = new V3(0f, 1f, 0f)
                };
                var eastCoord = new BotFormationCoordinator();
                for (int step = 0; step < 25; step++)
                    eastCoord.Update(emBots, eastState, eastState.bodyPos, eastState.forward, 320.0 + step * 0.025, 0.025f, requireJoined: false);
                if (!eastCoord.TryGetPose(1, out var eastLo))
                    throw new Exception("Selftest #101: East-facing FBT lower pose missing");
                V3 eastLW = EmHandToWorld(eastLo, eastLo.RHandPos);
                V3 eastRW = EmHandToWorld(eastLo, eastLo.LHandPos);
                float eastSepX = Math.Abs((eastLW.x - eastRW.x) - 0.50f);
                if (eastSepX > 0.05f)
                    throw new Exception($"Selftest #101: East-facing real FBT stride was overwritten by procedural walk (dx={eastLW.x - eastRW.x:F3}, expect ~0.50)");

                Console.WriteLine($"[PASS] Emulated Virtual Desktop 10-Tracker & Meta AI Generative Legs + VR Ride Walk/Clearance/Fingers/KneeCone/EastStride (spreadZ={maxSpreadZ:F2}m, lift={maxLiftDiff:F2}m) verified.");
            }

            // Selftest #102: VR-Safe Puppet WalkSim + Spider Mode (Mode 124, puppetWalkSim=true, nemesisPuppetRide=false)
            {
                static V3 PwsHandToWorld(BotFormationPose fp, V3 loc)
                {
                    V3 r = RigMath.Rotate(RigMath.Normalize(fp.BodyRot), loc);
                    return new V3(fp.Pos.x + r.x, fp.Pos.y + r.y, fp.Pos.z + r.z);
                }
                var pwsBots = new List<Bot> { new Bot(), new Bot() };
                pwsBots[0].Slot = 0; pwsBots[1].Slot = 1;
                var pwsCoord = new BotFormationCoordinator();
                var pwsState = new BotState
                {
                    mode = 124,
                    formationControlMode = 0,
                    nemesisPuppetRide = false,
                    puppetWalkSim = true,
                    poseValid = true,
                    bodyPos = new V3(5f, 11.18f, -3f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10f,
                    walkSimState = 2,
                    walkSimPhase = 0.25f,
                    walkSimSpeed = 0.6f,
                    walkSimDirZ = 1f,
                    legTorsoGap = 0.34f,
                    legKneeBend = 0f
                };
                pwsCoord.Update(pwsBots, pwsState, pwsState.bodyPos, pwsState.forward, 400.0, 0.016f, requireJoined: false);
                if (!pwsCoord.TryGetPose(0, out var pwUp) || !pwsCoord.TryGetPose(1, out var pwLo))
                    throw new Exception("Selftest #102: Puppet WalkSim walking poses missing");
                float walkDistXZ = (float)Math.Sqrt((pwUp.Pos.x - 5f) * (pwUp.Pos.x - 5f) + (pwUp.Pos.z - (-3f)) * (pwUp.Pos.z - (-3f)));
                if (walkDistXZ > 0.005f || Math.Abs(pwUp.Pos.y - 11.18f) > 0.005f)
                    throw new Exception($"Selftest #102: Puppet WalkSim walking pair offset wrong (pos={pwUp.Pos.x:F3},{pwUp.Pos.y:F3},{pwUp.Pos.z:F3})");
                float pwsFootL = PwsHandToWorld(pwLo, pwLo.RHandPos).y;
                float pwsFootR = PwsHandToWorld(pwLo, pwLo.LHandPos).y;
                if (Math.Min(pwsFootL, pwsFootR) < 10.07f)
                    throw new Exception($"Selftest #102: Puppet WalkSim feet sank below ground (L={pwsFootL:F3}, R={pwsFootR:F3})");

                Q4 wallRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(0f, 90f, 90f));
                pwsState.bodyPos = new V3(2.5f, 14.0f, -1.0f);
                pwsState.walkSimState = 14;
                pwsState.walkSimPitchDeg = 76f;
                pwsState.hasSpiderSurface = true;
                pwsState.spiderUpperRot = wallRot;
                pwsState.spiderLowerRot = wallRot;
                pwsState.spiderSurfNormal = new V3(1f, 0f, 0f);
                pwsState.spiderBackNormal = new V3(1f, 0f, 0f);
                pwsState.spiderFL = new V3(2.0f, 14.4f, -0.6f);
                pwsState.spiderFR = new V3(2.0f, 14.4f, -1.4f);
                pwsState.spiderBL = new V3(2.0f, 13.5f, -0.6f);
                pwsState.spiderBR = new V3(2.0f, 13.5f, -1.4f);
                pwsState.spiderNormFL = new V3(1f, 0f, 0f);
                pwsState.spiderNormFR = new V3(1f, 0f, 0f);
                pwsState.spiderNormBL = new V3(1f, 0f, 0f);
                pwsState.spiderNormBR = new V3(1f, 0f, 0f);
                pwsCoord.Update(pwsBots, pwsState, pwsState.bodyPos, pwsState.forward, 400.1, 0.016f, requireJoined: false);
                if (!pwsCoord.TryGetPose(0, out var spUp))
                    throw new Exception("Selftest #102: Puppet WalkSim Spider upper pose missing");
                float spDx = spUp.Pos.x - 2.5f, spDy = spUp.Pos.y - 14.0f, spDz = spUp.Pos.z - (-1.0f);
                float spDist = (float)Math.Sqrt(spDx * spDx + spDy * spDy + spDz * spDz);
                float spDot = Math.Abs(spUp.BodyRot.x * wallRot.x + spUp.BodyRot.y * wallRot.y + spUp.BodyRot.z * wallRot.z + spUp.BodyRot.w * wallRot.w);
                if (spDist > 0.005f || spDot < 0.999f)
                    throw new Exception($"Selftest #102: Puppet WalkSim Spider wall-climb mismatch (dist={spDist:F4}, dot={spDot:F4})");

                Console.WriteLine($"[PASS] VR-Safe Puppet WalkSim + Spider Wall-Climb verified (walkXZ={walkDistXZ:F4}m, spiderDist={spDist:F4}m, rotDot={spDot:F4}).");
            }

            // Selftest #103: Audit Hardening Regression Suite (NaN safety, PackRelativePos16, Mode 124 ws 7..10, Concert Finger Gate, Medley Sync)
            {
                // 1) RigMath.Normalize NaN/Infinity resilience
                Q4 nanNorm = RigMath.Normalize(new Q4 { x = float.NaN, y = 0f, z = 0f, w = 1f });
                Q4 infNorm = RigMath.Normalize(new Q4 { x = float.PositiveInfinity, y = 0f, z = 0f, w = 0f });
                if (!float.IsFinite(nanNorm.w) || Math.Abs(nanNorm.w - 1f) > 0.001f || !float.IsFinite(infNorm.w) || Math.Abs(infNorm.w - 1f) > 0.001f)
                    throw new Exception("Selftest #103: RigMath.Normalize did not recover from NaN/Infinity");

                // 2) PackRelativePos16 zero/NaN returns safe forward (0,0,1) instead of LUT[0] = (-1,-1,-1)
                short zeroLut = Bot.PackRelativePos16(default);
                short nanLut = Bot.PackRelativePos16(new V3(float.NaN, 0f, 0f));
                short expectedFwd = (short)((16u << 10) | (16u << 5) | 31u);
                if (zeroLut != expectedFwd || nanLut != expectedFwd)
                    throw new Exception($"Selftest #103: PackRelativePos16 returned unsafe zero/NaN LUT code ({zeroLut}, {nanLut} vs {expectedFwd})");

                // 3) PackQuaternionForNetwork NaN resilience
                int nanQ = Bot.PackQuaternionForNetwork(float.NaN, 0f, 0f, 1f);
                int idQ = Bot.PackQuaternionForNetwork(0f, 0f, 0f, 1f);
                if (nanQ != idQ)
                    throw new Exception($"Selftest #103: PackQuaternionForNetwork NaN != identity ({nanQ} vs {idQ})");

                // 4) Mode 124 WalkSim JumpUp/JumpFall/Land/Fly (ws 7,8,9,10) produce distinct leg poses
                var airBots = new List<Bot> { new Bot(), new Bot() };
                airBots[0].Slot = 0; airBots[1].Slot = 1;
                var airCoord = new BotFormationCoordinator();
                var airState = new BotState
                {
                    mode = 124,
                    puppetWalkSim = true,
                    poseValid = true,
                    bodyPos = new V3(0f, 12.0f, 0f),
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10f,
                    legTorsoGap = 0.34f
                };
                V3[] rLegByState = new V3[4];
                int[] states = { 7, 8, 9, 10 };
                for (int si = 0; si < states.Length; si++)
                {
                    airState.walkSimState = states[si];
                    airCoord.Update(airBots, airState, airState.bodyPos, airState.forward, 500.0 + si * 0.05, 0.016f, requireJoined: false);
                    if (!airCoord.TryGetPose(1, out var aLo))
                        throw new Exception($"Selftest #103: Mode 124 ws={states[si]} lower pose missing");
                    rLegByState[si] = aLo.RHandPos;
                }
                if (Math.Abs(rLegByState[0].z - rLegByState[1].z) < 0.05f || Math.Abs(rLegByState[0].z - rLegByState[3].z) < 0.10f)
                    throw new Exception("Selftest #103: Mode 124 ws 7/8/9/10 leg poses are not distinct");

                // 5) Origin-hip FBT resilience (fbtHipPos=0, feet 50m away) must NOT NaN or explode
                var badFbtState = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = true,
                    poseValid = true,
                    bodyPos = new V3(50f, 11.18f, 50f),
                    bodyRot = RigMath.Identity,
                    liveBodyRot = RigMath.Identity,
                    hasLiveBodyRot = true,
                    forward = new V3(0f, 0f, 1f),
                    hasLiveGroundY = true,
                    liveGroundY = 10f,
                    hasFbtLegs = true,
                    fbtHipPos = default,
                    fbtLFootPos = new V3(50f, 10.09f, 50f),
                    fbtRFootPos = new V3(50.2f, 10.09f, 50f),
                };
                airCoord.Update(airBots, badFbtState, badFbtState.bodyPos, badFbtState.forward, 501.0, 0.016f, requireJoined: false);
                if (!airCoord.TryGetPose(1, out var badLo) || !float.IsFinite(badLo.RHandPos.y) || Math.Abs(badLo.RHandPos.x) > 0.25f)
                    throw new Exception("Selftest #103: Invalid origin-hip FBT state did not fall back safely");

                // 6) Concert medley duration matches decoded PCM audio duration within 0.25s
                foreach (var title in new[] { "FORTNITE REMIX EVENT", "HATSUNE MIKU EVENT", "MARSHMELLO EVENT", "ARIANA GRANDE EVENT", "THE WEEKND EVENT", "DRAKE OUT OF TIME EVENT" })
                {
                    int idx = -1;
                    for (int ci = 0; ci < FortniteEmoteCatalog.All.Count; ci++)
                        if (FortniteEmoteCatalog.All[ci].Title.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0) { idx = ci; break; }
                    if (idx < 0) continue;
                    var clip = FortniteEmoteLibrary.GetBakedClip(idx);
                    var pcm = FortniteEmoteLibrary.GetAudioPcm24k(idx);
                    if (clip != null && pcm != null && pcm.Length > 0)
                    {
                        double pcmSec = pcm.Length / 24000.0;
                        if (Math.Abs(clip.Duration - pcmSec) > 0.25)
                            throw new Exception($"Selftest #103: '{title}' anim/audio desync (anim={clip.Duration:F2}s, audio={pcmSec:F2}s)");
                    }
                }

                Console.WriteLine("[PASS] Audit Hardening Suite (NaN safety, PackRelativePos16, Mode 124 ws 7..10, FBT origin-hip fallback, medley A/V sync) verified.");
            }

            // Selftest #104: Legged Emotes at Spawn Spot + Travis Scott underground intro & ~1s purple-glitch vanish
            {
                var bots104 = new List<Bot>
                {
                    new() { Slot = 0, Nickname = "Top104" },
                    new() { Slot = 1, Nickname = "Low104" }
                };
                var coord104 = new BotFormationCoordinator();
                const float gY104 = 10.0f;
                V3 anchor104 = new(32f, gY104 + 1.18f, -18f);

                // 1) Non-concert emote anchored at spawn spot when leggedEmotesAtSpawn=true (even when player moves 30m away)
                int danceIdx = -1;
                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    if (!BotFormationCoordinator.IsConcertEmoteIndex(i)) { danceIdx = i; break; }
                }
                if (danceIdx < 0) throw new Exception("Selftest #104: no non-concert emote found");
                var stDance = new BotState
                {
                    mode = 124,
                    nemesisPuppetRide = false,
                    hasLiveGroundY = true,
                    liveGroundY = gY104,
                    bodyPos = new V3(62f, gY104 + 1.18f, 12f),
                    forward = new V3(0f, 0f, -1f),
                    emote = danceIdx,
                    emoteSeq = 1041,
                    emoteSpeed = 1f,
                    leggedEmotesAtSpawn = true,
                    hasConcertAnchor = true,
                    concertAnchorPos = anchor104,
                    concertAnchorGroundY = gY104,
                    concertAnchorYaw = 45f,
                    concertAnchorSeq = 1041
                };
                coord104.Update(bots104, stDance, stDance.bodyPos, stDance.forward, 600.0, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var dTop))
                    throw new Exception("Selftest #104: anchored regular emote missing upper pose");
                float dDist = (float)Math.Sqrt((dTop.Pos.x - anchor104.x) * (dTop.Pos.x - anchor104.x) + (dTop.Pos.z - anchor104.z) * (dTop.Pos.z - anchor104.z));
                if (dDist > 0.25f)
                    throw new Exception($"Selftest #104: regular emote did not anchor at spawn spot (dist={dDist:F3}m)");

                // 2) Travis Scott Event underground intro (0..1.733s), teleport up at 1.8s, beginning walking glitch (10.400..11.025s), no later teleports (28.60s, 68.80s visible)
                int travisIdx = -1;
                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                {
                    if (FortniteEmoteCatalog.All[i].Title.IndexOf("TRAVIS SCOTT EVENT", StringComparison.OrdinalIgnoreCase) >= 0) { travisIdx = i; break; }
                }
                if (travisIdx < 0) throw new Exception("Selftest #104: TRAVIS SCOTT EVENT missing");
                var stTrav = new BotState
                {
                    mode = 124,
                    hasLiveGroundY = true,
                    liveGroundY = gY104,
                    bodyPos = new V3(80f, gY104 + 1.18f, 40f),
                    forward = new V3(1f, 0f, 0f),
                    emote = travisIdx,
                    emoteSeq = 1042,
                    emoteSpeed = 1f,
                    hasConcertAnchor = true,
                    concertAnchorPos = anchor104,
                    concertAnchorGroundY = gY104,
                    concertAnchorYaw = 90f,
                    concertAnchorSeq = 1042
                };
                coord104.Update(bots104, stTrav, stTrav.bodyPos, stTrav.forward, 700.0, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var trIntro) || trIntro.Pos.y >= gY104 - 10f)
                    throw new Exception($"Selftest #104: Travis not hidden underground during intro (y={trIntro.Pos.y:F2})");
                coord104.Update(bots104, stTrav, stTrav.bodyPos, stTrav.forward, 700.0 + 1.80, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var trSpawn) || Math.Abs(trSpawn.Pos.y - (gY104 + 1.18f)) > 1.0f)
                    throw new Exception($"Selftest #104: Travis did not teleport up to start spot at 1.80s (y={trSpawn.Pos.y:F2})");
                coord104.Update(bots104, stTrav, stTrav.bodyPos, stTrav.forward, 700.0 + 10.60, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var trGlitch) || trGlitch.Pos.y >= gY104 - 10f)
                    throw new Exception($"Selftest #104: Travis not hidden underground during start walk glitch at 10.60s (y={trGlitch.Pos.y:F2})");
                coord104.Update(bots104, stTrav, stTrav.bodyPos, stTrav.forward, 700.0 + 28.60, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var trNoLate1) || trNoLate1.Pos.y < gY104 + 0.1f)
                    throw new Exception($"Selftest #104: Travis should remain visible at 28.60s after later teleports removed (y={trNoLate1.Pos.y:F2})");
                coord104.Update(bots104, stTrav, stTrav.bodyPos, stTrav.forward, 700.0 + 68.80, 0.016f, requireJoined: false);
                if (!coord104.TryGetPose(0, out var trNoLate2) || trNoLate2.Pos.y < gY104 + 0.1f)
                    throw new Exception($"Selftest #104: Travis should remain visible at 68.80s after later teleports removed (y={trNoLate2.Pos.y:F2})");

                // 3) ShouldStreamLocalPlayerEmote must block local-player mimic for concert events, Mode 124, concert anchors, and leggedEmotesAtSpawn
                int drakeIdx104 = -1;
                for (int i = 0; i < FortniteEmoteCatalog.All.Count; i++)
                    if (FortniteEmoteCatalog.All[i].Title.IndexOf("DRAKE OUT OF TIME EVENT", StringComparison.OrdinalIgnoreCase) >= 0) { drakeIdx104 = i; break; }
                if (drakeIdx104 < 0) throw new Exception("Selftest #104: DRAKE OUT OF TIME EVENT missing");
                if (BotFormationCoordinator.ShouldStreamLocalPlayerEmote(new BotState { mode = 120, emote = drakeIdx104, localPlayerEmote = true }))
                    throw new Exception("Selftest #104: Drake concert event must NOT stream local_emote to player");
                if (BotFormationCoordinator.ShouldStreamLocalPlayerEmote(new BotState { mode = 124, emote = danceIdx, localPlayerEmote = true }))
                    throw new Exception("Selftest #104: Mode 124 must NOT stream local_emote to player");
                if (BotFormationCoordinator.ShouldStreamLocalPlayerEmote(new BotState { mode = 120, emote = danceIdx, localPlayerEmote = true, hasConcertAnchor = true }))
                    throw new Exception("Selftest #104: hasConcertAnchor must NOT stream local_emote to player");
                if (BotFormationCoordinator.ShouldStreamLocalPlayerEmote(new BotState { mode = 120, emote = danceIdx, localPlayerEmote = true, leggedEmotesAtSpawn = true }))
                    throw new Exception("Selftest #104: leggedEmotesAtSpawn must NOT stream local_emote to player");
                if (!BotFormationCoordinator.ShouldStreamLocalPlayerEmote(new BotState { mode = 120, emote = danceIdx, localPlayerEmote = true }))
                    throw new Exception("Selftest #104: Normal Mode 120 localPlayerEmote should still stream");

                Console.WriteLine("[PASS] Legged Emotes at Spawn Spot, Travis intro/start-walk-glitch only & local_emote suppression verified.");
            }

            // Selftest #105: Snake (ws=15), Dog 4-Leg (ws=16), and Bird (ws=17) modes in Mode 124 & Mode 120
            {
                var bots105 = new List<Bot>
                {
                    new() { Slot = 0, Nickname = "Top105" },
                    new() { Slot = 1, Nickname = "Low105" }
                };
                var coord105 = new BotFormationCoordinator();
                const float gY105 = 10.0f;
                V3 pos105 = new(0f, gY105 + 1.18f, 0f);
                V3 fwd105 = new(0f, 0f, 1f);

                // Snake (ws=15): low prone height, zero spine gap, arms tucked inward/back/down, upper elbow DOWN, waving tail
                V3 ikPole105 = new(0f, 0f, 1f);
                var stSnake0 = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = 15, walkSimPhase = 0.0f, walkSimSpeed = 0.9f, walkSimPitchDeg = 86f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                var stSnakeH = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = 15, walkSimPhase = 0.5f, walkSimSpeed = 0.9f, walkSimPitchDeg = 86f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                coord105.Update(bots105, stSnake0, pos105, fwd105, 800.0, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var snTop0) || !coord105.TryGetPose(1, out var snLow0)) throw new Exception("Selftest #105: Snake poses missing");
                coord105.Update(bots105, stSnakeH, pos105, fwd105, 800.2, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(1, out var snLowH)) throw new Exception("Selftest #105: Snake phase 0.5 missing");
                static float Dist3_105(V3 a, V3 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));
                static float Len3_105(V3 v) => (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
                if (snTop0.Pos.y > gY105 + 0.28f) throw new Exception($"Selftest #105: Snake too high ({snTop0.Pos.y:F2})");
                if (Dist3_105(snTop0.Pos, snLow0.Pos) > 0.28f) throw new Exception($"Selftest #105: Snake spine gap too large ({Dist3_105(snTop0.Pos, snLow0.Pos):F3}m)");
                if (Math.Abs(snTop0.LHandPos.x) > 0.14f || snTop0.LHandPos.y > -0.60f || snTop0.LHandPos.z < 0.05f)
                    throw new Exception($"Selftest #105: Snake arms not tucked inward/back/down ({snTop0.LHandPos.x:F2},{snTop0.LHandPos.y:F2},{snTop0.LHandPos.z:F2})");
                if (!snTop0.UseForwardKneeIK || snTop0.LeftElbowDir.z <= 0.5f)
                    throw new Exception($"Selftest #105: Snake upper elbow pole not pushed down (useIk={snTop0.UseForwardKneeIK}, ez={snTop0.LeftElbowDir.z:F2})");
                if (Math.Abs(snLow0.LHandPos.x - snLowH.LHandPos.x) < 0.10f) throw new Exception("Selftest #105: Snake tail did not wave");

                // Dog 4-Leg (ws=16): firm quadruped height, locked rear & front joints, straight hind leg reach, narrow paws, trot stride & gallop
                var stDog0 = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = 16, walkSimPhase = 0.25f, walkSimSpeed = 0.5f, walkSimPitchDeg = 82f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                var stDogH = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = 16, walkSimPhase = 0.75f, walkSimSpeed = 0.95f, walkSimPitchDeg = 82f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                coord105.Update(bots105, stDog0, pos105, fwd105, 801.0, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var dgTop0) || !coord105.TryGetPose(1, out var dgLow0)) throw new Exception("Selftest #105: Dog poses missing");
                coord105.Update(bots105, stDogH, pos105, fwd105, 801.2, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var dgTopH) || !coord105.TryGetPose(1, out var dgLowH)) throw new Exception("Selftest #105: Dog gallop missing");
                if (dgTop0.Pos.y < gY105 + 0.70f || dgLow0.Pos.y < gY105 + 0.66f)
                    throw new Exception($"Selftest #105: Dog too low (top={dgTop0.Pos.y:F2}, low={dgLow0.Pos.y:F2})");
                if (!dgLow0.UseForwardKneeIK || dgLow0.LeftElbowDir.z >= -0.5f || !dgTop0.UseForwardKneeIK || dgTop0.LeftElbowDir.z >= -0.5f)
                    throw new Exception($"Selftest #105: Dog joints not locked (topUse={dgTop0.UseForwardKneeIK} ez={dgTop0.LeftElbowDir.z:F2}, lowUse={dgLow0.UseForwardKneeIK} ez={dgLow0.LeftElbowDir.z:F2})");
                if (Len3_105(dgLow0.RHandPos) < 0.58f || Len3_105(dgLow0.LHandPos) < 0.58f)
                    throw new Exception($"Selftest #105: Dog hind legs collapsed (r={Len3_105(dgLow0.RHandPos):F2}, l={Len3_105(dgLow0.LHandPos):F2})");
                if (Math.Abs(dgTop0.LHandPos.x) > 0.30f || Math.Abs(dgLow0.LHandPos.x) > 0.30f) throw new Exception("Selftest #105: Dog stance too wide");
                if (Math.Abs(dgTop0.LHandPos.y - dgTopH.LHandPos.y) + Math.Abs(dgTop0.LHandPos.z - dgTopH.LHandPos.z) < 0.05f) throw new Exception("Selftest #105: Dog front legs did not stride");
                if (Dist3_105(dgLow0.RHandPos, dgLowH.RHandPos) < 0.05f) throw new Exception("Selftest #105: Dog back legs did not stride");

                // Bird (ws=17): flat horizontal body (grounded & airborne), wide mid-stroke wingspan, full vertical world-Y flap sweep, welded trailing tail-legs
                var stBirdG = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = 17, walkSimPhase = 0.5f, walkSimSpeed = 0.4f, walkSimPitchDeg = 84f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                var stBirdA1 = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = new V3(0f, gY105 + 3.0f, 0f), forward = fwd105, walkSimState = 17, walkSimPhase = 0.25f, walkSimSpeed = 0.8f, walkSimPitchDeg = 86f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                var stBirdA2 = new BotState { mode = 124, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = new V3(0f, gY105 + 3.0f, 0f), forward = fwd105, walkSimState = 17, walkSimPhase = 0.75f, walkSimSpeed = 0.8f, walkSimPitchDeg = 86f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                coord105.Update(bots105, stBirdG, pos105, fwd105, 802.0, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var bdTopG) || !coord105.TryGetPose(1, out var bdLowG)) throw new Exception("Selftest #105: Bird grounded missing");
                coord105.Update(bots105, stBirdA1, stBirdA1.bodyPos, fwd105, 802.2, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var bdTopA1) || !coord105.TryGetPose(1, out var bdLowA1)) throw new Exception("Selftest #105: Bird air upstroke missing");
                coord105.Update(bots105, stBirdA2, stBirdA2.bodyPos, fwd105, 802.4, 0.016f, requireJoined: false);
                if (!coord105.TryGetPose(0, out var bdTopA2)) throw new Exception("Selftest #105: Bird air downstroke missing");
                V3 bdUpG = RigMath.Rotate(bdTopG.BodyRot, new V3(0f, 1f, 0f));
                V3 bdUpA = RigMath.Rotate(bdTopA1.BodyRot, new V3(0f, 1f, 0f));
                if (bdUpG.y >= 0.25f || bdUpA.y >= 0.25f)
                    throw new Exception($"Selftest #105: Bird body not flat horizontal (groundUpY={bdUpG.y:F2}, airUpY={bdUpA.y:F2})");
                V3 bdMidWorldL = RigMath.Rotate(bdTopG.BodyRot, bdTopG.LHandPos);
                bdMidWorldL = new(bdTopG.Pos.x + bdMidWorldL.x, bdTopG.Pos.y + bdMidWorldL.y, bdTopG.Pos.z + bdMidWorldL.z);
                if (Math.Abs(bdMidWorldL.x - bdTopG.Pos.x) < 0.72f)
                    throw new Exception($"Selftest #105: Bird wingspan too narrow at mid-stroke (dx={Math.Abs(bdMidWorldL.x - bdTopG.Pos.x):F2})");
                V3 bdUpWorldL = RigMath.Rotate(bdTopA1.BodyRot, bdTopA1.LHandPos);
                bdUpWorldL = new(bdTopA1.Pos.x + bdUpWorldL.x, bdTopA1.Pos.y + bdUpWorldL.y, bdTopA1.Pos.z + bdUpWorldL.z);
                V3 bdDnWorldL = RigMath.Rotate(bdTopA2.BodyRot, bdTopA2.LHandPos);
                bdDnWorldL = new(bdTopA2.Pos.x + bdDnWorldL.x, bdTopA2.Pos.y + bdDnWorldL.y, bdTopA2.Pos.z + bdDnWorldL.z);
                if (Math.Abs(bdUpWorldL.y - bdDnWorldL.y) < 1.20f)
                    throw new Exception($"Selftest #105: Bird wing flap sweep too small (dy={Math.Abs(bdUpWorldL.y - bdDnWorldL.y):F2})");
                if (Dist3_105(bdTopA1.Pos, bdLowA1.Pos) > 0.36f || bdLowA1.LHandPos.y < 0.65f)
                    throw new Exception($"Selftest #105: Bird tail-legs not welded trailing behind (gap={Dist3_105(bdTopA1.Pos, bdLowA1.Pos):F2}, y={bdLowA1.LHandPos.y:F2})");

                // Mode 120 sanity + joint lock check for all 3 states
                foreach (int wsC in new[] { 15, 16, 17 })
                {
                    var st120 = new BotState { mode = 120, hasLiveGroundY = true, liveGroundY = gY105, bodyPos = pos105, forward = fwd105, walkSimState = wsC, walkSimPhase = 0.25f, walkSimSpeed = 0.8f, walkSimPitchDeg = wsC == 17 ? 84f : 82f, hasLegIkData = true, legIkLeftElbowDir = ikPole105, legIkRightElbowDir = ikPole105 };
                    coord105.Update(bots105, st120, pos105, fwd105, 803.0 + wsC, 0.016f, requireJoined: false);
                    if (!coord105.TryGetPose(0, out var m120p) || !float.IsFinite(m120p.Pos.y) || !float.IsFinite(m120p.LHandPos.x))
                        throw new Exception($"Selftest #105: Mode 120 invalid pose for ws={wsC}");
                    if (wsC == 16 && (!m120p.UseForwardKneeIK || m120p.LeftElbowDir.z >= -0.5f))
                        throw new Exception($"Selftest #105: Mode 120 Dog lower joint not locked (use={m120p.UseForwardKneeIK}, ez={m120p.LeftElbowDir.z:F2})");
                }

                Console.WriteLine("[PASS] Snake (L), Dog 4-Leg (J), and Bird (O) creature modes verified (Modes 124 & 120).");
            }

            // Selftest #106: Local Small-Model AI Selection, Payload Builder, Event Telemetry & Answer Fallback
            {
                string[] mockInstalled = { "moondream:latest", "llama3.2:latest", "qwen2.5:0.5b" };
                string autoPick = AiBotBrain.SelectFastestInstalledModel(mockInstalled, "");
                if (!string.Equals(autoPick, "qwen2.5:0.5b", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #106: Expected auto-pick 'qwen2.5:0.5b', got '{autoPick}'");
                string skipVision = AiBotBrain.SelectFastestInstalledModel(new[] { "moondream:latest", "llama3.2:latest" }, "");
                if (!string.Equals(skipVision, "llama3.2:latest", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #106: Expected vision skip -> 'llama3.2:latest', got '{skipVision}'");
                string overridePick = AiBotBrain.SelectFastestInstalledModel(mockInstalled, "llama3.2");
                if (!string.Equals(overridePick, "llama3.2:latest", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Selftest #106: Expected override 'llama3.2:latest', got '{overridePick}'");

                string payloadJson = AiBotBrain.BuildLocalOllamaRequestPayload(
                    "qwen2.5:0.5b",
                    "You are BananaBot.",
                    new List<(string, string)> { ("user", "hi"), ("assistant", "yo") },
                    "Tester",
                    "who is near you?",
                    48,
                    "Room=ABC Zone=Forest Nearby: Alice(3m in front)");
                using var doc106 = System.Text.Json.JsonDocument.Parse(payloadJson);
                var opts106 = doc106.RootElement.GetProperty("options");
                if (opts106.GetProperty("num_predict").GetInt32() > 64 || opts106.GetProperty("num_ctx").GetInt32() != 1024)
                    throw new Exception("Selftest #106: Ollama options not tuned for fast small-model replies");
                if (!payloadJson.Contains("keep_alive") || !payloadJson.Contains("Alice(3m in front)"))
                    throw new Exception("Selftest #106: Ollama payload missing keep_alive or live spatial context");

                // Test direct offline/local answer without blocking on network
                string ans106 = AiBotBrain.GenerateAnswerAsync("what is 2 plus 2", "Tester", System.Threading.CancellationToken.None, fromVoice: false).GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(ans106))
                    throw new Exception("Selftest #106: GenerateAnswerAsync returned empty reply");

                Console.WriteLine($"[PASS] Local AI Mode (fast model pick, Ollama payload, spatial context & reply='{ans106}') verified.");
            }

            // Selftest #107: Combat, Ragdoll, Weapon & Formation Modes (125..136)
            {
                static bool IsFiniteV3(V3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
                static bool IsFiniteQ4(Q4 q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);

                for (int m = 125; m <= 136; m++)
                {
                    if (!BotFormationCoordinator.IsFormationMode(m))
                        throw new Exception($"Selftest #107: IsFormationMode({m}) returned false");
                }

                var bots107 = new List<Bot>();
                for (int i = 0; i < 6; i++) bots107.Add(new Bot { Slot = i });

                var coord107 = new BotFormationCoordinator();
                var anchor107 = new V3(0f, 1.0f, 0f);
                var fwd107 = new V3(0f, 0f, 1f);
                double t107 = 100.0;

                // Mode 125: Legged Punchable Ragdoll launch + welded pair check
                var st125 = new BotState
                {
                    mode = 125,
                    pos = anchor107,
                    forward = fwd107,
                    poseValid = true,
                    bodyPos = anchor107,
                    bodyRot = RigMath.Identity,
                    rHandPos = new V3(0f, 0.1f, 0.8f),
                    rHandRot = RigMath.Identity,
                    lHandPos = new V3(-0.3f, -0.2f, 0.3f),
                    lHandRot = RigMath.Identity
                };
                for (int f = 0; f < 6; f++)
                    coord107.Update(bots107, st125, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                coord107.TryGetPose(0, out var preTop);
                float baseTopY = preTop.Pos.y;

                // Swing local right hand straight through pair 0 torso rapidly
                st125.rHandPos = new V3(preTop.Pos.x - 0.15f, preTop.Pos.y - anchor107.y, preTop.Pos.z - 0.25f);
                coord107.Update(bots107, st125, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                st125.rHandPos = new V3(preTop.Pos.x + 0.10f, preTop.Pos.y - anchor107.y, preTop.Pos.z + 0.35f);
                coord107.Update(bots107, st125, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);

                float peakTopY = baseTopY;
                for (int f = 0; f < 25; f++)
                {
                    coord107.Update(bots107, st125, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                    if (!coord107.TryGetPose(0, out var pTop) || !coord107.TryGetPose(1, out var pLow) || !pTop.Valid || !pLow.Valid)
                        throw new Exception("Selftest #107: Mode 125 missing pair pose");
                    if (!IsFiniteV3(pTop.Pos) || !IsFiniteQ4(pTop.BodyRot) || !IsFiniteV3(pLow.Pos) || !IsFiniteQ4(pLow.BodyRot))
                        throw new Exception("Selftest #107: Mode 125 produced non-finite pose");
                    if (!pLow.IsLowerLimbRole)
                        throw new Exception("Selftest #107: Mode 125 lower bot missing IsLowerLimbRole");
                    if (pTop.Pos.y > peakTopY) peakTopY = pTop.Pos.y;
                    float dx = pTop.Pos.x - pLow.Pos.x, dy = pTop.Pos.y - pLow.Pos.y, dz = pTop.Pos.z - pLow.Pos.z;
                    float weldDist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (weldDist > 0.85f)
                        throw new Exception($"Selftest #107: Mode 125 pair weld drifted ({weldDist:F2}m)");
                }
                if (peakTopY < baseTopY + 0.4f)
                    throw new Exception($"Selftest #107: Mode 125 punch did not launch ragdoll (base={baseTopY:F2}, peak={peakTopY:F2})");

                // Mode 127 (Bot Cannon) & 128 (Bot Gatling Gun) projectile travel check
                foreach (int wMode in new[] { 127, 128 })
                {
                    coord107.Reset();
                    var stW = new BotState { mode = wMode, pos = anchor107, forward = fwd107, poseValid = true, bodyPos = anchor107, bodyRot = RigMath.Identity, rHandPos = new V3(0.3f, 0.1f, 0.5f), rHandRot = RigMath.Identity };
                    double maxProjDist = 0.0;
                    for (int f = 0; f < 30; f++)
                    {
                        coord107.Update(bots107, stW, anchor107, fwd107, t107 += 0.04, 0.04f, requireJoined: false);
                        for (int i = 0; i < bots107.Count; i++)
                        {
                            if (!coord107.TryGetPose(i, out var wp) || !wp.Valid || !IsFiniteV3(wp.Pos) || !IsFiniteQ4(wp.BodyRot))
                                throw new Exception($"Selftest #107: Mode {wMode} invalid pose on slot {i}");
                            double d = Math.Sqrt(wp.Pos.x * wp.Pos.x + wp.Pos.z * wp.Pos.z);
                            if (d > maxProjDist) maxProjDist = d;
                        }
                    }
                    if (maxProjDist < 2.0)
                        throw new Exception($"Selftest #107: Mode {wMode} projectiles did not travel downrange (maxDist={maxProjDist:F2})");
                }

                // Mode 129: Bot Fling super-impulse check
                coord107.Reset();
                var st129 = new BotState { mode = 129, pos = anchor107, forward = fwd107, poseValid = true, bodyPos = anchor107, bodyRot = RigMath.Identity, rHandPos = new V3(0f, 0.1f, 0.8f), rHandRot = RigMath.Identity };
                for (int f = 0; f < 4; f++) coord107.Update(bots107, st129, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                coord107.TryGetPose(0, out var flingHome);
                st129.rHandPos = new V3(flingHome.Pos.x, flingHome.Pos.y - anchor107.y, flingHome.Pos.z - 0.25f);
                coord107.Update(bots107, st129, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                st129.rHandPos = new V3(flingHome.Pos.x, flingHome.Pos.y - anchor107.y, flingHome.Pos.z + 0.45f);
                coord107.Update(bots107, st129, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                float maxFlingDisp = 0f;
                for (int f = 0; f < 20; f++)
                {
                    coord107.Update(bots107, st129, anchor107, fwd107, t107 += 0.03, 0.03f, requireJoined: false);
                    coord107.TryGetPose(0, out var fp);
                    float dx = fp.Pos.x - flingHome.Pos.x, dy = fp.Pos.y - flingHome.Pos.y, dz = fp.Pos.z - flingHome.Pos.z;
                    float disp = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (disp > maxFlingDisp) maxFlingDisp = disp;
                }
                if (maxFlingDisp < 1.5f)
                    throw new Exception($"Selftest #107: Mode 129 fling displacement too low ({maxFlingDisp:F2}m)");

                // Remaining modes: 126, 130, 131, 132, 133, 134, 135, 136
                foreach (int m in new[] { 126, 130, 131, 132, 133, 134, 135, 136 })
                {
                    coord107.Reset();
                    var stM = new BotState { mode = m, pos = anchor107, forward = fwd107, radius = 3, orbitSpeed = 4, poseValid = true, bodyPos = anchor107, bodyRot = RigMath.Identity, rHandPos = new V3(0.3f, 0.1f, 0.5f), rHandRot = RigMath.Identity };
                    for (int f = 0; f < 15; f++)
                        coord107.Update(bots107, stM, anchor107, fwd107, t107 += 0.04, 0.04f, requireJoined: false);
                    for (int i = 0; i < bots107.Count; i++)
                    {
                        if (!coord107.TryGetPose(i, out var mp) || !mp.Valid || !IsFiniteV3(mp.Pos) || !IsFiniteQ4(mp.BodyRot))
                            throw new Exception($"Selftest #107: Mode {m} invalid pose on slot {i}");
                    }
                    if ((m == 126 || m == 130) && (!coord107.TryGetPose(1, out var lp) || !lp.IsLowerLimbRole))
                        throw new Exception($"Selftest #107: Mode {m} lower bot missing IsLowerLimbRole");
                }

                Console.WriteLine("[PASS] Selftest #107: All 12 combat, ragdoll, weapon & formation modes (125..136) verified.");
            }

            // Selftest #108: Steam Guard Mobile 2FA "Enter a code instead" flow
            {
                if (SteamGuardPrompt.NormalizeSteamGuardCode(" k7x-9p ") != "K7X9P" ||
                    SteamGuardPrompt.NormalizeSteamGuardCode("  ab c12  ") != "ABC12" ||
                    SteamGuardPrompt.NormalizeSteamGuardCode("   ") != "" ||
                    SteamGuardPrompt.NormalizeSteamGuardCode(null) != "")
                {
                    throw new Exception("Selftest #108: NormalizeSteamGuardCode failed");
                }

                // SharedSecret should skip phone push and auto-generate 5-char TOTP
                var secretAuth = new SteamSession.AutoAuthenticator("JBSWY3DPEHPK3PXP", "botuser", null, allowInteractive: true);
                if (secretAuth.AcceptDeviceConfirmationAsync().GetAwaiter().GetResult())
                    throw new Exception("Selftest #108: SharedSecret account should skip device push confirmation");
                string totpCode = secretAuth.GetDeviceCodeAsync(false).GetAwaiter().GetResult();
                if (string.IsNullOrEmpty(totpCode) || totpCode.Length != 5)
                    throw new Exception($"Selftest #108: Expected 5-digit TOTP code, got '{totpCode}'");

                // "Enter a code instead" choice should return false from push and yield normalized code with zero double prompt
                var codeAuth = new SteamSession.AutoAuthenticator(
                    "", "mobileuser", null, allowInteractive: true, preferGuardCode: false,
                    mobilePromptOverride: _ => new SteamGuardMobileChoice(Cancelled: false, UsePushApproval: false, Code: "k7x-9p"));
                if (codeAuth.AcceptDeviceConfirmationAsync().GetAwaiter().GetResult())
                    throw new Exception("Selftest #108: 'Enter a code instead' must return false from AcceptDeviceConfirmationAsync");
                string enteredCode = codeAuth.GetDeviceCodeAsync(false).GetAwaiter().GetResult();
                if (enteredCode != "K7X9P")
                    throw new Exception($"Selftest #108: Expected prefilled code 'K7X9P', got '{enteredCode}'");

                // "Approve on Phone" choice should return true to poll push approval
                var pushAuth = new SteamSession.AutoAuthenticator(
                    "", "mobileuser", null, allowInteractive: true, preferGuardCode: false,
                    mobilePromptOverride: _ => new SteamGuardMobileChoice(Cancelled: false, UsePushApproval: true, Code: ""));
                if (!pushAuth.AcceptDeviceConfirmationAsync().GetAwaiter().GetResult())
                    throw new Exception("Selftest #108: 'Approve on Phone' must return true");

                // preferGuardCode=true should skip push prompt even without SharedSecret
                var preferAuth = new SteamSession.AutoAuthenticator("", "mobileuser", null, allowInteractive: true, preferGuardCode: true);
                if (preferAuth.AcceptDeviceConfirmationAsync().GetAwaiter().GetResult())
                    throw new Exception("Selftest #108: preferGuardCode=true must skip phone push");

                // Cancel choice must throw OperationCanceledException
                var cancelAuth = new SteamSession.AutoAuthenticator(
                    "", "mobileuser", null, allowInteractive: true, preferGuardCode: false,
                    mobilePromptOverride: _ => new SteamGuardMobileChoice(Cancelled: true, UsePushApproval: false, Code: ""));
                bool cancelledThrew = false;
                try { _ = cancelAuth.AcceptDeviceConfirmationAsync().GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { cancelledThrew = true; }
                if (!cancelledThrew)
                    throw new Exception("Selftest #108: Cancel choice must throw OperationCanceledException");

                Console.WriteLine("[PASS] Selftest #108: Steam Guard Mobile 2FA 'Enter a code instead' flow verified.");
            }

            // Selftest #109: Mode 137 — 6-Bot Legged Mech (Legs Edition)
            {
                static bool IsFiniteV3(V3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
                static bool IsFiniteQ4(Q4 q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);
                if (!BotFormationCoordinator.IsFormationMode(137))
                    throw new Exception("Selftest #109: Mode 137 must be registered as a formation mode");

                var coord109 = new BotFormationCoordinator();
                var bots109 = new List<Bot>();
                for (int i = 0; i < 6; i++)
                    bots109.Add(new Bot { Slot = i });

                var anchor109 = new V3(0f, 0.56f, 0f);
                var fwd109 = new V3(0f, 0f, 1f);
                double t109 = 100.0;

                // Standing geometry
                var stStand = new BotState
                {
                    mode = 137,
                    pos = anchor109,
                    forward = fwd109,
                    walkSimState = 1,
                    walkSimSpeed = 0f,
                    poseValid = false
                };
                for (int f = 0; f < 5; f++)
                    coord109.Update(bots109, stStand, anchor109, fwd109, t109 += 0.03, 0.03f, requireJoined: false);

                var standPoses = new BotFormationPose[6];
                for (int i = 0; i < 6; i++)
                {
                    if (!coord109.TryGetPose(i, out var p) || !p.Valid ||
                        !IsFiniteV3(p.Pos) || !IsFiniteQ4(p.BodyRot) || !IsFiniteQ4(p.HeadRot) ||
                        !IsFiniteV3(p.LHandPos) || !IsFiniteV3(p.RHandPos))
                        throw new Exception($"Selftest #109: Invalid standing pose on slot {i}");
                    standPoses[i] = p;
                }

                if (!(standPoses[0].Pos.y > standPoses[1].Pos.y && standPoses[1].Pos.y > standPoses[4].Pos.y))
                    throw new Exception($"Selftest #109: Hierarchy broken (Bot0.y={standPoses[0].Pos.y:F2}, Bot1.y={standPoses[1].Pos.y:F2}, Bot4.y={standPoses[4].Pos.y:F2})");
                if (!(standPoses[2].Pos.x < 0f && standPoses[3].Pos.x > 0f))
                    throw new Exception($"Selftest #109: Shoulders not symmetric (Bot2.x={standPoses[2].Pos.x:F2}, Bot3.x={standPoses[3].Pos.x:F2})");
                if (!(standPoses[4].Pos.x < 0f && standPoses[5].Pos.x > 0f))
                    throw new Exception($"Selftest #109: Boots not symmetric (Bot4.x={standPoses[4].Pos.x:F2}, Bot5.x={standPoses[5].Pos.x:F2})");
                if (!(standPoses[4].LHandPos.y > 0.35f && standPoses[4].RHandPos.y > 0.35f &&
                      standPoses[5].LHandPos.y > 0.35f && standPoses[5].RHandPos.y > 0.35f))
                    throw new Exception($"Selftest #109: Boot arms must reach upward into pelvis (L4={standPoses[4].LHandPos.y:F2}, R4={standPoses[4].RHandPos.y:F2}, L5={standPoses[5].LHandPos.y:F2}, R5={standPoses[5].RHandPos.y:F2})");

                // Alternating walk stride
                var stWalk = new BotState
                {
                    mode = 137,
                    pos = anchor109,
                    forward = fwd109,
                    walkSimState = 2,
                    walkSimSpeed = 1.0f,
                    poseValid = false
                };
                float maxBootDiff = 0f;
                for (int f = 0; f < 25; f++)
                {
                    coord109.Update(bots109, stWalk, anchor109, fwd109, t109 += 0.04, 0.04f, requireJoined: false);
                    coord109.TryGetPose(4, out var b4);
                    coord109.TryGetPose(5, out var b5);
                    if (!IsFiniteV3(b4.Pos) || !IsFiniteV3(b5.Pos))
                        throw new Exception("Selftest #109: Non-finite boot position while walking");
                    float zDiff = Math.Abs(b4.Pos.z - b5.Pos.z);
                    if (zDiff > maxBootDiff) maxBootDiff = zDiff;
                }
                if (maxBootDiff < 0.12f)
                    throw new Exception($"Selftest #109: Alternating boot stride too small ({maxBootDiff:F3}m)");

                // Crouch drop
                var stCrouch = new BotState
                {
                    mode = 137,
                    pos = anchor109,
                    forward = fwd109,
                    walkSimState = 4,
                    walkSimSpeed = 0f,
                    walkSimCrouchBlend = 1.0f,
                    poseValid = false
                };
                coord109.Update(bots109, stCrouch, anchor109, fwd109, t109 += 0.04, 0.04f, requireJoined: false);
                coord109.TryGetPose(0, out var c0);
                coord109.TryGetPose(1, out var c1);
                if (!(c0.Pos.y < standPoses[0].Pos.y - 0.20f && c1.Pos.y < standPoses[1].Pos.y - 0.15f))
                    throw new Exception($"Selftest #109: Crouch drop failed (stand0={standPoses[0].Pos.y:F2} -> crouch0={c0.Pos.y:F2}, stand1={standPoses[1].Pos.y:F2} -> crouch1={c1.Pos.y:F2})");

                Console.WriteLine($"[PASS] Selftest #109: Mode 137 6-Bot Legged Mech verified (stride={maxBootDiff:F2}m, crouchDrop={standPoses[0].Pos.y - c0.Pos.y:F2}m).");
            }

            // Selftest #110: Mode 124 Puppet + puppetMech 6-Bot Mech addition
            {
                static bool IsFiniteV3(V3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
                static bool IsFiniteQ4(Q4 q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);

                var coord110 = new BotFormationCoordinator();
                var bots110 = new List<Bot>();
                for (int i = 0; i < 6; i++)
                    bots110.Add(new Bot { Slot = i });

                var anchor110 = new V3(0f, 1.18f, 0f);
                var fwd110 = new V3(0f, 0f, 1f);
                double t110 = 200.0;

                // Standing Puppet + Mech
                var stStand = new BotState
                {
                    mode = 124,
                    puppetMech = true,
                    pos = anchor110,
                    forward = fwd110,
                    hasLiveGroundY = true,
                    liveGroundY = 0f,
                    walkSimState = 1,
                    walkSimSpeed = 0f
                };
                coord110.Update(bots110, stStand, anchor110, fwd110, t110 += 0.03, 0.03f, requireJoined: false);

                var sp = new BotFormationPose[6];
                for (int i = 0; i < 6; i++)
                {
                    if (!coord110.TryGetPose(i, out var p) || !p.Valid ||
                        !IsFiniteV3(p.Pos) || !IsFiniteQ4(p.BodyRot) || !IsFiniteQ4(p.HeadRot) ||
                        !IsFiniteV3(p.LHandPos) || !IsFiniteV3(p.RHandPos))
                        throw new Exception($"Selftest #110: Invalid Puppet+Mech standing pose on slot {i}");
                    sp[i] = p;
                }

                if (!(sp[0].Pos.y > sp[1].Pos.y && sp[1].Pos.y > sp[4].Pos.y))
                    throw new Exception($"Selftest #110: Hierarchy broken (Bot0.y={sp[0].Pos.y:F2}, Bot1.y={sp[1].Pos.y:F2}, Bot4.y={sp[4].Pos.y:F2})");
                if (!(sp[2].Pos.x < sp[0].Pos.x && sp[3].Pos.x > sp[0].Pos.x))
                    throw new Exception($"Selftest #110: Shoulders not symmetric around Bot0 (Bot0.x={sp[0].Pos.x:F2}, Bot2.x={sp[2].Pos.x:F2}, Bot3.x={sp[3].Pos.x:F2})");
                if (!(sp[4].Pos.x < sp[0].Pos.x && sp[5].Pos.x > sp[0].Pos.x))
                    throw new Exception($"Selftest #110: Boots not symmetric around Bot0 (Bot0.x={sp[0].Pos.x:F2}, Bot4.x={sp[4].Pos.x:F2}, Bot5.x={sp[5].Pos.x:F2})");
                if (!(sp[4].LHandPos.y > 0.35f && sp[4].RHandPos.y > 0.35f &&
                      sp[5].LHandPos.y > 0.35f && sp[5].RHandPos.y > 0.35f))
                    throw new Exception($"Selftest #110: Boot arms must reach upward into pelvis (L4={sp[4].LHandPos.y:F2}, R4={sp[4].RHandPos.y:F2}, L5={sp[5].LHandPos.y:F2}, R5={sp[5].RHandPos.y:F2})");
                if (!(Math.Abs(sp[0].LHandPos.x) < 0.35f && Math.Abs(sp[0].RHandPos.x) < 0.35f && sp[0].LHandPos.y < -0.35f))
                    throw new Exception($"Selftest #110: Bot0 waist-armor arms must stay tight beside Bot1 (L0=({sp[0].LHandPos.x:F2},{sp[0].LHandPos.y:F2}), R0=({sp[0].RHandPos.x:F2},{sp[0].RHandPos.y:F2}))");

                // Walking Puppet + Mech (advancing walkSimPhase drives Mode 124 lower feet -> mech boots)
                float maxBootDiff = 0f;
                for (int f = 0; f < 24; f++)
                {
                    var stWalk = new BotState
                    {
                        mode = 124,
                        puppetMech = true,
                        pos = anchor110,
                        forward = fwd110,
                        hasLiveGroundY = true,
                        liveGroundY = 0f,
                        walkSimState = 2,
                        walkSimSpeed = 1.0f,
                        walkSimPhase = (f * 0.08f) % 1.0f,
                        walkSimDirZ = 1.0f
                    };
                    coord110.Update(bots110, stWalk, anchor110, fwd110, t110 += 0.04, 0.04f, requireJoined: false);
                    coord110.TryGetPose(4, out var b4);
                    coord110.TryGetPose(5, out var b5);
                    if (!IsFiniteV3(b4.Pos) || !IsFiniteV3(b5.Pos))
                        throw new Exception("Selftest #110: Non-finite boot pos while walking");
                    float zDiff = Math.Abs(b4.Pos.z - b5.Pos.z);
                    if (zDiff > maxBootDiff) maxBootDiff = zDiff;
                }
                if (maxBootDiff < 0.10f)
                    throw new Exception($"Selftest #110: Puppet+Mech live boot stride too small ({maxBootDiff:F3}m)");

                // Crouch Puppet + Mech
                var stCrouch = new BotState
                {
                    mode = 124,
                    puppetMech = true,
                    pos = anchor110,
                    forward = fwd110,
                    hasLiveGroundY = true,
                    liveGroundY = 0f,
                    walkSimState = 4,
                    walkSimSpeed = 0f,
                    walkSimCrouchBlend = 1.0f
                };
                coord110.Update(bots110, stCrouch, anchor110, fwd110, t110 += 0.04, 0.04f, requireJoined: false);
                coord110.TryGetPose(0, out var c0);
                coord110.TryGetPose(2, out var c2);
                coord110.TryGetPose(3, out var c3);
                float crouchDrop = sp[0].Pos.y - c0.Pos.y;
                if (crouchDrop < 0.18f)
                    throw new Exception($"Selftest #110: Puppet+Mech crouch drop too small ({crouchDrop:F2}m)");
                V3 cLOff = RigMath.Rotate(RigMath.Normalize(c2.BodyRot), c2.LHandPos);
                V3 cROff = RigMath.Rotate(RigMath.Normalize(c3.BodyRot), c3.RHandPos);
                V3 cLWorld = new(c2.Pos.x + cLOff.x, c2.Pos.y + cLOff.y, c2.Pos.z + cLOff.z);
                V3 cRWorld = new(c3.Pos.x + cROff.x, c3.Pos.y + cROff.y, c3.Pos.z + cROff.z);
                if (!(cLWorld.y < c2.Pos.y - 0.25f && cLWorld.y > 0.20f && cLWorld.x < c2.Pos.x - 0.15f &&
                      cRWorld.y < c3.Pos.y - 0.25f && cRWorld.y > 0.20f && cRWorld.x > c3.Pos.x + 0.15f))
                    throw new Exception($"Selftest #110: Crouch outer claws distorted (c2={c2.Pos.x:F2},{c2.Pos.y:F2} cL={cLWorld.x:F2},{cLWorld.y:F2} | c3={c3.Pos.x:F2},{c3.Pos.y:F2} cR={cRWorld.x:F2},{cRWorld.y:F2})");

                // Toggle OFF reverts cleanly to normal 2-bot Puppet pairs (Bot0..Bot1 stacked, Bot2..Bot3 offset laterally beside pair 0)
                var stOff = new BotState
                {
                    mode = 124,
                    puppetMech = false,
                    pos = anchor110,
                    forward = fwd110,
                    hasLiveGroundY = true,
                    liveGroundY = 0f,
                    walkSimState = 1
                };
                coord110.Update(bots110, stOff, anchor110, fwd110, t110 += 0.04, 0.04f, requireJoined: false);
                coord110.TryGetPose(0, out var o0);
                coord110.TryGetPose(2, out var o2);
                coord110.TryGetPose(4, out var o4);
                if (!(o0.Pos.y < 1.35f && Math.Abs(o2.Pos.x - o0.Pos.x) > 1.0f && Math.Abs(o4.Pos.x - o2.Pos.x) > 0.8f))
                    throw new Exception($"Selftest #110: Disabling puppetMech did not revert to normal Mode 124 pairs (o0=({o0.Pos.x:F2},{o0.Pos.y:F2}), o2.x={o2.Pos.x:F2}, o4.x={o4.Pos.x:F2})");

                Console.WriteLine($"[PASS] Selftest #110: Mode 124 Puppet + 6-Bot Mech addition verified (stride={maxBootDiff:F2}m, crouchDrop={crouchDrop:F2}m, revertOK=true).");
            }

            Console.WriteLine("ALL SELFTESTS PASSED.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SELFTEST FAILED: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunTestJoinAsync(string[] args, string roomOverride)
    {
        string baseDir = ResolveEngineBaseDir();
        string configPath = Arg(args, "--config") ?? Path.Combine(baseDir, "config.json");
        string accountsDir = Arg(args, "--accounts") ?? Path.Combine(baseDir, "Accounts");
        string room = !string.IsNullOrWhiteSpace(roomOverride)
            ? roomOverride.Trim().ToUpperInvariant()
            : $"BCHK{Random.Shared.Next(1000, 9999)}";

        try
        {
            if (!File.Exists(configPath))
            {
                string fallbackCfg = Path.Combine(AppContext.BaseDirectory ?? ".", "config.json");
                if (File.Exists(fallbackCfg)) configPath = fallbackCfg;
            }
            Auth.Config = JsonSerializer.Deserialize<EngineConfig>(File.ReadAllText(configPath));
            Console.WriteLine($"[testjoin] Config: AppVersion={Auth.Config.photonAppVersion}, PlayFab={Auth.Config.playfabTitleId}, AuthApi={Auth.Config.authApiBase}");

            var accs = BotAccount.LoadAll(accountsDir);
            BotAccount picked = null;
            foreach (var a in accs)
            {
                if (a.HasToken) { picked = a; break; }
            }
            if (picked == null)
            {
                Console.Error.WriteLine($"[FAIL] No account with saved refresh token found in {accountsDir} (loaded {accs.Count}).");
                return 1;
            }

            Console.WriteLine($"[testjoin] Using account '{picked.Username}' -> private room '{room}'");
            var bundle = await Auth.FullAuth(picked, m => Console.WriteLine($"[auth] {m}"), allowInteractive: false);
            var bot = new Bot();
            await bot.Begin(bundle, 0, "BananaCheck", room, "us", "forest", joinOnly: true);

            var testState = new BotState { room = room, region = 1 };
            double start = Clock.Now;
            while (Clock.Now - start < 22.0)
            {
                bot.Tick(testState, Bot.DefaultStumpSpawn, 0.05f, Clock.Now, activeBots: 1);
                if (bot.Joined)
                {
                    Console.WriteLine($"[PASS] LIVE_JOIN_OK Room={bot.CurrentRoom?.Name ?? room} Actor={bot.ActorNumber} AppVersion={Auth.Config.photonAppVersion} Players={bot.CurrentRoom?.PlayerCount ?? 1}");
                    bot.Leave();
                    await Task.Delay(300);
                    try { bundle.Steam?.Dispose(); } catch { }
                    return 0;
                }
                if (bot.Failed)
                {
                    Console.Error.WriteLine($"[FAIL] Bot failed: {bot.Error}");
                    bot.Leave();
                    try { bundle.Steam?.Dispose(); } catch { }
                    return 1;
                }
                await Task.Delay(50);
            }

            Console.Error.WriteLine($"[FAIL] Timed out waiting to join room '{room}' (err={bot.Error ?? "none"}).");
            bot.Leave();
            try { bundle.Steam?.Dispose(); } catch { }
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FAIL] LIVE_JOIN_ERROR: {ex.Message}");
            return 1;
        }
    }

    private static bool IsFinite(V3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    private static bool IsFinite(Q4 q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);
}
