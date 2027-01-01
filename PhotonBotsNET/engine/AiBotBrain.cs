using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BotEngine;

public sealed class AiConfig
{
    public bool ListenLobby { get; set; } = true;
    public bool ListenOwnMic { get; set; } = false;
    public string VoiceName { get; set; } = "Microsoft David Desktop";
    public int SpeechRate { get; set; } = 0; // -6.. +6
    public float TtsVolume { get; set; } = 1.25f; // 0.. 2.0
    public string WakeWord { get; set; } = ""; // empty = direct lobby conversation; set e.g. "Hey BananaBot" to require wake word
    public string LocalModelName { get; set; } = ""; // empty = auto-pick fastest small local Ollama model
    public bool AutoStartLocalOllama { get; set; } = true;
    public string ApiBaseUrl { get; set; } = ""; // optional OpenAI/Groq/Ollama compatible base URL
    public string ApiKey { get; set; } = "";
    public string ApiModel { get; set; } = "gpt-4o-mini";
    public string SystemPrompt { get; set; } =
        "You are BananaBot, a funny, friendly male Gorilla Tag AI player walking around the map. " +
        "Keep every reply short (1 to 2 sentences), natural for text-to-speech, with no emojis or markdown.";
    public float VadThreshold { get; set; } = 0.015f;
    public int MinSpeechMs { get; set; } = 250;
    public int VoicePauseEndMs { get; set; } = 550;
    public int ListenMode { get; set; } = 0; // 0 = All Lobby Players, 1 = Target Only, 2 = Selected People (Whitelist)
    public List<string> AllowedSpeakers { get; set; } = new();
    public bool WaitForTargetSilence { get; set; } = true;
}

public static class AiBotBrain
{
    private const int InRate = 24000;
    private const int SttRate = 16000;
    private const int MaxUtteranceSamples = InRate * 6; // 6s max utterance
    private const int PreRollSamples = InRate / 2; // 500ms pre-roll so "Hey..." is never clipped
    private const int MaxHistoryMessages = 10;
    private const double WakeFollowUpSeconds = 20.0;

    private static readonly object cfgGate = new();
    private static readonly object vadGate = new();
    private static readonly object histGate = new();
    private static readonly object logGate = new();

    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private static readonly HttpClient ollamaProbeHttp = new() { Timeout = TimeSpan.FromMilliseconds(1500) };
    private static readonly HttpClient ollamaHttp = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly HttpClient ollamaPullHttp = new() { Timeout = TimeSpan.FromMinutes(15) };
    private const string LocalOllamaBaseUrl = "http://127.0.0.1:11434";
    private static readonly object ollamaGate = new();
    private static string[] installedLocalModels = Array.Empty<string>();
    private static double lastOllamaProbeAt = -100.0;
    private static bool lastOllamaAvailable;
    private static bool ollamaWarmInFlight;
    private static bool ollamaStartAttempted;
    private static readonly Random rng = new();

    private static readonly object synthGate = new();
    private static readonly SemaphoreSlim ttsPlayGate = new(1, 1);
    private static CancellationTokenSource ttsSpeakCts = new();
    private static SpeechSynthesizer sharedSynth;
    private static string sharedSynthVoice;
    private static int sharedSynthRate = int.MinValue;
    private static SpeechRecognitionEngine workerRecognizer;
    private static string workerGrammarWake = null;

    private const int MaxTtsCacheEntries = 48;
    private static readonly object cacheGate = new();
    private static readonly Dictionary<string, (float[] Pcm, string VoiceName)> ttsCache = new(StringComparer.Ordinal);
    private static readonly LinkedList<string> ttsCacheOrder = new();

    public static volatile int RuntimeListenModeOverride = -1; // -1 = use Config.ListenMode, 0..2 = override
    public static volatile int RuntimePersonaOverride = 0;       // 0=Chill, 1=Fast Roast, 2=Hype, 3=Ghost
    public static volatile int TargetSpeakerActor;
    public static volatile string TargetSpeakerName = "";
    public static volatile int LocalPlayerActor;
    public static volatile string RuntimeAllowedSpeakersCsv = "";

    private static AiConfig config = new();
    private static string configPath = Path.Combine(AppContext.BaseDirectory, "ai_config.json");

    private static volatile bool enabled;
    private static volatile bool isThinking;
    private static volatile bool isSpeakingFlag;
    public static volatile bool WaitingForTarget;
    private static volatile bool workerStarted;
    private static volatile string activeVoiceName = "Microsoft David Desktop";
    private static volatile string lastSpeakerName = "";
    private static volatile string lastHeardText = "";
    private static volatile string lastReplyText = "";
    private static volatile int lastSpeakerActor;
    private static double lastSpeechActivityAt = -100.0;
    private static double lastReplyAt = -100.0;
    private static double ignoreInputUntil = -100.0;
    private static readonly object echoGate = new();
    private static string lastSpokenEchoGuard = "";
    private static double lastSpokenEchoUntil = -100.0;

    private static void RecordEchoGuard(string text, int pcmLen24k)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        double durSec = Math.Clamp(pcmLen24k / (double)InRate, 1.0, 12.0);
        lock (echoGate)
        {
            lastSpokenEchoGuard = text.ToLowerInvariant();
            lastSpokenEchoUntil = Clock.Now + durSec + 2.5;
        }
    }

    internal static bool IsLikelySelfEcho(string heard, string lastSpoken)
    {
        if (string.IsNullOrWhiteSpace(heard)) return false;
        string h = heard.ToLowerInvariant();
        if (h.Contains("didnt quite catch that") || h.Contains("didn't quite catch that") ||
            h.Contains("say hey banana") || h.Contains("what's up") || h.Contains("yeah what"))
            return true;
        if (string.IsNullOrWhiteSpace(lastSpoken)) return false;

        static HashSet<string> Tokens(string s)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (sb.Length > 0)
                {
                    if (sb.Length >= 3) set.Add(sb.ToString());
                    sb.Clear();
                }
            }
            if (sb.Length >= 3) set.Add(sb.ToString());
            return set;
        }

        var hTok = Tokens(h);
        if (hTok.Count < 3) return false;
        var sTok = Tokens(lastSpoken);
        if (sTok.Count == 0) return false;
        int overlap = 0;
        foreach (var w in hTok)
            if (sTok.Contains(w)) overlap++;
        return overlap >= Math.Max(2, (int)Math.Ceiling(hTok.Count * 0.55));
    }

    private sealed class SpeakerBuffer
    {
        public int ActorNr;
        public string Name = "Player";
        public readonly List<short> PreRoll = new(PreRollSamples);
        public readonly List<short> Active = new(InRate * 3);
        public bool InSpeech;
        public double StartedAt;
        public double LastLoudAt;
        public float NoiseFloor = 0.004f;
    }

    private sealed class UtteranceJob
    {
        public int ActorNr;
        public string SpeakerName;
        public byte[] Wav16k;
        public string DirectQuestion;
    }

    public sealed class AiVoiceCommand
    {
        public string Kind = "mode"; // "mode", "emote", "freeze", "tp", "soundboard", "botcount"
        public int Mode = -1;
        public int Emote = -1;
        public int BotCount = -1;
        public string TargetName = "";
        public bool Freeze;
        public bool Teleport;
        public int SoundboardIndex = -1;
        public bool StopSoundboard;
        public string Reply = "Got it!";
    }

    public static volatile bool VoiceCommandsEnabled = true;
    private static readonly ConcurrentQueue<AiVoiceCommand> pendingVoiceCommands = new();

    public static bool TryDequeueVoiceCommand(out AiVoiceCommand cmd) => pendingVoiceCommands.TryDequeue(out cmd);

    internal static bool TryMatchSoundboardQuery(string query, out int index, out string matchedName, out int bestScore)
    {
        index = -1;
        matchedName = "";
        bestScore = 0;
        if (string.IsNullOrWhiteSpace(query)) return false;

        var list = SoundboardLibrary.GetEntriesSnapshot();
        if (list == null || list.Count == 0) return false;

        string q = Regex.Replace(query.Trim().ToLowerInvariant(), @"[^\p{L}\p{N}\s]+", " ");
        q = Regex.Replace(q, @"\s+", " ").Trim();
        if (q.Length == 0) return false;

        if (q == "random" || q == "anything" || q == "something")
        {
            var pick = list[Math.Abs(Environment.TickCount) % list.Count];
            index = pick.Index;
            matchedName = pick.Name;
            bestScore = 100;
            return true;
        }

        string[] qWords = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < list.Count; i++)
        {
            var entry = list[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.Name)) continue;
            string nameNorm = Regex.Replace(entry.Name.ToLowerInvariant(), @"[^\p{L}\p{N}\s]+", " ");
            nameNorm = Regex.Replace(nameNorm, @"\s+", " ").Trim();
            string catNorm = Regex.Replace((entry.Category ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}\s]+", " ");
            catNorm = Regex.Replace(catNorm, @"\s+", " ").Trim();

            int score = 0;
            if (nameNorm == q) score = 100;
            else if (nameNorm.Contains(q, StringComparison.Ordinal)) score = 75;
            else if (q.Contains(nameNorm, StringComparison.Ordinal) && nameNorm.Length >= 3) score = 65;
            else if (catNorm.Length >= 2 && catNorm.Contains(q, StringComparison.Ordinal)) score = 45;
            else
            {
                int overlap = 0;
                for (int w = 0; w < qWords.Length; w++)
                {
                    if (qWords[w].Length >= 2 && nameNorm.Contains(qWords[w], StringComparison.Ordinal))
                        overlap += 20;
                }
                score = overlap;
            }

            if (score > bestScore)
            {
                bestScore = score;
                index = entry.Index;
                matchedName = entry.Name;
            }
        }

        return bestScore >= 20 && index >= 0;
    }

    internal static bool TryMatchSoundboardQuery(string query, out int index, out string matchedName)
        => TryMatchSoundboardQuery(query, out index, out matchedName, out _);

    /// <summary>Parses natural spoken commands (e.g. "follow me", "giant mech", "pirate ship", "dance", "freeze", "play sound...").</summary>
    internal static bool TryParseVoiceCommand(string text, out AiVoiceCommand cmd)
    {
        cmd = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string lower = Regex.Replace(text.Trim().ToLowerInvariant(), @"[^\p{L}\p{N}\s']", " ");
        lower = Regex.Replace(lower, @"\s+", " ").Trim();
        if (lower.Length < 3) return false;

        // Soundboard DJ commands
        if (Regex.IsMatch(lower, @"\b(stop sound|stop soundboard|stop audio|mute soundboard|silence sound)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "soundboard", StopSoundboard = true, Reply = "Stopping the soundboard!" };
            return true;
        }
        var mSbExplicit = Regex.Match(lower, @"\b(?:play sound|soundboard|play sfx|play clip)\s+(.+)$");
        if (mSbExplicit.Success)
        {
            string sbQuery = mSbExplicit.Groups[1].Value.Trim();
            if (TryMatchSoundboardQuery(sbQuery, out int sbIdx, out string sbName))
            {
                cmd = new AiVoiceCommand { Kind = "soundboard", SoundboardIndex = sbIdx, Reply = $"Playing {sbName}!" };
                return true;
            }
        }
        if (!Regex.IsMatch(lower, @"\b(simon says|trivia|quiz|emote|dance)\b"))
        {
            var mSbPlay = Regex.Match(lower, @"\bplay\s+(.+)$");
            if (mSbPlay.Success)
            {
                string sbQuery = mSbPlay.Groups[1].Value.Trim();
                if (TryMatchSoundboardQuery(sbQuery, out int sbIdx, out string sbName, out int score) && score >= 45)
                {
                    cmd = new AiVoiceCommand { Kind = "soundboard", SoundboardIndex = sbIdx, Reply = $"Playing {sbName}!" };
                    return true;
                }
            }
        }

        // Action commands & Hands-Free Voice Macros
        if (Regex.IsMatch(lower, @"\b(stop dancing|stop emote|cancel emote|no dancing)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "emote", Emote = -1, Reply = "Stopping the dance." };
            return true;
        }
        var mDanceNamed = Regex.Match(lower, @"\b(?:dance|do emote|emote)\s+(.+)$");
        if (mDanceNamed.Success)
        {
            string qEmote = mDanceNamed.Groups[1].Value.Trim();
            var allEmotes = FortniteEmoteCatalog.All;
            if (allEmotes != null && qEmote.Length >= 2)
            {
                int bestIdx = -1;
                string bestName = "";
                for (int i = 0; i < allEmotes.Count; i++)
                {
                    string en = (allEmotes[i].Title ?? "").ToLowerInvariant();
                    if (en == qEmote) { bestIdx = allEmotes[i].Index; bestName = allEmotes[i].Title; break; }
                    if (bestIdx < 0 && en.Contains(qEmote)) { bestIdx = allEmotes[i].Index; bestName = allEmotes[i].Title; }
                }
                if (bestIdx >= 0)
                {
                    cmd = new AiVoiceCommand { Kind = "emote", Emote = bestIdx, Reply = $"Dancing {bestName}." };
                    return true;
                }
            }
        }
        if (Regex.IsMatch(lower, @"\b(do a dance|start dancing|dance|emote|boogie)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "emote", Emote = 0, Reply = "Let's dance." };
            return true;
        }
        var mBotCnt = Regex.Match(lower, @"\b(?:set bots|spawn|bots)\s+(\d{1,2})\b");
        if (mBotCnt.Success && int.TryParse(mBotCnt.Groups[1].Value, out int wantBots))
        {
            int clamped = Math.Clamp(wantBots, 1, 20);
            cmd = new AiVoiceCommand { Kind = "botcount", BotCount = clamped, Reply = $"Setting bot count to {clamped}." };
            return true;
        }
        if (Regex.IsMatch(lower, @"\b(parkour|wall climb|climb after me)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "mode", Mode = 101, Reply = "Starting wall-climb parkour trail." };
            return true;
        }
        if (Regex.IsMatch(lower, @"\b(punch mod|ragdoll)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "mode", Mode = 102, Reply = "Switching to Punch Mod with ragdoll physics." };
            return true;
        }
        var mOrbitPlayer = Regex.Match(lower, @"\b(?:orbit|circle)\s+([a-z0-9_]{2,20})\b");
        if (mOrbitPlayer.Success)
        {
            string arg = mOrbitPlayer.Groups[1].Value;
            if (arg != "me" && arg != "us" && arg != "around")
            {
                cmd = new AiVoiceCommand { Kind = "mode", Mode = 2, TargetName = arg, Reply = $"Orbiting {arg}." };
                return true;
            }
        }
        var mFollowPlayer = Regex.Match(lower, @"\bfollow\s+([a-z0-9_]{2,20})\b");
        if (mFollowPlayer.Success)
        {
            string arg = mFollowPlayer.Groups[1].Value;
            if (arg != "me" && arg != "us")
            {
                cmd = new AiVoiceCommand { Kind = "mode", Mode = 5, TargetName = arg, Reply = $"Following {arg}." };
                return true;
            }
        }
        if (Regex.IsMatch(lower, @"\b(unfreeze|keep moving|resume|go ahead)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "freeze", Freeze = false, Reply = "Unfreezing now." };
            return true;
        }
        if (Regex.IsMatch(lower, @"\b(freeze|stop moving|stay there|halt|pause)\b") || lower == "stop")
        {
            cmd = new AiVoiceCommand { Kind = "freeze", Freeze = true, Reply = "Freezing right here." };
            return true;
        }
        if (Regex.IsMatch(lower, @"\b(recall|come here|teleport|tp to me|warp here|over here)\b"))
        {
            cmd = new AiVoiceCommand { Kind = "tp", Teleport = true, Reply = "Recalling bots to you." };
            return true;
        }

        // Mode & Combination commands
        (string Pattern, int Mode, string Reply)[] modeRules =
        {
            (@"\b(king kong|rideable gorilla|rideable king kong|giant gorilla)\b", 86, "Forming Rideable King Kong!"),
            (@"\b(flying wing|jet pack|jetpack|wings mode|bark fly)\b", 87, "Attaching Flying Wings! Use sticks to fly!"),
            (@"\b(scaled spider|giant hydra|mega spider|spider hydra)\b", 88, "Scaling up the Giant Spider Hydra!"),
            (@"\b(monke throne|royal chariot|throne|chariot)\b", 89, "Summoning the Royal Monke Throne!"),
            (@"\b(trampoline|launch pad|bounce pad)\b", 90, "Locking hands into a Trampoline Launch Pad!"),
            (@"\b(fight club|bipedal boxing|boxing match)\b", 91, "Starting Bipedal Fight Club!"),
            (@"\b(bipedal squad|squad sync|v formation bipedal)\b", 92, "Forming Bipedal Squad Sync!"),
            (@"\b(grabbable bipedal|bipedal puppet|grab bipedal|pose bipedal|orient bipedal)\b", 93, "Switching to Grabbable Linked Bipedal! Grab and pose them!"),
            (@"\b(scaled bipedal|mega bipedal|giant bipedal)\b", 85, "Scaling all bots into a giant Bipedal Monke!"),
            (@"\b(ai bipedal|smart bipedal)\b", 79, "Activating AI Bipedal Monke!"),
            (@"\b(my legs|give me legs|player legs|menu user legs)\b", 120, "Attaching animated legs under you!"),
            (@"\b(giant avatar|gorilla avatar|full body puppet)\b", 121, "Forming Giant Gorilla Avatar in the sky!"),
            (@"\b(ghost blink|blink teleport|ghost flicker)\b", 122, "Activating Ghost Blink Teleport!"),
            (@"\b(head stack|head totem|stack on my head)\b", 123, "Stacking bots on your head!"),
            (@"\b(bipedal|two legs|stand on two legs|walk like a human)\b", 78, "Linking up into Bipedal Monke!"),
            (@"\b(slenderman|slender man|tall stalker)\b", 80, "Summoning Giant Slenderman!"),
            (@"\b(centaur|horse man)\b", 81, "Forming the 4-Bot Centaur!"),
            (@"\b(rocket ship|rocket|spaceship blast)\b", 56, "Launching the rocket ship!"),
            (@"\b(hot air balloon|balloon)\b", 57, "Floating up in the hot air balloon!"),
            (@"\b(submarine|sub)\b", 58, "Diving in the submarine!"),
            (@"\b(speedboat|jet ski|jetski)\b", 59, "Speeding up the speedboat!"),
            (@"\b(pirate ship|sailboat|ship|boat)\b", 48, "All aboard the pirate ship!"),
            (@"\b(tarantula|giant spider)\b", 60, "Summoning the giant tarantula!"),
            (@"\b(t rex|trex|dinosaur|dino)\b", 61, "Rawr! Giant T-Rex stomping in!"),
            (@"\b(party bus|double decker|bus)\b", 62, "All aboard the double-decker party bus!"),
            (@"\b(windmill|giant windmill)\b", 63, "Spinning up the giant windmill!"),
            (@"\b(magic carpet|flying carpet|carpet)\b", 64, "A whole new world on the magic carpet!"),
            (@"\b(godzilla|boxing robot|kaiju)\b", 65, "Giant boxing Godzilla online!"),
            (@"\b(domino wave|mexican wave|stadium wave)\b", 66, "Doing the domino wave!"),
            (@"\b(backflip|cartwheel|flip troupe|do a flip)\b", 67, "Watch this backflip troupe!"),
            (@"\b(breakdance|headspin|break dance)\b", 68, "Breakdance crew dropping in!"),
            (@"\b(conga chain|hand holding conga|hold hands)\b", 69, "Grab a hand for the conga chain!"),
            (@"\b(zero g|moonwalk|matrix dodge|matrix)\b", 70, "Going zero-G matrix mode!"),
            (@"\b(gorilla train|subway|train|choo choo)\b", 49, "All aboard the BananaBot train!"),
            (@"\b(hydra|cobra|giant snake|snake)\b", 50, "Summoning the Cobra Hydra!"),
            (@"\b(monster truck|race car|truck|car)\b", 51, "Revving up the monster truck!"),
            (@"\b(ferris wheel|carousel|merry go round)\b", 52, "Spinning up the Ferris wheel!"),
            (@"\b(trivia|quiz|quiz game)\b", 53, "Starting trivia! Get ready!"),
            (@"\b(narrator|commentator|play by play)\b", 54, "Going live with lobby commentary!"),
            (@"\b(cheer squad|superhero|hero squad|assemble)\b", 55, "Hero squad, assemble!"),
            (@"\b(simon says)\b", 47, "Simon says let's play!"),
            (@"\b(stand still|stop walking)\b", 45, "Standing still and ready to chat!"),
            (@"\b(conga|conga line)\b", 31, "Conga line time!"),
            (@"\b(centipede)\b", 14, "Forming the centipede!"),
            (@"\b(helicopter|chopper|heli)\b", 15, "Spinning up the helicopter!"),
            (@"\b(sky dragon|dragon)\b", 16, "Summoning the sky dragon!"),
            (@"\b(giant mech|voltron|mech|robot)\b", 17, "Activating giant mech!"),
            (@"\b(fighter jet|airplane|jet)\b", 18, "Fighter jet ready for takeoff!"),
            (@"\b(rolling wheel|wheel)\b", 19, "Rolling out the wheel!"),
            (@"\b(scorpion|spider)\b", 20, "Forming the spider scorpion!"),
            (@"\b(tank treads|tank)\b", 21, "Tank treads rolling out!"),
            (@"\b(spinning ufo|ufo|spaceship|saucer)\b", 22, "UFO hovering overhead!"),
            (@"\b(weeping angel|angel)\b", 7, "Don't blink! Weeping angel mode on!"),
            (@"\b(piggyback|totem)\b", 8, "Hopping on your head!"),
            (@"\b(jumpscare|scare)\b", 10, "Boo! Jumpscare mode!"),
            (@"\b(block vision|blind)\b", 4, "Blocking your vision!"),
            (@"\b(orbit|circle me|spin around)\b", 2, "Orbiting you now!"),
            (@"\b(follow me|follow)\b", 5, "Following you now!")
        };
        for (int i = 0; i < modeRules.Length; i++)
        {
            if (Regex.IsMatch(lower, modeRules[i].Pattern))
            {
                cmd = new AiVoiceCommand { Kind = "mode", Mode = modeRules[i].Mode, Reply = modeRules[i].Reply };
                return true;
            }
        }
        return false;
    }

    private static readonly Dictionary<int, SpeakerBuffer> speakerBuffers = new();
    private static readonly Dictionary<int, double> speakerAwakeUntil = new();
    private static readonly ConcurrentDictionary<int, (int ShapeId, string Text, double UpdatedAt)> slotSpeakingState = new();
    private static volatile int currentGlobalSpeakingShape = 9;
    private static readonly ConcurrentQueue<UtteranceJob> jobQueue = new();
    private static readonly AutoResetEvent jobWake = new(false);
    private static readonly List<(string Role, string Content)> chatHistory = new();
    private static readonly List<string> transcriptLines = new();

    // #24: Session AI Memory & Player Nickname Callouts
    public sealed class PlayerMemory
    {
        public string Name = "Player";
        public int TurnCount;
        public string LastQuestion = "";
        public string LastReply = "";
        public string FavoriteTopic = "";
        public DateTime LastSeenUtc = DateTime.UtcNow;
    }

    private static readonly object memGate = new();
    private static readonly Dictionary<string, PlayerMemory> playerMemories = new(StringComparer.OrdinalIgnoreCase);

    internal static void ClearSessionMemoryForTest()
    {
        lock (memGate) playerMemories.Clear();
    }

    public static bool TryGetPlayerMemory(string speakerName, out PlayerMemory memory)
    {
        string key = (speakerName ?? "").Trim();
        lock (memGate)
        {
            if (key.Length > 0 && playerMemories.TryGetValue(key, out var found))
            {
                memory = new PlayerMemory
                {
                    Name = found.Name,
                    TurnCount = found.TurnCount,
                    LastQuestion = found.LastQuestion,
                    LastReply = found.LastReply,
                    FavoriteTopic = found.FavoriteTopic,
                    LastSeenUtc = found.LastSeenUtc
                };
                return true;
            }
        }
        memory = null;
        return false;
    }

    public static void RecordPlayerInteraction(string speakerName, string question, string reply)
    {
        string key = string.IsNullOrWhiteSpace(speakerName) ? "Player" : speakerName.Trim();
        string cleanQ = (question ?? "").Trim();
        string cleanR = (reply ?? "").Trim();
        lock (memGate)
        {
            if (!playerMemories.TryGetValue(key, out var mem))
            {
                mem = new PlayerMemory { Name = key };
                playerMemories[key] = mem;
            }
            mem.Name = key;
            mem.TurnCount++;
            if (!string.IsNullOrEmpty(cleanQ))
            {
                mem.LastQuestion = cleanQ.Length > 120 ? cleanQ[..120] : cleanQ;
                string extracted = ExtractMemoryKeyword(cleanQ);
                if (!string.IsNullOrEmpty(extracted))
                    mem.FavoriteTopic = extracted;
            }
            if (!string.IsNullOrEmpty(cleanR))
                mem.LastReply = cleanR.Length > 140 ? cleanR[..140] : cleanR;
            mem.LastSeenUtc = DateTime.UtcNow;
        }
    }

    private static string ExtractMemoryKeyword(string q)
    {
        var m = Regex.Match(q, @"\b(?:about|love|like|favorite is|my favorite|play|playing|remember)\s+([a-zA-Z0-9]{3,20})", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value;
        string lower = q.ToLowerInvariant();
        if (Regex.IsMatch(lower, @"\b(mars|jupiter|space|moon|planets|galaxy|rocket)\b"))
            return Regex.Match(lower, @"\b(mars|jupiter|space|moon|planets|galaxy|rocket)\b").Value;
        return "";
    }

    public static event Action<string, string, string> OnTranscriptUpdated;
    public static event Action<string, string, string, string, int> OnAiLogEvent; // (kind, speaker, text, model, latencyMs)

    public static volatile string ActiveLlmBackend = "Local Ollama";
    public static volatile string ActiveLlmModel = "";
    public static volatile int LastLlmLatencyMs;
    public static volatile bool LlmWarmReady;
    public static volatile bool IsPullingModel;
    public static volatile string PullStatusText = "";
    public static volatile string LiveSpatialContext = "";

    public static string[] GetInstalledLocalModelsSnapshot()
    {
        lock (ollamaGate) return (string[])installedLocalModels.Clone();
    }

    private static void EmitAiLog(string kind, string speaker, string text, string model = null, int latencyMs = 0)
    {
        try { OnAiLogEvent?.Invoke(kind ?? "status", speaker ?? "System", text ?? "", model ?? ActiveLlmModel ?? "", latencyMs); } catch { }
    }

    public static bool Enabled
    {
        get => enabled;
        set
        {
            bool changed = enabled != value;
            enabled = value;
            if (value)
            {
                EnsureWorkerStarted();
                if (changed)
                {
                    EmitAiLog("status", "System", "AI Mode active — warming local model...");
                    _ = EnsureLocalOllamaReadyAsync(warmup: true);
                }
            }
            if (changed)
                Log.Write($"[ai] AI Mode {(value ? "ENABLED" : "DISABLED")} (listenLobby={Config.ListenLobby}, voice=\"{activeVoiceName}\").");
        }
    }

    public static AiConfig Config
    {
        get { lock (cfgGate) return config; }
    }

    public static bool ShouldListenLobby => enabled && Config.ListenLobby;
    public static bool ShouldListenOwnMic => enabled && Config.ListenOwnMic;
    public static int EffectiveListenMode => RuntimeListenModeOverride >= 0 ? Math.Clamp(RuntimeListenModeOverride, 0, 2) : Math.Clamp(Config.ListenMode, 0, 2);

    /// <summary>Filters lobby voice packets according to All (0), Target Only (1), or Whitelist (2).</summary>
    public static bool CanListenToActor(int punActor, string speakerName)
    {
        if (punActor <= 0) return false;
        int mode = EffectiveListenMode;
        if (mode == 0) return true;

        if (mode == 1)
        {
            int tgtActor = TargetSpeakerActor;
            string tgtName = (TargetSpeakerName ?? "").Trim();
            if (tgtActor > 0 && punActor == tgtActor) return true;
            bool tgtIsLocal = string.IsNullOrWhiteSpace(tgtName) ||
                              tgtName.Equals("Me", StringComparison.OrdinalIgnoreCase) ||
                              tgtName.Equals("You", StringComparison.OrdinalIgnoreCase);
            if (tgtActor <= 0 && tgtIsLocal)
                return LocalPlayerActor > 0 && punActor == LocalPlayerActor;
            if (!tgtIsLocal && !string.IsNullOrWhiteSpace(speakerName) &&
                speakerName.IndexOf(tgtName, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        // Mode 2: Whitelist (Config.AllowedSpeakers merged with RuntimeAllowedSpeakersCsv)
        string actorStr = punActor.ToString(CultureInfo.InvariantCulture);
        string actorHash = "#" + actorStr;
        var entries = new List<string>();
        lock (cfgGate)
        {
            if (config.AllowedSpeakers != null)
            {
                for (int i = 0; i < config.AllowedSpeakers.Count; i++)
                {
                    string e = (config.AllowedSpeakers[i] ?? "").Trim();
                    if (e.Length > 0) entries.Add(e);
                }
            }
        }
        string csv = RuntimeAllowedSpeakersCsv ?? "";
        if (csv.Length > 0)
        {
            foreach (var part in csv.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string e = part.Trim();
                if (e.Length > 0) entries.Add(e);
            }
        }
        if (entries.Count == 0) return false;

        for (int i = 0; i < entries.Count; i++)
        {
            string e = entries[i];
            if (e.Equals("Me", StringComparison.OrdinalIgnoreCase) || e.Equals("You", StringComparison.OrdinalIgnoreCase))
            {
                if (LocalPlayerActor > 0 && punActor == LocalPlayerActor) return true;
                continue;
            }
            if (string.Equals(e, actorStr, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(e, actorHash, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrWhiteSpace(speakerName) &&
                speakerName.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    public static void SetWhitelistFromCsv(string csv)
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(csv))
        {
            foreach (var part in csv.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string e = part.Trim();
                if (e.Length > 0 && !list.Contains(e, StringComparer.OrdinalIgnoreCase))
                    list.Add(e);
            }
        }
        lock (cfgGate)
        {
            config.AllowedSpeakers = list;
        }
        SaveConfig();
    }

    public static bool ToggleAllowedSpeaker(string nameOrActor)
    {
        string token = (nameOrActor ?? "").Trim();
        if (token.Length == 0) return false;
        bool added;
        lock (cfgGate)
        {
            config.AllowedSpeakers ??= new List<string>();
            int idx = config.AllowedSpeakers.FindIndex(x => string.Equals(x, token, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                config.AllowedSpeakers.RemoveAt(idx);
                added = false;
            }
            else
            {
                config.AllowedSpeakers.Add(token);
                added = true;
            }
        }
        SaveConfig();
        return added;
    }

    public static string GetAllowedSpeakersCsv()
    {
        lock (cfgGate)
        {
            if (config.AllowedSpeakers == null || config.AllowedSpeakers.Count == 0) return "";
            return string.Join(", ", config.AllowedSpeakers);
        }
    }

    /// <summary>Non-blocking instant Male TTS callout using the LRU PCM cache for mini-games &amp; tour narration.</summary>
    public static void SpeakCachedCallout(string text, bool interrupt = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!interrupt && (IsSpeaking || isThinking)) return;
        var ct = GetCurrentTtsToken();
        _ = Task.Run(() =>
        {
            if (ct.IsCancellationRequested) return;
            var cfg = Config;
            float[] pcm = SynthesizeMaleTts24k(text, cfg.VoiceName, cfg.SpeechRate, out string chosen);
            if (ct.IsCancellationRequested || pcm == null || pcm.Length == 0) return;
            activeVoiceName = chosen;
            lastReplyText = text;
            RecordGlobalSpeakingText(text);
            RecordEchoGuard(text, pcm.Length);
            Volatile.Write(ref lastReplyAt, Clock.Now);
            isSpeakingFlag = true;
            MicPipeline.PlayTts(pcm, Math.Clamp(cfg.TtsVolume, 0f, 2.5f));
        });
    }
    public static bool IsThinking => isThinking;
    public static bool IsSpeaking => MicPipeline.IsTtsPlaying || (isSpeakingFlag && (Clock.Now - Volatile.Read(ref lastReplyAt)) < 0.8);
    public static int LastSpeakerActor => lastSpeakerActor;
    public static string LastSpeakerName => lastSpeakerName;
    public static string LastHeardText => lastHeardText;
    public static string LastReplyText => lastReplyText;
    public static string ActiveVoiceName => activeVoiceName;
    public static double LastReplyAt => Volatile.Read(ref lastReplyAt);
    internal static double LastSpeechActivityAt => lastSpeechActivityAt;

    static AiBotBrain()
    {
        LoadConfig();
        try
        {
            var voices = GetInstalledMaleFirstVoices();
            if (voices.Count > 0)
            {
                string preferred = Config.VoiceName;
                activeVoiceName = voices.FirstOrDefault(v => string.Equals(v, preferred, StringComparison.OrdinalIgnoreCase)) ?? voices[0];
            }
        }
        catch { }
    }

    public static void SetConfigPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        lock (cfgGate) configPath = path;
        LoadConfig();
    }

    public static void LoadConfig()
    {
        lock (cfgGate)
        {
            try
            {
                if (File.Exists(configPath))
                {
                    var loaded = JsonSerializer.Deserialize<AiConfig>(File.ReadAllText(configPath));
                    if (loaded != null) config = loaded;
                }
            }
            catch (Exception ex)
            {
                Log.Write($"[ai] failed to load ai_config.json: {ex.Message}");
            }
        }
    }

    public static void SaveConfig()
    {
        lock (cfgGate)
        {
            try
            {
                string dir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(configPath, JsonSerializer.Serialize(config, opts));
            }
            catch (Exception ex)
            {
                Log.Write($"[ai] failed to save ai_config.json: {ex.Message}");
            }
        }
    }

    public static List<string> GetTranscriptSnapshot()
    {
        lock (logGate) return transcriptLines.ToList();
    }

    public static void ClearHistory()
    {
        lock (histGate) chatHistory.Clear();
        lock (logGate) transcriptLines.Clear();
    }

    public static List<string> GetInstalledMaleFirstVoices()
    {
        var list = new List<(string Name, int Priority)>();
        try
        {
            using var synth = new SpeechSynthesizer();
            foreach (var v in synth.GetInstalledVoices())
            {
                if (!v.Enabled || v.VoiceInfo == null) continue;
                var info = v.VoiceInfo;
                bool isMale = info.Gender == VoiceGender.Male;
                bool isEnUs = info.Culture != null && info.Culture.Name.StartsWith("en-US", StringComparison.OrdinalIgnoreCase);
                bool isEn = info.Culture != null && info.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase);
                bool isDavid = info.Name.IndexOf("David", StringComparison.OrdinalIgnoreCase) >= 0;
                int prio = (isMale ? 0 : 10) + (isDavid ? 0 : 2) + (isEnUs ? 0 : (isEn ? 1 : 4));
                list.Add((info.Name, prio));
            }
        }
        catch { }

        return list
            .OrderBy(x => x.Priority)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Feeds decoded 24 kHz mono PCM from a lobby player (never a bot).</summary>
    public static void IngestSpeechPcm24k(int punActor, string speakerName, short[] pcm24k, int sampleCount)
    {
        if (!ShouldListenLobby || punActor <= 0 || pcm24k == null || sampleCount <= 0) return;
        string name = string.IsNullOrWhiteSpace(speakerName) ? $"Player #{punActor}" : speakerName;
        IngestInternal(punActor, name, pcm24k, sampleCount);
    }

    /// <summary>Feeds 24 kHz mono PCM from the local Windows microphone.</summary>
    public static void IngestOwnMicPcm24k(short[] pcm24k, int sampleCount)
    {
        if (!ShouldListenOwnMic || pcm24k == null || sampleCount <= 0) return;
        IngestInternal(-1, "You", pcm24k, sampleCount);
    }

    private static void IngestInternal(int actorKey, string name, short[] pcm24k, int count)
    {
        double now = Clock.Now;
        // Only apply echo-suppression lockout to local Windows mic (actorKey < 0);
        // Photon Voice lobby players (actorKey > 0) already exclude botVoiceActors and require the wake word,
        // so selected users can always say "Hey BananaBot" even while a bot is talking.
        if (actorKey < 0 && (IsSpeaking || isThinking || now < Volatile.Read(ref ignoreInputUntil)))
            return;

        double sumSq = 0;
        for (int i = 0; i < count; i++)
        {
            float s = pcm24k[i] / 32768f;
            sumSq += s * s;
        }
        float rms = (float)Math.Sqrt(sumSq / Math.Max(1, count));
        var cfg = Config;
        float thresh = Math.Clamp(cfg.VadThreshold, 0.005f, 0.25f);
        double pauseEndSec = Math.Clamp(cfg.VoicePauseEndMs, 140, 1500) / 1000.0;
        double minSpeechSec = Math.Clamp(cfg.MinSpeechMs, 100, 1500) / 1000.0;

        UtteranceJob readyJob = null;
        lock (vadGate)
        {
            if (!speakerBuffers.TryGetValue(actorKey, out var buf))
            {
                buf = new SpeakerBuffer { ActorNr = actorKey, Name = name };
                speakerBuffers[actorKey] = buf;
            }
            buf.Name = name;

            if (!buf.InSpeech)
            {
                if (rms >= thresh)
                {
                    buf.InSpeech = true;
                    buf.StartedAt = now;
                    buf.LastLoudAt = now;
                    buf.Active.Clear();
                    if (buf.PreRoll.Count > 0)
                        buf.Active.AddRange(buf.PreRoll);
                    for (int i = 0; i < count; i++) buf.Active.Add(pcm24k[i]);
                    lastSpeechActivityAt = now;
                }
                else
                {
                    buf.NoiseFloor = Math.Clamp(buf.NoiseFloor * 0.92f + rms * 0.08f, 0.002f, 0.035f);
                    for (int i = 0; i < count; i++) buf.PreRoll.Add(pcm24k[i]);
                    if (buf.PreRoll.Count > PreRollSamples)
                        buf.PreRoll.RemoveRange(0, buf.PreRoll.Count - PreRollSamples);
                }
            }
            else
            {
                for (int i = 0; i < count; i++) buf.Active.Add(pcm24k[i]);
                float holdThresh = Math.Max(thresh * 0.72f, buf.NoiseFloor * 1.85f);
                if (rms >= holdThresh)
                {
                    buf.LastLoudAt = now;
                    lastSpeechActivityAt = now;
                }

                bool silenceEnded = (now - buf.LastLoudAt) >= pauseEndSec;
                bool maxReached = buf.Active.Count >= MaxUtteranceSamples;
                if (silenceEnded || maxReached)
                {
                    double durSec = buf.Active.Count / (double)InRate;
                    if (durSec >= minSpeechSec)
                    {
                        byte[] wav = EncodeResampledWav16k(buf.Active);
                        if (wav != null && wav.Length > 44)
                        {
                            readyJob = new UtteranceJob
                            {
                                ActorNr = actorKey,
                                SpeakerName = buf.Name,
                                Wav16k = wav
                            };
                        }
                    }
                    buf.Active.Clear();
                    buf.InSpeech = false;
                    buf.PreRoll.Clear();
                }
            }
        }

        if (readyJob != null)
        {
            EnsureWorkerStarted();
            while (jobQueue.Count >= 4) jobQueue.TryDequeue(out _);
            jobQueue.Enqueue(readyJob);
            jobWake.Set();
        }
    }

    public static void FlushTimedOutSpeakers()
    {
        if (!enabled) return;
        double now = Clock.Now;
        var cfg = Config;
        double pauseEndSec = Math.Clamp(cfg.VoicePauseEndMs, 140, 1500) / 1000.0;
        double minSpeechSec = Math.Clamp(cfg.MinSpeechMs, 100, 1500) / 1000.0;

        List<UtteranceJob> ready = null;
        lock (vadGate)
        {
            foreach (var buf in speakerBuffers.Values)
            {
                if (!buf.InSpeech) continue;
                if ((now - buf.LastLoudAt) < pauseEndSec) continue;
                double durSec = buf.Active.Count / (double)InRate;
                if (durSec >= minSpeechSec)
                {
                    byte[] wav = EncodeResampledWav16k(buf.Active);
                    if (wav != null && wav.Length > 44)
                    {
                        ready ??= new List<UtteranceJob>();
                        ready.Add(new UtteranceJob
                        {
                            ActorNr = buf.ActorNr,
                            SpeakerName = buf.Name,
                            Wav16k = wav
                        });
                    }
                }
                buf.Active.Clear();
                buf.InSpeech = false;
                buf.PreRoll.Clear();
            }
        }

        if (ready != null)
        {
            EnsureWorkerStarted();
            foreach (var j in ready) jobQueue.Enqueue(j);
            jobWake.Set();
        }
    }

    /// <summary>Ask the AI a direct text question and speak the reply through the bots' Male TTS voice.</summary>
    public static void AskQuestionAsync(string question, string speakerName = "Player", int speakerActor = 0)
    {
        if (string.IsNullOrWhiteSpace(question)) return;
        EnsureWorkerStarted();
        jobQueue.Enqueue(new UtteranceJob
        {
            ActorNr = speakerActor,
            SpeakerName = string.IsNullOrWhiteSpace(speakerName) ? "Player" : speakerName,
            DirectQuestion = question.Trim()
        });
        jobWake.Set();
    }

    internal static async Task<bool> WaitUntilTargetQuietAsync(double quietGraceSec = 0.60, double maxWaitSec = 10.0, CancellationToken ct = default)
    {
        double deadline = Clock.Now + Math.Max(0.2, maxWaitSec);
        while (!ct.IsCancellationRequested && Clock.Now < deadline)
        {
            bool talking = VoiceRelay.IsTargetTalking(quietGraceSec);
            if (!talking && !IsSpeaking)
            {
                WaitingForTarget = false;
                return true;
            }
            WaitingForTarget = talking;
            try { await Task.Delay(50, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { WaitingForTarget = false; return false; }
        }
        WaitingForTarget = false;
        return !ct.IsCancellationRequested;
    }

    private static async Task<bool> WaitUntilRemoteSpeakerQuietAsync(double quietGraceSec = 0.45, double maxWaitSec = 3.0, CancellationToken ct = default)
    {
        double deadline = Clock.Now + Math.Max(0.2, maxWaitSec);
        while (!ct.IsCancellationRequested && Clock.Now < deadline)
        {
            bool talking = VoiceRelay.IsTargetTalking(quietGraceSec);
            if (!talking)
            {
                WaitingForTarget = false;
                return true;
            }
            WaitingForTarget = true;
            try { await Task.Delay(50, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { WaitingForTarget = false; return false; }
        }
        WaitingForTarget = false;
        return !ct.IsCancellationRequested;
    }

    private static CancellationToken GetCurrentTtsToken()
    {
        lock (cfgGate) return ttsSpeakCts.Token;
    }

    /// <summary>Directly speak arbitrary text using the configured Male TTS voice, optionally waiting for target silence.</summary>
    public static Task<bool> SpeakTextAsync(string text, bool? waitForTarget = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return Task.FromResult(false);
        string trimmed = text.Trim();
        CancellationToken ct = GetCurrentTtsToken();
        return Task.Run(async () =>
        {
            var cfg = Config;
            float[] pcm = SynthesizeMaleTts24k(trimmed, cfg.VoiceName, cfg.SpeechRate, out string chosen);
            if (pcm == null || pcm.Length == 0) return false;

            bool entered = false;
            try
            {
                await ttsPlayGate.WaitAsync(ct).ConfigureAwait(false);
                entered = true;
                bool doWait = waitForTarget ?? cfg.WaitForTargetSilence;
                if (doWait)
                {
                    if (VoiceRelay.IsTargetTalking(0.60))
                        Log.Write($"[ai] waiting for target to finish talking before saying: \"{trimmed}\"");
                    bool ready = await WaitUntilTargetQuietAsync(0.60, 10.0, ct).ConfigureAwait(false);
                    if (!ready || ct.IsCancellationRequested) return false;
                }
                else
                {
                    double speakDeadline = Clock.Now + 30.0;
                    while (IsSpeaking && !ct.IsCancellationRequested && Clock.Now < speakDeadline)
                        await Task.Delay(50, ct).ConfigureAwait(false);
                }
                if (ct.IsCancellationRequested) return false;

                activeVoiceName = chosen;
                lastReplyText = trimmed;
                RecordGlobalSpeakingText(trimmed);
                Volatile.Write(ref lastReplyAt, Clock.Now);
                isSpeakingFlag = true;
                MicPipeline.PlayTts(pcm, Math.Clamp(cfg.TtsVolume, 0f, 2.5f));
                Log.Write($"[ai] TTS speaking ({chosen}, {pcm.Length / (float)InRate:0.0}s): \"{trimmed}\"");
                return true;
            }
            catch (OperationCanceledException)
            {
                WaitingForTarget = false;
                return false;
            }
            finally
            {
                if (entered) ttsPlayGate.Release();
            }
        }, ct);
    }

    public static void StopSpeaking()
    {
        CancellationTokenSource oldCts;
        lock (cfgGate)
        {
            oldCts = ttsSpeakCts;
            ttsSpeakCts = new CancellationTokenSource();
        }
        try { oldCts.Cancel(); oldCts.Dispose(); } catch { }
        WaitingForTarget = false;
        isSpeakingFlag = false;
        MicPipeline.StopTts();
        Volatile.Write(ref ignoreInputUntil, -100.0);
    }

    internal static void NotifyTtsPlaybackEnded()
    {
        isSpeakingFlag = false;
        Volatile.Write(ref ignoreInputUntil, Clock.Now + 0.12);
    }

    private static void EnsureWorkerStarted()
    {
        if (workerStarted) return;
        lock (vadGate)
        {
            if (workerStarted) return;
            workerStarted = true;
            var t = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "AiBotBrainWorker"
            };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }

    private static readonly string[] BananaBotWakeVariants =
    {
        "hey bananabot",
        "hey banana bot",
        "hey banana boat",
        "hey bananaboat",
        "hey banana bought",
        "hey banana box",
        "hey banana bob",
        "hey banana pot",
        "a banana bot",
        "a bananabot",
        "a banana boat",
        "a bananaboat",
        "ok bananabot",
        "ok banana bot",
        "yo bananabot",
        "yo banana bot",
        "hey banana",
        "bananabot",
        "banana bot",
        "banana boat",
        "bananaboat",
        "banana bought",
        "banana box",
        "bonanno bot",
        "bonanno bought",
        "hey banana but",
        "hey banana bud",
        "hey banana bod",
        "hey banana bat",
        "hey banana bit",
        "hey banana bite",
        "hey bananabud",
        "hay banana bot",
        "hay bananabot",
        "a banana but",
        "banana but",
        "banana bud",
        "hey bananna",
        "hey banan"
    };

    private static readonly string[] CommonCommandPhrases =
    {
        "tell me a joke",
        "tell me something funny",
        "roast me",
        "compliment me",
        "tell me a riddle",
        "tell me a story",
        "sing a song",
        "rap for me",
        "pick a number",
        "what time is it",
        "what day is it",
        "what is today's date",
        "flip a coin",
        "roll a dice",
        "rock paper scissors",
        "who are you",
        "what is your name",
        "how are you",
        "how old are you",
        "what's up",
        "hello",
        "hi",
        "what can you do",
        "tell me a fun fact",
        "how do you lucio run",
        "how do you wall climb",
        "how do you wall run",
        "how do you pinch climb",
        "how do you branch",
        "what is your favorite color",
        "what is your favorite map",
        "what is your favorite food",
        "where are you going",
        "where are you",
        "who made you",
        "how do you get shiny rocks",
        "are you real",
        "are you a bot",
        "are you listening",
        "can you hear me",
        "what is the capital of france",
        "what is the capital of the united states",
        "how many planets are there",
        "what is the biggest planet",
        "stop talking",
        "follow me",
        "orbit me",
        "giant mech",
        "helicopter",
        "sky dragon",
        "pirate ship",
        "train",
        "cobra",
        "monster truck",
        "ferris wheel",
        "dance",
        "stop dancing",
        "freeze",
        "unfreeze",
        "come here",
        "trivia",
        "simon says",
        "narrator",
        "superhero",
        "option a",
        "option b",
        "option c",
        "answer a",
        "answer b",
        "answer c"
    };

    /// <summary>
    /// Checks whether a recognized phrase contains the configured wake word (with phonetic variants for "Hey BananaBot"),
    /// returning the stripped question remainder and whether only the wake phrase was spoken.
    /// </summary>
    internal static bool TryMatchWakePhrase(string text, string configuredWakeWord, out string remainder, out bool wakeOnly)
    {
        remainder = "";
        wakeOnly = false;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string wake = (configuredWakeWord ?? "").Trim();
        if (string.IsNullOrEmpty(wake))
        {
            remainder = text.Trim();
            return true;
        }

        string normalized = Regex.Replace(text, @"[^\p{L}\p{N}\s']", " ");
        normalized = Regex.Replace(normalized, @"\s+", " ").Trim();
        if (normalized.Length == 0) return false;

        bool isBananaWake = wake.IndexOf("bananabot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            wake.IndexOf("banana bot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            wake.Equals("hey banana", StringComparison.OrdinalIgnoreCase);

        if (isBananaWake)
        {
            // Prefer earliest match at or near the start of the utterance.
            int bestIdx = int.MaxValue;
            int bestLen = 0;
            for (int i = 0; i < BananaBotWakeVariants.Length; i++)
            {
                string variant = BananaBotWakeVariants[i];
                var m = Regex.Match(normalized, @"(?i)(?:^|\b)" + Regex.Escape(variant) + @"(?:\b|$)");
                if (m.Success)
                {
                    if (m.Index < bestIdx || (m.Index == bestIdx && m.Length > bestLen))
                    {
                        bestIdx = m.Index;
                        bestLen = m.Length;
                    }
                }
            }
            if (bestIdx == int.MaxValue) return false;
            string after = normalized.Substring(bestIdx + bestLen).Trim(' ', ',', '.', '?', '!', ':', ';', '-');
            remainder = after;
            wakeOnly = string.IsNullOrWhiteSpace(after);
            return true;
        }

        var cm = Regex.Match(normalized, @"(?i)(?:^|\b)" + Regex.Escape(wake) + @"(?:\b|$)");
        if (!cm.Success) return false;
        string customAfter = normalized.Substring(cm.Index + cm.Length).Trim(' ', ',', '.', '?', '!', ':', ';', '-');
        remainder = customAfter;
        wakeOnly = string.IsNullOrWhiteSpace(customAfter);
        return true;
    }

    private static void WorkerLoop()
    {
        while (true)
        {
            try
            {
                if (!jobQueue.TryDequeue(out var job))
                {
                    jobWake.WaitOne(40);
                    continue;
                }

                bool fromVoice = false;
                string heard = job.DirectQuestion;
                if (string.IsNullOrWhiteSpace(heard) && job.Wav16k != null)
                {
                    fromVoice = true;
                    string wake = (Config.WakeWord ?? "").Trim();
                    heard = RecognizeSpeech16kWav(job.Wav16k, wake, out float conf, out bool fromCommandGrammar);
                    if (string.IsNullOrWhiteSpace(heard))
                        continue;

                    string echoGuardSnap;
                    double echoUntilSnap;
                    lock (echoGate)
                    {
                        echoGuardSnap = lastSpokenEchoGuard;
                        echoUntilSnap = lastSpokenEchoUntil;
                    }
                    if (Clock.Now <= echoUntilSnap && IsLikelySelfEcho(heard, echoGuardSnap))
                    {
                        Log.Write($"[ai] ignored mic echo from {job.SpeakerName}: \"{heard}\"");
                        continue;
                    }

                    if (!string.IsNullOrEmpty(wake))
                    {
                        if (TryMatchWakePhrase(heard, wake, out string stripped, out bool wakeOnly))
                        {
                            if (conf < 0.08f)
                            {
                                Log.Write($"[ai] heard from {job.SpeakerName} (ignored, conf={conf:0.00}): \"{heard}\"");
                                continue;
                            }
                            if (wakeOnly)
                            {
                                lock (vadGate)
                                    speakerAwakeUntil[job.ActorNr] = Clock.Now + WakeFollowUpSeconds;
                                Log.Write($"[ai] wake triggered by {job.SpeakerName} (conf={conf:0.00}, cmd={fromCommandGrammar}): \"{heard}\"");
                                SpeakCachedCallout("Yeah? What's up?", interrupt: true);
                                continue;
                            }
                            lock (vadGate)
                                speakerAwakeUntil[job.ActorNr] = Clock.Now + WakeFollowUpSeconds;
                            Log.Write($"[ai] wake+question from {job.SpeakerName} (conf={conf:0.00}, cmd={fromCommandGrammar}): \"{heard}\"");
                            heard = stripped;
                        }
                        else
                        {
                            bool isAwake;
                            lock (vadGate)
                            {
                                isAwake = speakerAwakeUntil.TryGetValue(job.ActorNr, out double until) && Clock.Now <= until;
                                if (!isAwake)
                                    speakerAwakeUntil.Remove(job.ActorNr);
                            }
                            if (!isAwake)
                            {
                                Log.Write($"[ai] heard from {job.SpeakerName} (ignored, conf={conf:0.00}): \"{heard}\"");
                                continue; // silently ignore random lobby chatter
                            }
                            float minFollowConf = fromCommandGrammar ? 0.18f : 0.35f;
                            if (conf < minFollowConf)
                            {
                                Log.Write($"[ai] heard from {job.SpeakerName} (ignored, conf={conf:0.00}): \"{heard}\"");
                                continue;
                            }
                            Log.Write($"[ai] follow-up from {job.SpeakerName} (conf={conf:0.00}, cmd={fromCommandGrammar}): \"{heard}\"");
                        }
                    }
                    else
                    {
                        float minConf = fromCommandGrammar ? 0.16f : 0.22f;
                        if (conf < minConf) continue;
                    }
                    EmitAiLog("heard", job.SpeakerName, heard, ActiveLlmModel, 0);
                }
                else if (!string.IsNullOrWhiteSpace(heard))
                {
                    EmitAiLog("heard", job.SpeakerName, heard, ActiveLlmModel, 0);
                }

                if (string.IsNullOrWhiteSpace(heard)) continue;

                // Score spoken trivia answers first when Mode 53 (AI Trivia Host) is running
                if (fromVoice && BotPartyCoordinator.IsTriviaActive &&
                    BotPartyCoordinator.SubmitTriviaAnswer(job.SpeakerName, heard))
                {
                    continue;
                }

                // Execute hands-free AI Voice Command Actions (#6) when enabled
                if (VoiceCommandsEnabled && TryParseVoiceCommand(heard, out var vcmd))
                {
                    if (fromVoice && job.ActorNr != 0)
                    {
                        lock (vadGate)
                            speakerAwakeUntil[job.ActorNr] = Clock.Now + WakeFollowUpSeconds;
                    }
                    pendingVoiceCommands.Enqueue(vcmd);
                    Log.Write($"[ai] voice command from {job.SpeakerName}: \"{heard}\" -> {vcmd.Kind} (mode={vcmd.Mode}, emote={vcmd.Emote})");
                    SpeakCachedCallout(vcmd.Reply, interrupt: true);
                    continue;
                }

                lastSpeakerActor = job.ActorNr > 0 ? job.ActorNr : 0;
                lastSpeakerName = job.SpeakerName;
                lastHeardText = heard;
                isThinking = true;

                string reply;
                try
                {
                    reply = GenerateAnswerAsync(heard, job.SpeakerName, CancellationToken.None, fromVoice: fromVoice).GetAwaiter().GetResult();
                }
                finally
                {
                    isThinking = false;
                }

                if (string.IsNullOrWhiteSpace(reply)) continue;
                reply = CleanForTts(reply);
                lastReplyText = reply;
                RecordGlobalSpeakingText(reply);
                Volatile.Write(ref lastReplyAt, Clock.Now);

                var cfg = Config;
                float[] pcm = SynthesizeMaleTts24k(reply, cfg.VoiceName, cfg.SpeechRate, out string chosen);
                activeVoiceName = chosen;
                if (pcm != null && pcm.Length > 0)
                {
                    if (cfg.WaitForTargetSilence && VoiceRelay.IsTargetTalking(0.45))
                    {
                        Log.Write("[ai] waiting for target to finish talking before replying...");
                        var ct = GetCurrentTtsToken();
                        if (!WaitUntilRemoteSpeakerQuietAsync(0.45, 3.0, ct).GetAwaiter().GetResult())
                            continue;
                    }
                    RecordEchoGuard(reply, pcm.Length);
                    isSpeakingFlag = true;
                    MicPipeline.PlayTts(pcm, Math.Clamp(cfg.TtsVolume, 0f, 2.5f));
                }

                if (fromVoice && job.ActorNr != 0)
                {
                    lock (vadGate)
                        speakerAwakeUntil[job.ActorNr] = Clock.Now + WakeFollowUpSeconds;
                }

                string entry = $"{job.SpeakerName}: {heard}  ->  AI ({chosen}): {reply}";
                lock (logGate)
                {
                    transcriptLines.Add(entry);
                    if (transcriptLines.Count > 120)
                        transcriptLines.RemoveRange(0, transcriptLines.Count - 120);
                }
                Log.Write($"[ai] {entry}");
                EmitAiLog("reply", "AI", reply, ActiveLlmModel, LastLlmLatencyMs);
                try { OnTranscriptUpdated?.Invoke(job.SpeakerName, heard, reply); } catch { }
            }
            catch (Exception ex)
            {
                isThinking = false;
                Log.Write($"[ai] worker error: {ex.Message}");
            }
        }
    }

    private static void RebuildRecognizerGrammars(SpeechRecognitionEngine engine, string wakeWord)
    {
        engine.UnloadAllGrammars();
        string normWake = (wakeWord ?? "").Trim();

        try
        {
            var wakeList = new List<string>
            {
                "Hey Banana Bot",
                "Hey BananaBot",
                "Banana Bot",
                "BananaBot",
                "Hey Banana",
                "Ok Banana Bot",
                "Yo Banana Bot"
            };
            if (!string.IsNullOrEmpty(normWake) &&
                !wakeList.Contains(normWake, StringComparer.OrdinalIgnoreCase))
            {
                wakeList.Insert(0, normWake);
            }

            var wakeChoices = new Choices(wakeList.ToArray());
            var qChoices = new Choices(CommonCommandPhrases);

            // Wake phrase + common question ("Hey Banana Bot tell me a joke")
            var gbWakeCmd = new GrammarBuilder { Culture = engine.RecognizerInfo.Culture };
            gbWakeCmd.Append(wakeChoices);
            gbWakeCmd.Append(qChoices);
            var gWakeCmd = new Grammar(gbWakeCmd) { Name = "BananaBotCommands", Priority = 80 };
            engine.LoadGrammar(gWakeCmd);

            // Wake phrase + simple spoken math ("Hey Banana Bot what is five plus seven")
            var mathLead = new Choices("what is", "whats", "how much is");
            var mathNums = new Choices(
                "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
                "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
                "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety", "one hundred");
            var mathOps = new Choices("plus", "minus", "times", "divided by");
            var gbWakeMath = new GrammarBuilder { Culture = engine.RecognizerInfo.Culture };
            gbWakeMath.Append(wakeChoices);
            gbWakeMath.Append(mathLead);
            gbWakeMath.Append(mathNums);
            gbWakeMath.Append(mathOps);
            gbWakeMath.Append(mathNums);
            var gWakeMath = new Grammar(gbWakeMath) { Name = "BananaBotCommands", Priority = 75 };
            engine.LoadGrammar(gWakeMath);

            // Standalone wake phrase ("Hey Banana Bot")
            var gbWakeOnly = new GrammarBuilder(wakeChoices) { Culture = engine.RecognizerInfo.Culture };
            var gWakeOnly = new Grammar(gbWakeOnly) { Name = "BananaBotCommands", Priority = 60 };
            engine.LoadGrammar(gWakeOnly);

            // Wake phrase + free dictation ("Hey Banana Bot <anything>")
            var gbWakeDict = new GrammarBuilder { Culture = engine.RecognizerInfo.Culture };
            gbWakeDict.Append(wakeChoices);
            gbWakeDict.AppendDictation();
            var gWakeDict = new Grammar(gbWakeDict) { Name = "BananaBotCommands", Priority = 50 };
            engine.LoadGrammar(gWakeDict);

            // Standalone common questions & math (for the follow-up window after wake)
            var gbFollow = new GrammarBuilder(qChoices) { Culture = engine.RecognizerInfo.Culture };
            var gFollow = new Grammar(gbFollow) { Name = "BananaBotCommands", Priority = 40 };
            engine.LoadGrammar(gFollow);

            var gbFollowMath = new GrammarBuilder { Culture = engine.RecognizerInfo.Culture };
            gbFollowMath.Append(mathLead);
            gbFollowMath.Append(mathNums);
            gbFollowMath.Append(mathOps);
            gbFollowMath.Append(mathNums);
            var gFollowMath = new Grammar(gbFollowMath) { Name = "BananaBotCommands", Priority = 40 };
            engine.LoadGrammar(gFollowMath);
        }
        catch (Exception ex)
        {
            Log.Write($"[ai] custom grammar fallback to dictation: {ex.Message}");
        }

        var dictation = new DictationGrammar { Name = "Dictation", Priority = 0 };
        engine.LoadGrammar(dictation);
        workerGrammarWake = normWake;
    }

    public static string RecognizeSpeech16kWav(byte[] wav16kBytes) =>
        RecognizeSpeech16kWav(wav16kBytes, Config.WakeWord ?? "", out _, out _);

    public static string RecognizeSpeech16kWav(byte[] wav16kBytes, string wakeWord, out float confidence, out bool fromCommandGrammar)
    {
        confidence = 0f;
        fromCommandGrammar = false;
        if (wav16kBytes == null || wav16kBytes.Length < 800) return "";
        string normWake = (wakeWord ?? "").Trim();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (workerRecognizer == null)
                {
                    var installed = SpeechRecognitionEngine.InstalledRecognizers();
                    if (installed == null || installed.Count == 0) return "";
                    RecognizerInfo info = installed.FirstOrDefault(r => r.Culture.Name.Equals("en-US", StringComparison.OrdinalIgnoreCase))
                        ?? installed.FirstOrDefault(r => r.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                        ?? installed[0];

                    var created = new SpeechRecognitionEngine(info);
                    created.InitialSilenceTimeout = TimeSpan.Zero;
                    created.EndSilenceTimeout = TimeSpan.FromMilliseconds(400);
                    created.BabbleTimeout = TimeSpan.Zero;
                    try { created.UpdateRecognizerSetting("CFGConfidenceRejectionThreshold", 10); } catch { }
                    try { created.UpdateRecognizerSetting("AdaptationOn", 0); } catch { }
                    RebuildRecognizerGrammars(created, normWake);
                    workerRecognizer = created;
                }
                else if (!string.Equals(workerGrammarWake, normWake, StringComparison.OrdinalIgnoreCase))
                {
                    RebuildRecognizerGrammars(workerRecognizer, normWake);
                }

                using var ms = new MemoryStream(wav16kBytes, writable: false);
                workerRecognizer.SetInputToWaveStream(ms);
                var res = workerRecognizer.Recognize(TimeSpan.FromSeconds(4.0));
                try { workerRecognizer.SetInputToNull(); } catch { }
                if (res == null || string.IsNullOrWhiteSpace(res.Text))
                {
                    if (attempt == 0 && wav16kBytes.Length >= 8000)
                    {
                        try { workerRecognizer?.Dispose(); } catch { }
                        workerRecognizer = null;
                        workerGrammarWake = null;
                        continue;
                    }
                    return "";
                }

                string bestText = res.Text.Trim();
                float bestConf = res.Confidence;
                bool bestCmd = string.Equals(res.Grammar?.Name, "BananaBotCommands", StringComparison.Ordinal);

                // If the top hypothesis missed the wake phrase, check top alternates (up to 4) for a confident wake match.
                if (!string.IsNullOrEmpty(normWake) && !TryMatchWakePhrase(bestText, normWake, out _, out _) && res.Alternates != null)
                {
                    int checkedCount = 0;
                    foreach (var alt in res.Alternates)
                    {
                        if (++checkedCount > 4) break;
                        if (alt == null || string.IsNullOrWhiteSpace(alt.Text)) continue;
                        if (alt.Confidence >= 0.08f && TryMatchWakePhrase(alt.Text, normWake, out _, out _))
                        {
                            bestText = alt.Text.Trim();
                            bestConf = alt.Confidence;
                            bestCmd = string.Equals(alt.Grammar?.Name, "BananaBotCommands", StringComparison.Ordinal) || bestCmd;
                            break;
                        }
                    }
                }

                bool hasWake = !string.IsNullOrEmpty(normWake) && TryMatchWakePhrase(bestText, normWake, out _, out _);
                float minConf = hasWake ? 0.08f : (bestCmd ? 0.20f : 0.35f);
                confidence = bestConf;
                fromCommandGrammar = bestCmd;
                if (bestConf < minConf)
                    return "";
                return bestText;
            }
            catch (Exception ex)
            {
                try { workerRecognizer?.Dispose(); } catch { }
                workerRecognizer = null;
                workerGrammarWake = null;
                if (attempt == 1)
                    Log.Write($"[ai] STT error: {ex.Message}");
            }
        }
        return "";
    }

    /// <summary>Synthesizes male TTS speech directly to 24 kHz mono float PCM (-1..1) using a reusable synth &amp; LRU cache.</summary>
    public static float[] SynthesizeMaleTts24k(string text, string preferredVoice, int rate, out string chosenVoiceName)
    {
        int clampedRate = Math.Clamp(rate, -6, 6);
        chosenVoiceName = preferredVoice ?? "Microsoft David Desktop";
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
        string clean = CleanForTts(text);
        if (string.IsNullOrWhiteSpace(clean)) return Array.Empty<float>();

        string cacheKey = $"{preferredVoice ?? ""}|{clampedRate}|{clean}";
        lock (cacheGate)
        {
            if (ttsCache.TryGetValue(cacheKey, out var cached))
            {
                chosenVoiceName = cached.VoiceName;
                ttsCacheOrder.Remove(cacheKey);
                ttsCacheOrder.AddLast(cacheKey);
                return cached.Pcm;
            }
        }

        float[] result = Array.Empty<float>();
        string actualVoice = chosenVoiceName;
        lock (synthGate)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (sharedSynth == null)
                        sharedSynth = new SpeechSynthesizer { Volume = 100 };

                    if (sharedSynthRate != clampedRate)
                    {
                        sharedSynth.Rate = clampedRate;
                        sharedSynthRate = clampedRate;
                    }

                    string wantVoice = preferredVoice ?? "";
                    if (!string.Equals(sharedSynthVoice, wantVoice, StringComparison.OrdinalIgnoreCase))
                    {
                        var voices = sharedSynth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo != null).Select(v => v.VoiceInfo).ToList();
                        VoiceInfo chosen = null;
                        if (!string.IsNullOrWhiteSpace(preferredVoice))
                            chosen = voices.FirstOrDefault(v => string.Equals(v.Name, preferredVoice, StringComparison.OrdinalIgnoreCase));
                        if (chosen == null)
                            chosen = voices.FirstOrDefault(v => v.Gender == VoiceGender.Male && v.Culture != null && v.Culture.Name.StartsWith("en-US", StringComparison.OrdinalIgnoreCase));
                        if (chosen == null)
                            chosen = voices.FirstOrDefault(v => v.Gender == VoiceGender.Male && v.Culture != null && v.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase));
                        if (chosen == null)
                            chosen = voices.FirstOrDefault(v => v.Gender == VoiceGender.Male);

                        if (chosen != null)
                        {
                            sharedSynth.SelectVoice(chosen.Name);
                            sharedSynthVoice = chosen.Name;
                        }
                        else
                        {
                            sharedSynth.SelectVoiceByHints(VoiceGender.Male, VoiceAge.Adult, 0, CultureInfo.GetCultureInfo("en-US"));
                            sharedSynthVoice = sharedSynth.Voice?.Name ?? "Male";
                        }
                    }

                    actualVoice = sharedSynth.Voice?.Name ?? sharedSynthVoice ?? chosenVoiceName;

                    using var ms = new MemoryStream();
                    var fmt = new SpeechAudioFormatInfo(InRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
                    sharedSynth.SetOutputToAudioStream(ms, fmt);
                    sharedSynth.Speak(clean);
                    sharedSynth.SetOutputToNull();

                    byte[] raw = ms.ToArray();
                    int sampleCount = raw.Length / 2;
                    if (sampleCount <= 0) return Array.Empty<float>();
                    var pcm = new float[sampleCount];
                    int firstLoud = -1;
                    int lastLoud = -1;
                    for (int i = 0; i < sampleCount; i++)
                    {
                        short s = (short)(raw[i * 2] | (raw[i * 2 + 1] << 8));
                        float v = s / 32768f;
                        pcm[i] = v;
                        if (Math.Abs(v) >= 0.004f)
                        {
                            if (firstLoud < 0) firstLoud = i;
                            lastLoud = i;
                        }
                    }
                    if (firstLoud >= 0)
                    {
                        int start = Math.Max(0, firstLoud - 240);
                        int desiredEnd = lastLoud + 4800; // 200ms tail so final consonant/word never clips
                        int copyEnd = Math.Min(sampleCount, desiredEnd);
                        int outLen = desiredEnd - start;
                        if (outLen > 0)
                        {
                            var padded = new float[outLen];
                            Array.Copy(pcm, start, padded, 0, Math.Max(0, copyEnd - start));
                            result = padded;
                        }
                        else
                        {
                            result = pcm;
                        }
                    }
                    else
                    {
                        result = pcm;
                    }
                    break;
                }
                catch (Exception ex)
                {
                    try { sharedSynth?.Dispose(); } catch { }
                    sharedSynth = null;
                    sharedSynthVoice = null;
                    sharedSynthRate = int.MinValue;
                    if (attempt == 1)
                        Log.Write($"[ai] TTS synthesis error: {ex.Message}");
                }
            }
        }

        chosenVoiceName = actualVoice;
        if (result.Length > 0)
        {
            lock (cacheGate)
            {
                if (!ttsCache.ContainsKey(cacheKey))
                {
                    while (ttsCache.Count >= MaxTtsCacheEntries && ttsCacheOrder.First != null)
                    {
                        string oldest = ttsCacheOrder.First.Value;
                        ttsCacheOrder.RemoveFirst();
                        ttsCache.Remove(oldest);
                    }
                    ttsCache[cacheKey] = (result, actualVoice);
                    ttsCacheOrder.AddLast(cacheKey);
                }
            }
        }
        return result;
    }

    internal static string GetPersonaSystemPrompt(int persona, string customDefault)
    {
        return persona switch
        {
            1 => "You are BananaBot in Fast Competitive Roast mode inside Gorilla Tag. Reply in one punchy, fast, high-energy trash-talk sentence under 14 words roasting their Gorilla Tag skills playfully. Never use slurs or hate speech.",
            2 => "You are BananaBot, an energetic Gorilla Tag esports shoutcaster. Reply in one exciting spoken sentence under 18 words.",
            3 => "You are BananaBot, an eerie quiet Gorilla Tag ghost whisperer. Reply in one short mysterious spoken sentence under 16 words.",
            _ => string.IsNullOrWhiteSpace(customDefault)
                ? "You are BananaBot, a friendly male Gorilla Tag AI. Reply in 1 to 2 short spoken sentences."
                : customDefault
        };
    }

    internal static int GetPersonaMaxTokens(int persona) => persona switch
    {
        1 => 42,
        2 => 60,
        3 => 55,
        _ => 75
    };

    private static readonly string[] FastRoastOffline =
    {
        "You move like your batteries are at two percent, {0}.",
        "Even the tutorial stump has better wall jumps than you, {0}.",
        "Bro missed the easiest branch in Forest and blamed ping.",
        "I have seen rocks juke faster than that, {0}.",
        "Nice try {0}, maybe unlock hands before challenging me.",
        "You swing like you are playing in oven mitts, {0}."
    };

    private static readonly string[] PreferredSmallLocalModels =
    {
        "qwen2.5:0.5b",
        "smollm2:360m",
        "smollm2:135m",
        "qwen3:0.6b",
        "llama3.2:1b",
        "qwen2.5:1.5b",
        "gemma3:1b",
        "gemma2:2b",
        "phi3:mini",
        "llama3.2:latest",
        "llama3.2",
        "qwen2.5:3b",
        "mistral"
    };

    internal static string SelectFastestInstalledModel(IEnumerable<string> installed, string preferredOverride)
    {
        if (installed == null) return "";
        var list = installed.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) return "";

        string ov = (preferredOverride ?? "").Trim();
        if (ov.Length > 0)
        {
            string exact = list.FirstOrDefault(m => string.Equals(m, ov, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(exact)) return exact;
            string pref = list.FirstOrDefault(m => m.StartsWith(ov, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(pref)) return pref;
        }

        foreach (string cand in PreferredSmallLocalModels)
        {
            string match = list.FirstOrDefault(m => string.Equals(m, cand, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(match)) return match;
        }

        string nonVision = list.FirstOrDefault(m =>
        {
            string l = m.ToLowerInvariant();
            return !l.Contains("moondream") && !l.Contains("llava") && !l.Contains("vision") && !l.Contains("embed");
        });
        return nonVision ?? list[0];
    }

    internal static string BuildLocalOllamaRequestPayload(
        string model,
        string systemPrompt,
        List<(string Role, string Content)> history,
        string speakerName,
        string question,
        int maxTokens,
        string spatialContext)
    {
        string sys = string.IsNullOrWhiteSpace(systemPrompt)
            ? "You are BananaBot, a funny, friendly Gorilla Tag AI player. Reply in 1 short sentence, natural for speech, no markdown or emojis."
            : systemPrompt.Trim();
        if (!string.IsNullOrWhiteSpace(spatialContext))
            sys += $" Live context: {spatialContext.Trim()}";

        var messages = new List<object>
        {
            new { role = "system", content = sys }
        };
        if (history != null)
        {
            for (int i = Math.Max(0, history.Count - 6); i < history.Count; i++)
                messages.Add(new { role = history[i].Role, content = history[i].Content });
        }
        messages.Add(new { role = "user", content = $"{(string.IsNullOrWhiteSpace(speakerName) ? "Player" : speakerName)}: {question}" });

        var payload = new
        {
            model = model ?? "",
            messages,
            stream = false,
            keep_alive = "20m",
            options = new
            {
                num_predict = Math.Clamp(maxTokens, 24, 64),
                num_ctx = 1024,
                temperature = 0.75,
                top_p = 0.9
            }
        };
        return JsonSerializer.Serialize(payload);
    }

    private static string FindOllamaExecutable()
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
        if (File.Exists(local)) return local;
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string cand = Path.Combine(dir.Trim(), "ollama.exe");
                if (File.Exists(cand)) return cand;
            }
            catch { }
        }
        return null;
    }

    private static async Task<string[]> QueryInstalledOllamaModelsAsync(CancellationToken ct)
    {
        using var resp = await ollamaProbeHttp.GetAsync(LocalOllamaBaseUrl + "/api/tags", ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;
        string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var list = new List<string>();
        if (doc.RootElement.TryGetProperty("models", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String)
                {
                    string nm = nEl.GetString();
                    if (!string.IsNullOrWhiteSpace(nm)) list.Add(nm.Trim());
                }
            }
        }
        return list.ToArray();
    }

    public static async Task<bool> EnsureLocalOllamaReadyAsync(bool warmup = true, CancellationToken ct = default)
    {
        bool needProbe;
        bool cachedAvail;
        lock (ollamaGate)
        {
            needProbe = (Clock.Now - lastOllamaProbeAt) > 6.0 || installedLocalModels.Length == 0;
            cachedAvail = lastOllamaAvailable;
        }

        string[] models = null;
        if (needProbe)
        {
            try { models = await QueryInstalledOllamaModelsAsync(ct).ConfigureAwait(false); } catch { models = null; }
            if (models == null && Config.AutoStartLocalOllama && !ollamaStartAttempted)
            {
                ollamaStartAttempted = true;
                string exe = FindOllamaExecutable();
                if (!string.IsNullOrEmpty(exe))
                {
                    try
                    {
                        Log.Write($"[ai] Starting local Ollama server: {exe}");
                        EmitAiLog("status", "System", "Starting local Ollama server...");
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = exe,
                            Arguments = "serve",
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                        double deadline = Clock.Now + 4.5;
                        while (Clock.Now < deadline && !ct.IsCancellationRequested)
                        {
                            await Task.Delay(350, ct).ConfigureAwait(false);
                            try { models = await QueryInstalledOllamaModelsAsync(ct).ConfigureAwait(false); } catch { models = null; }
                            if (models != null) break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write($"[ai] Failed to start Ollama: {ex.Message}");
                    }
                }
            }

            lock (ollamaGate)
            {
                lastOllamaProbeAt = Clock.Now;
                lastOllamaAvailable = models != null;
                if (models != null)
                {
                    installedLocalModels = models;
                    string picked = SelectFastestInstalledModel(models, Config.LocalModelName);
                    if (!string.Equals(ActiveLlmModel, picked, StringComparison.OrdinalIgnoreCase))
                        LlmWarmReady = false;
                    ActiveLlmModel = picked;
                    ActiveLlmBackend = string.IsNullOrEmpty(picked) ? "Offline" : "Ollama";
                }
            }
            cachedAvail = models != null;
        }

        string chosenModel = ActiveLlmModel;
        if (cachedAvail && !string.IsNullOrEmpty(chosenModel) && warmup && !LlmWarmReady)
        {
            bool startWarm = false;
            lock (ollamaGate)
            {
                if (!ollamaWarmInFlight) { ollamaWarmInFlight = true; startWarm = true; }
            }
            if (startWarm)
            {
                _ = Task.Run(async () =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        string warmJson = JsonSerializer.Serialize(new
                        {
                            model = chosenModel,
                            messages = new[] { new { role = "user", content = "hi" } },
                            stream = false,
                            keep_alive = "20m",
                            options = new { num_predict = 1, num_ctx = 1024 }
                        });
                        using var req = new HttpRequestMessage(HttpMethod.Post, LocalOllamaBaseUrl + "/api/chat")
                        {
                            Content = new StringContent(warmJson, Encoding.UTF8, "application/json")
                        };
                        using var resp = await ollamaHttp.SendAsync(req).ConfigureAwait(false);
                        if (resp.IsSuccessStatusCode)
                        {
                            LlmWarmReady = true;
                            LastLlmLatencyMs = (int)sw.ElapsedMilliseconds;
                            EmitAiLog("status", "System", $"Local model ready: {chosenModel} ({LastLlmLatencyMs}ms warmup)", chosenModel, LastLlmLatencyMs);
                            Log.Write($"[ai] Warmed local Ollama model '{chosenModel}' in {LastLlmLatencyMs}ms.");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write($"[ai] Ollama warmup warning: {ex.Message}");
                    }
                    finally
                    {
                        lock (ollamaGate) ollamaWarmInFlight = false;
                    }
                });
            }
        }
        return cachedAvail && !string.IsNullOrEmpty(chosenModel);
    }

    public static void SetPreferredLocalModel(string modelName)
    {
        string clean = (modelName ?? "").Trim();
        lock (cfgGate) config.LocalModelName = clean;
        SaveConfig();
        lock (ollamaGate)
        {
            lastOllamaProbeAt = -100.0;
            if (installedLocalModels.Length > 0)
            {
                string picked = SelectFastestInstalledModel(installedLocalModels, clean);
                if (!string.Equals(ActiveLlmModel, picked, StringComparison.OrdinalIgnoreCase))
                    LlmWarmReady = false;
                ActiveLlmModel = picked;
            }
        }
        EmitAiLog("status", "System", string.IsNullOrEmpty(clean) ? "Switched local AI model to Auto Fastest" : $"Selected local AI model: {clean}");
        _ = EnsureLocalOllamaReadyAsync(warmup: true);
    }

    public static Task PullLocalModelAsync(string modelName = "qwen2.5:0.5b")
    {
        if (IsPullingModel) return Task.CompletedTask;
        string target = string.IsNullOrWhiteSpace(modelName) ? "qwen2.5:0.5b" : modelName.Trim();
        IsPullingModel = true;
        PullStatusText = $"Pulling {target}...";
        EmitAiLog("status", "System", $"Downloading fast local model {target}...");

        return Task.Run(async () =>
        {
            try
            {
                if (!await EnsureLocalOllamaReadyAsync(warmup: false).ConfigureAwait(false))
                {
                    lock (ollamaGate) { lastOllamaProbeAt = -100.0; }
                }
                string body = JsonSerializer.Serialize(new { name = target, stream = true });
                using var req = new HttpRequestMessage(HttpMethod.Post, LocalOllamaBaseUrl + "/api/pull")
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                using var resp = await ollamaPullHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var reader = new StreamReader(stream);
                double lastEmit = 0;
                while (!reader.EndOfStream)
                {
                    string line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        string st = doc.RootElement.TryGetProperty("status", out var sEl) ? (sEl.GetString() ?? "") : "";
                        if (doc.RootElement.TryGetProperty("total", out var tEl) && doc.RootElement.TryGetProperty("completed", out var cEl) && tEl.GetInt64() > 0)
                        {
                            int pct = (int)Math.Clamp((cEl.GetInt64() * 100L) / tEl.GetInt64(), 0, 100);
                            PullStatusText = $"{target}: {st} ({pct}%)";
                        }
                        else if (!string.IsNullOrWhiteSpace(st))
                        {
                            PullStatusText = $"{target}: {st}";
                        }
                        if (Clock.Now - lastEmit > 2.5)
                        {
                            lastEmit = Clock.Now;
                            EmitAiLog("status", "System", PullStatusText);
                        }
                    }
                    catch { }
                }
                lock (ollamaGate) { lastOllamaProbeAt = -100.0; installedLocalModels = Array.Empty<string>(); }
                lock (cfgGate) config.LocalModelName = target;
                SaveConfig();
                PullStatusText = $"{target} ready!";
                EmitAiLog("status", "System", $"Downloaded {target} — warming up...");
                await EnsureLocalOllamaReadyAsync(warmup: true).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                PullStatusText = $"Pull failed: {ex.Message}";
                EmitAiLog("status", "System", PullStatusText);
                Log.Write($"[ai] PullLocalModelAsync failed: {ex.Message}");
            }
            finally
            {
                IsPullingModel = false;
            }
        });
    }

    private static async Task<string> TryCallLocalOllamaAsync(string question, string speakerName, int persona, AiConfig cfg, CancellationToken ct)
    {
        bool ready = await EnsureLocalOllamaReadyAsync(warmup: false, ct).ConfigureAwait(false);
        string model = ActiveLlmModel;
        if (!ready || string.IsNullOrEmpty(model)) return null;

        List<(string Role, string Content)> histSnap;
        lock (histGate) histSnap = new List<(string Role, string Content)>(chatHistory);
        string payload = BuildLocalOllamaRequestPayload(
            model,
            GetPersonaSystemPrompt(persona, cfg.SystemPrompt),
            histSnap,
            speakerName,
            question,
            GetPersonaMaxTokens(persona),
            LiveSpatialContext);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        using var req = new HttpRequestMessage(HttpMethod.Post, LocalOllamaBaseUrl + "/api/chat")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        using var resp = await ollamaHttp.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("message", out var msg) &&
            msg.TryGetProperty("content", out var content))
        {
            string reply = CleanForTts(content.GetString() ?? "");
            if (!string.IsNullOrWhiteSpace(reply))
            {
                LastLlmLatencyMs = (int)sw.ElapsedMilliseconds;
                LlmWarmReady = true;
                ActiveLlmBackend = "Ollama";
                return reply;
            }
        }
        return null;
    }

    public static async Task<string> GenerateAnswerAsync(string question, string speakerName, CancellationToken ct, bool fromVoice = false)
    {
        if (string.IsNullOrWhiteSpace(question)) return "";
        var cfg = Config;
        int persona = RuntimePersonaOverride;
        string apiBase = (cfg.ApiBaseUrl ?? "").Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(apiBase))
        {
            try
            {
                string endpoint = apiBase.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                    ? apiBase
                    : apiBase.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                        ? apiBase + "/chat/completions"
                        : apiBase + "/v1/chat/completions";

                var messages = new List<object>
                {
                    new { role = "system", content = GetPersonaSystemPrompt(persona, cfg.SystemPrompt) }
                };
                lock (histGate)
                {
                    foreach (var h in chatHistory)
                        messages.Add(new { role = h.Role, content = h.Content });
                }
                messages.Add(new { role = "user", content = $"{speakerName}: {question}" });

                var payload = new
                {
                    model = string.IsNullOrWhiteSpace(cfg.ApiModel) ? "gpt-4o-mini" : cfg.ApiModel.Trim(),
                    messages,
                    max_tokens = GetPersonaMaxTokens(persona),
                    temperature = persona == 1 ? 0.9 : 0.7
                };

                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                if (!string.IsNullOrWhiteSpace(cfg.ApiKey))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey.Trim());

                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("choices", out var choices) &&
                        choices.GetArrayLength() > 0 &&
                        choices[0].TryGetProperty("message", out var msg) &&
                        msg.TryGetProperty("content", out var content))
                    {
                        string reply = CleanForTts(content.GetString() ?? "");
                        if (!string.IsNullOrWhiteSpace(reply))
                        {
                            LastLlmLatencyMs = (int)sw.ElapsedMilliseconds;
                            ActiveLlmBackend = "API";
                            RecordTurn(question, reply);
                            RecordPlayerInteraction(speakerName, question, reply);
                            return reply;
                        }
                    }
                }
                else
                {
                    Log.Write($"[ai] LLM API HTTP {(int)resp.StatusCode}; trying local Ollama.");
                }
            }
            catch (Exception ex)
            {
                Log.Write($"[ai] LLM API error ({ex.Message}); trying local Ollama.");
            }
        }

        // Fast small local Ollama model (instant after warmup)
        try
        {
            string localReply = await TryCallLocalOllamaAsync(question, speakerName, persona, cfg, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(localReply))
            {
                RecordTurn(question, localReply);
                RecordPlayerInteraction(speakerName, question, localReply);
                return localReply;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"[ai] Local Ollama fallback ({ex.Message})");
        }

        ActiveLlmBackend = "Offline";
        string direct = TryBuildDirectOfflineReply(question, speakerName);
        if (!string.IsNullOrWhiteSpace(direct))
        {
            RecordTurn(question, direct);
            RecordPlayerInteraction(speakerName, question, direct);
            return direct;
        }

        // Free instant knowledge lookup (Wikipedia REST + Search + DuckDuckGo Instant Answer, no API key needed)
        string topic = ExtractKnowledgeTopic(question);
        if (!string.IsNullOrEmpty(topic))
        {
            string info = await TryLookupKnowledgeAsync(question, topic, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(info))
            {
                RecordTurn(question, info);
                RecordPlayerInteraction(speakerName, question, info);
                return info;
            }
        }

        string offline = BuildOfflineReply(question, speakerName, fromVoice);
        RecordTurn(question, offline);
        RecordPlayerInteraction(speakerName, question, offline);
        return offline;
    }

    internal static string ExtractKnowledgeTopic(string question)
    {
        if (string.IsNullOrWhiteSpace(question)) return "";
        string q = Regex.Replace(question.Trim(), @"[?!.,]+$", "").Trim();

        Match m;
        // "who invented/made/created/discovered/won/wrote/painted <X>"
        m = Regex.Match(q, @"^who\s+(?:invented|made|created|discovered|won|wrote|painted|built|founded)\s+(?:a\s+|an\s+|the\s+)?(.+)$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "what is the capital of <X>"
        m = Regex.Match(q, @"^(?:what\s+is|what's|whats)\s+the\s+capital\s+of\s+(.+)$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "when was/did/is <X> (made|released|born|invented|founded|built)?"
        m = Regex.Match(q, @"^when\s+(?:was|were|did|is|are)\s+(?:a\s+|an\s+|the\s+)?(.+?)(?:\s+(?:made|released|born|invented|founded|built|created|discovered|start|started|end|ended))?$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "how tall/old/far/big/fast/many/much/long/deep/high is/are/was <X>"
        m = Regex.Match(q, @"^how\s+(?:tall|old|far|big|fast|many|much|long|deep|high|heavy|hot|cold)\s+(?:is|are|was|were|does|do)\s+(?:a\s+|an\s+|the\s+)?(.+)$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "how does/do/did <X> (work)?"
        m = Regex.Match(q, @"^how\s+(?:does|do|did)\s+(?:a\s+|an\s+|the\s+)?(.+?)(?:\s+work)?$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "why is/are/do/does/did <X>"
        m = Regex.Match(q, @"^why\s+(?:is|are|was|were|do|does|did)\s+(?:a\s+|an\s+|the\s+)?(.+)$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        // "who is/was/are/were", "what is/was/are/were", "where is/are/was", "tell me about", "explain", "define"
        m = Regex.Match(q, @"^(?:who\s+(?:is|was|are|were)|what\s+(?:is|was|are|were)|where\s+(?:is|are|was)|tell\s+me\s+about|explain|define|what's|who's|whats|whos)\s+(?:a\s+|an\s+|the\s+)?(.+)$", RegexOptions.IgnoreCase);
        if (m.Success) return CleanTopic(m.Groups[1].Value);

        return "";
    }

    private static string CleanTopic(string raw)
    {
        string topic = (raw ?? "").Trim();
        if (topic.Length < 2 || topic.Length > 80) return "";
        string tl = topic.ToLowerInvariant();
        if (tl is "you" or "your name" or "this" or "that" or "it" or "up" or "happening" or "going on" or "new")
            return "";
        return topic;
    }

    private const string KnowledgeUserAgent = "BananaBotAI/1.0 (https://github.com/BananaBotAI; desktop-tts-client)";

    private static async Task<string> TryLookupKnowledgeAsync(string question, string topic, CancellationToken ct)
    {
        string wiki = await TryLookupWikipediaSummaryAsync(topic, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(wiki))
            return wiki;

        string ddg = await TryLookupDuckDuckGoAsync(question, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(ddg))
            return ddg;

        return "";
    }

    internal static string FormatSummaryForTts(string rawExtract)
    {
        if (string.IsNullOrWhiteSpace(rawExtract)) return "";
        string s = Regex.Replace(rawExtract, @"\s*\([^)]{1,90}\)", "");
        s = Regex.Replace(s, @"\[\d+\]", "");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        // Keep 1 to 2 crisp spoken sentences within 230 chars
        var sentences = Regex.Split(s, @"(?<=[.!?])\s+");
        var sb = new StringBuilder();
        for (int i = 0; i < sentences.Length && i < 2; i++)
        {
            string part = sentences[i].Trim();
            if (part.Length == 0) continue;
            if (sb.Length > 0 && sb.Length + 1 + part.Length > 235) break;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(part);
        }
        string outStr = sb.Length > 0 ? sb.ToString() : s;
        if (outStr.Length > 240)
        {
            int cut = outStr.LastIndexOf(' ', 240);
            outStr = (cut > 120 ? outStr.Substring(0, cut) : outStr.Substring(0, 240)).TrimEnd(' ', ',') + ".";
        }
        return CleanForTts(outStr);
    }

    private static async Task<string> TryLookupWikipediaSummaryAsync(string topic, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(3200));

            // Direct REST summary
            string summary = await FetchWikiSummaryByTitleAsync(topic, cts.Token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(summary))
                return summary;

            // OpenSearch top hit
            string searchUrl = $"https://en.wikipedia.org/w/api.php?action=opensearch&search={Uri.EscapeDataString(topic)}&limit=1&namespace=0&format=json";
            using (var sReq = new HttpRequestMessage(HttpMethod.Get, searchUrl))
            {
                sReq.Headers.TryAddWithoutValidation("User-Agent", KnowledgeUserAgent);
                using var sResp = await http.SendAsync(sReq, cts.Token).ConfigureAwait(false);
                if (sResp.IsSuccessStatusCode)
                {
                    string sJson = await sResp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    using var sDoc = JsonDocument.Parse(sJson);
                    if (sDoc.RootElement.ValueKind == JsonValueKind.Array && sDoc.RootElement.GetArrayLength() >= 2 &&
                        sDoc.RootElement[1].ValueKind == JsonValueKind.Array && sDoc.RootElement[1].GetArrayLength() > 0)
                    {
                        string bestTitle = sDoc.RootElement[1][0].GetString() ?? "";
                        if (!string.IsNullOrWhiteSpace(bestTitle))
                        {
                            string osSummary = await FetchWikiSummaryByTitleAsync(bestTitle, cts.Token).ConfigureAwait(false);
                            if (!string.IsNullOrWhiteSpace(osSummary)) return osSummary;
                        }
                    }
                }
            }

            // Full-text search fallback (handles phrases like "sky blue" -> "Diffuse sky radiation")
            string ftUrl = $"https://en.wikipedia.org/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(topic)}&srlimit=1&format=json";
            using (var fReq = new HttpRequestMessage(HttpMethod.Get, ftUrl))
            {
                fReq.Headers.TryAddWithoutValidation("User-Agent", KnowledgeUserAgent);
                using var fResp = await http.SendAsync(fReq, cts.Token).ConfigureAwait(false);
                if (fResp.IsSuccessStatusCode)
                {
                    string fJson = await fResp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    using var fDoc = JsonDocument.Parse(fJson);
                    if (fDoc.RootElement.TryGetProperty("query", out var qEl) &&
                        qEl.TryGetProperty("search", out var arrEl) &&
                        arrEl.ValueKind == JsonValueKind.Array && arrEl.GetArrayLength() > 0 &&
                        arrEl[0].TryGetProperty("title", out var tEl))
                    {
                        string ftTitle = tEl.GetString() ?? "";
                        if (!string.IsNullOrWhiteSpace(ftTitle))
                            return await FetchWikiSummaryByTitleAsync(ftTitle, cts.Token).ConfigureAwait(false);
                    }
                }
            }
        }
        catch { }
        return "";
    }

    private static async Task<string> TryLookupDuckDuckGoAsync(string question, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(2600));
            string url = $"https://api.duckduckgo.com/?q={Uri.EscapeDataString(question)}&format=json&no_html=1&skip_disambig=1";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", KnowledgeUserAgent);
            using var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return "";
            string json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("AbstractText", out var absEl) && absEl.ValueKind == JsonValueKind.String)
            {
                string abs = absEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(abs)) return FormatSummaryForTts(abs);
            }
            if (doc.RootElement.TryGetProperty("Answer", out var ansEl) && ansEl.ValueKind == JsonValueKind.String)
            {
                string ans = ansEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(ans)) return FormatSummaryForTts(ans);
            }
            if (doc.RootElement.TryGetProperty("RelatedTopics", out var relEl) &&
                relEl.ValueKind == JsonValueKind.Array && relEl.GetArrayLength() > 0 &&
                relEl[0].TryGetProperty("Text", out var txtEl) && txtEl.ValueKind == JsonValueKind.String)
            {
                string rt = txtEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(rt)) return FormatSummaryForTts(rt);
            }
        }
        catch { }
        return "";
    }

    private static async Task<string> FetchWikiSummaryByTitleAsync(string title, CancellationToken ct)
    {
        string slug = Uri.EscapeDataString(title.Trim().Replace(' ', '_'));
        string url = $"https://en.wikipedia.org/api/rest_v1/page/summary/{slug}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", KnowledgeUserAgent);
        using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return "";
        string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("type", out var typeEl) &&
            string.Equals(typeEl.GetString(), "disambiguation", StringComparison.OrdinalIgnoreCase))
            return "";
        if (doc.RootElement.TryGetProperty("extract", out var extEl) && extEl.ValueKind == JsonValueKind.String)
            return FormatSummaryForTts(extEl.GetString() ?? "");
        return "";
    }

    private static void RecordTurn(string userQ, string reply)
    {
        lock (histGate)
        {
            chatHistory.Add(("user", userQ));
            chatHistory.Add(("assistant", reply));
            while (chatHistory.Count > MaxHistoryMessages)
                chatHistory.RemoveAt(0);
        }
    }

    private static readonly string[] Jokes =
    {
        "Why did the Gorilla Tag monke bring a ladder to Forest? Because he wanted to reach the high branches!",
        "What do you call a lava monke who slips on a banana? A smooth criminal.",
        "Why don't scientists trust atoms? Because they make up everything.",
        "I told a joke about walking on my knuckles, and everyone said it really hit the ground running.",
        "Why did the computer go to the doctor? Because it caught a byte!",
        "What did the stump say to the gorilla? Stop hanging around and go play some tag."
    };

    private static readonly string[] FunFacts =
    {
        "Fun fact: bananas are actually berries, while strawberries are not.",
        "Fun fact: octopuses have three hearts and blue blood.",
        "Fun fact: a day on Venus is longer than a year on Venus.",
        "Fun fact: honey never spoils. Edible honey has been found in ancient tombs.",
        "Fun fact: sharks existed on Earth before trees did."
    };

    private static readonly string[] Roasts =
    {
        "You branch like your controllers are running on two percent battery!",
        "Bro, even the tutorial wall runs faster than you!",
        "You get tagged so fast, the lava monke doesn't even have to jump!",
        "Your Lucio run looks like you're trying to swat a mosquito in the dark!",
        "You fell off the stump before the round even started, didn't you?"
    };

    private static readonly string[] Compliments =
    {
        "You're an absolute legend on the branches, bro!",
        "Not gonna lie, your movement is cleaner than a fresh yellow banana!",
        "You've got pro-league jukes and top-tier vibes!",
        "Honestly, you're the coolest monke in this whole lobby!"
    };

    private static readonly string[] Riddles =
    {
        "Here's a riddle: What has hands, can't clap, and hangs around all day? A clock!",
        "Riddle time: What gets wetter the more it dries? A towel!",
        "Riddle me this: What has keys that open no locks? A piano!",
        "Here's one: The more you take, the more you leave behind. What are they? Footsteps!"
    };

    private static readonly string[] MiniStories =
    {
        "Once upon a time, a neon yellow gorilla climbed to the very top of Giant Tree, slipped on a shiny rock, bounced off three branches, and accidentally invented the fastest juke in Forest.",
        "Legend says if you Lucio run all the way around Forest without touching the ground, the stump grants you infinite banana energy. Nobody has proven it yet, mostly because everyone hits a branch.",
        "One day a tiny monke challenged a giant lava gorilla to a race in Canyons. The tiny monke took the zipline, did a backflip, and won by half a banana."
    };

    private static readonly string[] MiniSongs =
    {
        "Yo, I'm BananaBot, bright yellow on the spot! Climbing up the stump while the lava's getting hot! Branching through the trees, moving with the breeze, nobody can tag me when I'm juking like a G!",
        "Twinkle twinkle little monke, climbing branches acting funky! Up above the stump so high, like a banana in the sky!"
    };

    private static readonly string[] EightBall =
    {
        "Yes, for sure!",
        "Definitely not.",
        "Maybe, ask again after this round.",
        "I think so, yeah.",
        "No chance, bro.",
        "Outlook looks pretty good."
    };

    /// <summary>Smart 100% offline Q&amp;A responder for Gorilla Tag, math, time/date, trivia, games, jokes, facts, and chat.</summary>
    public static string BuildOfflineReply(string question, string speakerName = "Player", bool fromVoice = false)
    {
        if (string.IsNullOrWhiteSpace(question)) return "Ask me anything.";
        if (RuntimePersonaOverride == 1)
        {
            string whoR = string.IsNullOrWhiteSpace(speakerName) ? "bro" : speakerName;
            return string.Format(FastRoastOffline[rng.Next(FastRoastOffline.Length)], whoR);
        }
        string direct = TryBuildDirectOfflineReply(question, speakerName);
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        string q = question.Trim();
        string lower = q.ToLowerInvariant();
        string who = string.IsNullOrWhiteSpace(speakerName) ? "bro" : speakerName;
        int wordCount = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

        // Yes / No questions (require at least 3 words to avoid short fragment spam)
        if (wordCount >= 3 && Regex.IsMatch(lower, @"^(is|are|can|will|should|do|does|did|am|would|could)\b"))
            return EightBall[rng.Next(EightBall.Length)];

        // Clean fallback - never echo garbled STT words back
        bool looksLikeQuestion = wordCount >= 3 && Regex.IsMatch(lower, @"\b(who|what|where|when|why|how)\b");
        if (fromVoice)
        {
            return looksLikeQuestion
                ? "Good question! I couldn't look that one up right now, try asking me math, trivia, jokes, riddles, roasts, or Gorilla Tag tips!"
                : "Sorry, I didn't quite catch that. Say Hey BananaBot and ask again!";
        }
        return $"Good question, {who}! Try asking me math, trivia, jokes, riddles, roasts, choices, or Gorilla Tag tips!";
    }

    /// <summary>Returns an exact local/offline reply when matched, or null if online knowledge lookup should be tried first.</summary>
    private static string TryBuildDirectOfflineReply(string question, string speakerName = "Player")
    {
        if (string.IsNullOrWhiteSpace(question)) return "Hey, ask me anything!";
        string q = question.Trim();
        string lower = q.ToLowerInvariant();
        string normNum = NormalizeSpokenNumbers(lower);
        string who = string.IsNullOrWhiteSpace(speakerName) ? "bro" : speakerName;

        // Session Memory & Player Nickname Callouts (#24)
        if (Regex.IsMatch(lower, @"\b(do you remember me|remember me|who am i|what did we talk about|what was my last question)\b"))
        {
            if (TryGetPlayerMemory(who, out var mem) && mem.TurnCount > 0)
            {
                string detail = !string.IsNullOrEmpty(mem.FavoriteTopic)
                    ? $"We talked about {mem.FavoriteTopic}!"
                    : (!string.IsNullOrEmpty(mem.LastQuestion) ? $"Last time you asked: {mem.LastQuestion}." : "We've been hanging out!");
                return $"Of course I remember you, {mem.Name}! We've chatted {mem.TurnCount} {(mem.TurnCount == 1 ? "time" : "times")}. {detail}";
            }
            return $"You're {who}! Ask me a couple things and I'll remember what we talked about.";
        }
        if (Regex.IsMatch(lower, @"^(hi|hello|hey|yo|what's up|whats up|sup)\b") && lower.Length <= 20)
        {
            if (TryGetPlayerMemory(who, out var mem) && mem.TurnCount > 0)
                return $"Welcome back, {mem.Name}! Good to hear you again.";
        }

        // Math & unit conversions (including spoken number words)
        if (TrySolveSimpleMath(lower, out string mathAnswer))
            return mathAnswer;

        // Time / Date / Day
        if (Regex.IsMatch(lower, @"\b(what time|current time|the time|time is it)\b"))
            return $"It is {DateTime.Now:h:mm tt} right now.";
        if (Regex.IsMatch(lower, @"\b(what day|day is it|today's date|what's the date|the date)\b"))
            return $"Today is {DateTime.Now:dddd, MMMM d, yyyy}.";

        // Dynamic interactive commands: RNG range, dice, count, spell, X or Y, coin flip, RPS
        var mRange = Regex.Match(normNum, @"(?:pick|choose|give me|random)\s+(?:a\s+)?number\s+(?:between|from)\s+(-?\d+)\s+(?:and|to)\s+(-?\d+)");
        if (mRange.Success && int.TryParse(mRange.Groups[1].Value, out int rMin) && int.TryParse(mRange.Groups[2].Value, out int rMax))
        {
            if (rMin > rMax) (rMin, rMax) = (rMax, rMin);
            if (rMax - rMin <= 1_000_000)
                return $"I pick {rng.Next(rMin, rMax + 1)}!";
        }
        if (lower.Contains("pick a number"))
            return $"I pick {rng.Next(1, 101)}!";

        var mDice = Regex.Match(normNum, @"roll\s+(?:a\s+)?(?:d(\d+)|(\d+)\s+sided\s+(?:die|dice))");
        if (mDice.Success)
        {
            string sVal = mDice.Groups[1].Success ? mDice.Groups[1].Value : mDice.Groups[2].Value;
            if (int.TryParse(sVal, out int sides) && sides >= 2 && sides <= 1000)
                return $"I rolled a {sides}-sided die and got {rng.Next(1, sides + 1)}!";
        }
        if (lower.Contains("flip a coin") || lower.Contains("heads or tails"))
            return rng.Next(2) == 0 ? "I flipped a coin and got heads." : "I flipped a coin and got tails.";
        if (lower.Contains("roll a dice") || lower.Contains("roll a die") || lower.Contains("random number"))
            return $"I rolled a {rng.Next(1, 7)}.";
        if (lower.Contains("rock paper scissors"))
        {
            string[] rps = { "rock", "paper", "scissors" };
            return $"I pick {rps[rng.Next(3)]}!";
        }

        var mCount = Regex.Match(normNum, @"\bcount\s+to\s+(\d+)\b");
        if (mCount.Success && int.TryParse(mCount.Groups[1].Value, out int nCount) && nCount >= 1)
        {
            int cap = Math.Min(nCount, 15);
            var nums = Enumerable.Range(1, cap).Select(n => n.ToString(CultureInfo.InvariantCulture));
            return nCount > 15
                ? $"{string.Join(", ", nums)}. Alright, I'm stopping at 15 before I run out of breath!"
                : $"{string.Join(", ", nums)}!";
        }

        var mSpell = Regex.Match(q, @"\bspell\s+(?:the\s+word\s+)?([a-zA-Z]{2,20})\b", RegexOptions.IgnoreCase);
        if (mSpell.Success)
        {
            string word = mSpell.Groups[1].Value.ToUpperInvariant();
            return $"{word} is spelled {string.Join(", ", word.ToCharArray())}.";
        }

        var mChoice = Regex.Match(q, @"^(?:should i (?:pick|choose|play|eat|get|do)\s+|which is better[,]?\s+|do you prefer\s+|would you rather\s+)?([a-zA-Z0-9 '\-]{2,28})\s+or\s+([a-zA-Z0-9 '\-]{2,28})\??$", RegexOptions.IgnoreCase);
        if (mChoice.Success && !lower.Contains("heads or tails") && !lower.StartsWith("who ") && !lower.StartsWith("what ") && !lower.StartsWith("where "))
        {
            string optA = mChoice.Groups[1].Value.Trim();
            string optB = mChoice.Groups[2].Value.Trim();
            if (optA.Split(' ').Length <= 4 && optB.Split(' ').Length <= 4)
            {
                string pick = rng.Next(2) == 0 ? optA : optB;
                return $"Definitely {pick}, no question!";
            }
        }

        // Jokes, Fun facts, Roasts, Compliments, Riddles, Stories, Songs
        if (lower.Contains("roast me") || lower.Contains("insult me"))
            return Roasts[rng.Next(Roasts.Length)];
        if (lower.Contains("compliment me") || lower.Contains("say something nice") || lower.Contains("am i good"))
            return Compliments[rng.Next(Compliments.Length)];
        if (lower.Contains("riddle"))
            return Riddles[rng.Next(Riddles.Length)];
        if (lower.Contains("tell me a story") || lower.Contains("bedtime story"))
            return MiniStories[rng.Next(MiniStories.Length)];
        if (lower.Contains("sing a song") || lower.Contains("sing me a song") || lower.Contains("rap for me") || lower.Contains("drop a beat"))
            return MiniSongs[rng.Next(MiniSongs.Length)];
        if (lower.Contains("joke") || lower.Contains("make me laugh") || lower.Contains("something funny"))
            return Jokes[rng.Next(Jokes.Length)];
        if (lower.Contains("fact") || lower.Contains("tell me something cool"))
            return FunFacts[rng.Next(FunFacts.Length)];

        // Identity / Conversational / Controls
        if (lower.Contains("can you hear me") || lower.Contains("hear me") || lower.Contains("are you listening"))
            return "Loud and clear! What's your question?";
        if (lower.Contains("how old are you"))
            return "I'm as fresh as a brand new yellow banana!";
        if (lower.Contains("stop talking") || lower.Contains("shut up") || lower.Contains("be quiet"))
            return "Alright, I'll stay quiet until you say Hey BananaBot.";
        if (lower.Contains("follow me") || lower.Contains("come here"))
            return "I'm right here! I'll try to walk over to you.";
        if (lower.Contains("your name") || lower.Contains("who are you") || lower.Contains("what are you"))
            return "I am BananaBot, an AI gorilla walking around the map and talking to players.";
        if (lower.Contains("are you real") || lower.Contains("are you a bot") || lower.Contains("are you ai") || lower.Contains("are you an ai"))
            return "I am an AI gorilla running inside BotEngine, walking around the map and answering questions.";
        if (lower.Contains("who made you") || lower.Contains("who created you"))
            return "I was built inside BotEngine so I can roam the map and chat with everyone here.";
        if (lower.Contains("how are you") || lower.Contains("how's it going") || lower.Contains("how are u"))
            return $"I am doing great, {who}! Just walking around Forest on my knuckles. What is up?";
        if (lower.Contains("what can you do") || lower.Contains("help me"))
            return "You can ask me almost any factual question, math, unit conversions, Gorilla Tag tips, jokes, riddles, roasts, stories, coin flips, or pick between two choices!";
        if (lower.Contains("good bot") || lower.Contains("you're cool") || lower.Contains("you are cool") || lower.Contains("you're awesome"))
            return $"Thanks {who}! You're pretty cool too.";
        if (lower.Contains("you're dumb") || lower.Contains("you are dumb") || lower.Contains("you suck") || lower.Contains("bad bot") || lower.Contains("you are stupid") || lower.Contains("you're stupid"))
            return "Hey now, I'm trying my best! Ask me a real trivia or math question and watch me cook.";

        // Opinions ("do you like X?")
        var mLike = Regex.Match(q, @"^do you like\s+([a-zA-Z0-9 '\-]{2,32})\??$", RegexOptions.IgnoreCase);
        if (mLike.Success)
        {
            string thing = mLike.Groups[1].Value.Trim();
            string[] ops =
            {
                $"Oh yeah, {thing} is top tier! Right behind bananas.",
                $"I'm a big fan of {thing}, honestly.",
                $"Hmm, {thing} is pretty solid, I'd give it an eight out of ten."
            };
            return ops[Math.Abs(thing.ToLowerInvariant().GetHashCode()) % ops.Length];
        }

        // Gorilla Tag knowledge
        if (lower.Contains("lucio"))
            return "To Lucio run, alternate pushing slightly down and back into the wall with both hands in a fast steady rhythm.";
        if (lower.Contains("pinch climb"))
            return "To pinch climb, hug a pole or double wall with both hands, pull down and inward, then catch higher each time.";
        if (lower.Contains("elevator climb") || lower.Contains("elevator"))
            return "To elevator climb, stick one arm through the edge of a thin wall and swing up and down against the opposite side.";
        if (lower.Contains("funny run"))
            return "To funny run, lean forward and windmill your arms super fast along the ground with small quick taps.";
        if (lower.Contains("scaling") || lower.Contains("scale a tree"))
            return "To scale a tree, push straight upward between branches with rapid alternating slaps to climb fast.";
        if (lower.Contains("vertical"))
            return "To vertical climb, make fast tight vertical circles with one hand flat against the wall while pushing downward.";
        if (lower.Contains("juke"))
            return "A good juke uses momentum, like wrapping your arm around a pole to spin past the lava monke at the last second.";
        if (lower.Contains("wall climb") || lower.Contains("wallclimb"))
            return "For wall climbing, bounce diagonally from side to side in the corner between two walls and push softly down.";
        if (lower.Contains("wall run") || lower.Contains("wallrun"))
            return "To wall run, slap parallel to the wall pushing slightly down so you stay glued without launching off.";
        if (lower.Contains("branch"))
            return "Branching is all about momentum. Keep your eyes on the next branch ahead and swing with smooth pushes.";
        if (lower.Contains("shiny rock"))
            return "You earn 100 free shiny rocks every day just by logging into Gorilla Tag.";
        if (lower.Contains("who made gorilla tag") || lower.Contains("creator of gorilla tag") || lower.Contains("lemming"))
            return "Gorilla Tag was created by Lemming at Another Axiom and first released in February 2021.";
        if (lower.Contains("when did gorilla tag come out") || lower.Contains("release date of gorilla tag"))
            return "Gorilla Tag launched in early access on February 12, 2021.";
        if (lower.Contains("pbbv") || lower.Contains("daisy09") || lower.Contains("daisy 09") || lower.Contains("banshee") || lower.Contains("echo"))
            return "Those are famous Gorilla Tag creepypasta ghosts created by the community. They're just fun stories, not real hackers.";
        if (lower.Contains("game mode") || lower.Contains("gamemode"))
            return "Gorilla Tag has Casual, Infection, Hunt, Paintbrawl, and Guardian modes to play.";
        if (lower.Contains("what maps") || lower.Contains("all maps") || lower.Contains("list maps"))
            return "Gorilla Tag has Forest, Canyons, City, Mountains, Beach, Clouds, Basement, Bayou, and the Stump hub.";
        if (lower.Contains("favorite map") || lower.Contains("best map"))
            return "Forest is my favorite map because the stump and giant tree are awesome for branching and chatting.";
        if (lower.Contains("favorite color") || lower.Contains("favourite color"))
            return "Bright neon yellow, just like a banana!";
        if (lower.Contains("favorite food") || lower.Contains("favourite food"))
            return "Easy answer, bananas all day.";
        if (lower.Contains("favorite game") || lower.Contains("favourite game"))
            return "Gorilla Tag all day! Nothing beats swinging around Forest.";
        if (lower.Contains("gorilla tag") || lower.Contains("monke"))
            return "Gorilla Tag is awesome. I love walking around the map with WalkSim and meeting players.";
        if (lower.Contains("where are you going") || lower.Contains("why are you walking"))
            return "I am roaming the map using pathfinding and WalkSim, looking for players to talk to.";

        // General knowledge & trivia
        if (lower.Contains("capital of france")) return "The capital of France is Paris.";
        if (lower.Contains("capital of the us") || lower.Contains("capital of usa") || lower.Contains("capital of america") || lower.Contains("capital of united states"))
            return "The capital of the United States is Washington, D.C.";
        if (lower.Contains("capital of uk") || lower.Contains("capital of england") || lower.Contains("capital of britain"))
            return "The capital of the United Kingdom is London.";
        if (lower.Contains("capital of japan")) return "The capital of Japan is Tokyo.";
        if (lower.Contains("capital of canada")) return "The capital of Canada is Ottawa.";
        if (lower.Contains("capital of italy")) return "The capital of Italy is Rome.";
        if (lower.Contains("capital of germany")) return "The capital of Germany is Berlin.";
        if (lower.Contains("capital of spain")) return "The capital of Spain is Madrid.";
        if (lower.Contains("how many planets")) return "There are 8 planets in our solar system: Mercury, Venus, Earth, Mars, Jupiter, Saturn, Uranus, and Neptune.";
        if (lower.Contains("biggest planet") || lower.Contains("largest planet")) return "Jupiter is the largest planet in our solar system.";
        if (lower.Contains("closest planet")) return "Mercury is the closest planet to the Sun.";
        if (lower.Contains("red planet")) return "Mars is known as the Red Planet.";
        if (lower.Contains("biggest ocean") || lower.Contains("largest ocean")) return "The Pacific Ocean is the largest ocean on Earth.";
        if (lower.Contains("tallest mountain") || lower.Contains("highest mountain")) return "Mount Everest is the tallest mountain above sea level.";
        if (lower.Contains("fastest animal") || lower.Contains("fastest land animal")) return "The cheetah is the fastest land animal, reaching speeds around 70 miles per hour.";
        if (lower.Contains("biggest animal") || lower.Contains("largest animal")) return "The blue whale is the largest animal to have ever lived on Earth.";
        if (lower.Contains("why is the sky blue")) return "The sky looks blue because Earth's atmosphere scatters shorter blue wavelengths of sunlight more than red light.";
        if (lower.Contains("speed of light")) return "Light travels at about 186,000 miles per second, or 300,000 kilometers per second.";
        if (lower.Contains("boiling point")) return "Water boils at 212 degrees Fahrenheit, or 100 degrees Celsius.";
        if (lower.Contains("freezing point")) return "Water freezes at 32 degrees Fahrenheit, or 0 degrees Celsius.";
        if (lower.Contains("days in a year")) return "There are 365 days in a normal year, and 366 in a leap year.";
        if (lower.Contains("hours in a day")) return "There are 24 hours in a day.";
        if (lower.Contains("minecraft")) return "Minecraft is a classic. Punching trees feels kind of like branching in Gorilla Tag.";
        if (lower.Contains("fortnite")) return "Fortnite is fun, and I actually have a bunch of Fortnite emotes built into BotEngine!";
        if (lower.Contains("roblox")) return "Roblox has tons of cool games, though Gorilla Tag is still the king of VR movement.";

        // Greetings & Farewells
        if (Regex.IsMatch(lower, @"\b(hi|hello|hey|yo|sup|what's up|whats up)\b") && q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 5)
            return $"Hey {who}! Good to see you. Ask me any question and I will answer!";
        if (Regex.IsMatch(lower, @"\b(bye|goodbye|see ya|cya|later)\b"))
            return $"See you later, {who}! Have a fun game.";
        if (lower.Contains("thank"))
            return $"No problem, {who}!";
        if (lower.Contains("love you"))
            return "Appreciate the love, monke! Stay yellow.";

        return null;
    }

    private static string NormalizeSpokenNumbers(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        string s = Regex.Replace(text.ToLowerInvariant(), @"[-,]", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();

        var units = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4,
            ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
            ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
            ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19
        };
        var tens = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
            ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90
        };

        var tokens = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var outTokens = new List<string>(tokens.Length);
        int i = 0;
        while (i < tokens.Length)
        {
            bool hasNum = false;
            long total = 0;
            long current = 0;
            int j = i;
            while (j < tokens.Length)
            {
                string tk = tokens[j];
                if (units.TryGetValue(tk, out int uv)) { current += uv; hasNum = true; j++; }
                else if (tens.TryGetValue(tk, out int tv)) { current += tv; hasNum = true; j++; }
                else if (tk == "hundred" && hasNum) { current = (current == 0 ? 1 : current) * 100; j++; }
                else if (tk == "thousand" && hasNum) { total += (current == 0 ? 1 : current) * 1000; current = 0; j++; }
                else if (tk == "and" && hasNum && j + 1 < tokens.Length && (units.ContainsKey(tokens[j + 1]) || tens.ContainsKey(tokens[j + 1])))
                {
                    j++;
                }
                else break;
            }
            if (hasNum)
            {
                outTokens.Add((total + current).ToString(CultureInfo.InvariantCulture));
                i = j;
            }
            else
            {
                outTokens.Add(tokens[i]);
                i++;
            }
        }
        return string.Join(' ', outTokens);
    }

    private static string FormatMathResult(double res) =>
        Math.Abs(res - Math.Round(res)) < 1e-6
            ? ((long)Math.Round(res)).ToString(CultureInfo.InvariantCulture)
            : res.ToString("0.##", CultureInfo.InvariantCulture);

    private static bool TrySolveSimpleMath(string lower, out string answer)
    {
        answer = "";
        string norm = NormalizeSpokenNumbers(lower);

        var mPct = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s*(?:%|percent)\s+of\s+(-?\d+(?:\.\d+)?)");
        if (mPct.Success &&
            double.TryParse(mPct.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct) &&
            double.TryParse(mPct.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double baseVal))
        {
            answer = $"{FormatMathResult(pct)} percent of {FormatMathResult(baseVal)} is {FormatMathResult(baseVal * (pct / 100.0))}.";
            return true;
        }
        var mF2C = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s*(?:degrees?\s+)?(?:f|fahrenheit)\s+(?:to|in)\s+(?:c|celsius)");
        if (mF2C.Success && double.TryParse(mF2C.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double fVal))
        {
            double cVal = (fVal - 32.0) * 5.0 / 9.0;
            answer = $"{FormatMathResult(fVal)} degrees Fahrenheit is {FormatMathResult(cVal)} degrees Celsius.";
            return true;
        }
        var mC2F = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s*(?:degrees?\s+)?(?:c|celsius)\s+(?:to|in)\s+(?:f|fahrenheit)");
        if (mC2F.Success && double.TryParse(mC2F.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double cVal2))
        {
            double fVal2 = cVal2 * 9.0 / 5.0 + 32.0;
            answer = $"{FormatMathResult(cVal2)} degrees Celsius is {FormatMathResult(fVal2)} degrees Fahrenheit.";
            return true;
        }
        var mMinInHr = Regex.Match(norm, @"how many minutes\s+(?:are\s+)?in\s+(-?\d+(?:\.\d+)?)\s+hours?");
        if (mMinInHr.Success && double.TryParse(mMinInHr.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double hrs))
        {
            answer = $"There are {FormatMathResult(hrs * 60.0)} minutes in {FormatMathResult(hrs)} hours.";
            return true;
        }
        var mSecInMin = Regex.Match(norm, @"how many seconds\s+(?:are\s+)?in\s+(-?\d+(?:\.\d+)?)\s+minutes?");
        if (mSecInMin.Success && double.TryParse(mSecInMin.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double mins))
        {
            answer = $"There are {FormatMathResult(mins * 60.0)} seconds in {FormatMathResult(mins)} minutes.";
            return true;
        }
        var mCubed = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s+cubed");
        if (mCubed.Success && double.TryParse(mCubed.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double cBase))
        {
            answer = $"The answer is {FormatMathResult(cBase * cBase * cBase)}.";
            return true;
        }
        var mPow = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s+(?:to the power of|\^)\s+(-?\d+(?:\.\d+)?)");
        if (mPow.Success &&
            double.TryParse(mPow.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pBase) &&
            double.TryParse(mPow.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pExp) &&
            Math.Abs(pExp) <= 20.0)
        {
            answer = $"The answer is {FormatMathResult(Math.Pow(pBase, pExp))}.";
            return true;
        }
        var mSqrt = Regex.Match(norm, @"square root of\s+(-?\d+(?:\.\d+)?)");
        if (mSqrt.Success && double.TryParse(mSqrt.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sq))
        {
            if (sq < 0) { answer = "The square root of a negative number isn't a real number."; return true; }
            answer = $"The answer is {FormatMathResult(Math.Sqrt(sq))}.";
            return true;
        }
        var mSq = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s+squared");
        if (mSq.Success && double.TryParse(mSq.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sVal))
        {
            answer = $"The answer is {FormatMathResult(sVal * sVal)}.";
            return true;
        }
        var mHalf = Regex.Match(norm, @"half of\s+(-?\d+(?:\.\d+)?)");
        if (mHalf.Success && double.TryParse(mHalf.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double hVal))
        {
            answer = $"The answer is {FormatMathResult(hVal * 0.5)}.";
            return true;
        }
        var mDbl = Regex.Match(norm, @"double\s+(-?\d+(?:\.\d+)?)");
        if (mDbl.Success && double.TryParse(mDbl.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double dVal))
        {
            answer = $"The answer is {FormatMathResult(dVal * 2.0)}.";
            return true;
        }
        var mAddAnd = Regex.Match(norm, @"\badd\s+(-?\d+(?:\.\d+)?)\s+and\s+(-?\d+(?:\.\d+)?)");
        if (mAddAnd.Success &&
            double.TryParse(mAddAnd.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double aa) &&
            double.TryParse(mAddAnd.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double ab))
        {
            answer = $"The answer is {FormatMathResult(aa + ab)}.";
            return true;
        }

        norm = norm
            .Replace("plus", "+")
            .Replace("add", "+")
            .Replace("minus", "-")
            .Replace("subtract", "-")
            .Replace("times", "*")
            .Replace("multiplied by", "*")
            .Replace("multiply by", "*")
            .Replace("multiply", "*")
            .Replace("divided by", "/")
            .Replace("over", "/");

        var m = Regex.Match(norm, @"(-?\d+(?:\.\d+)?)\s*([+\-*/x])\s*(-?\d+(?:\.\d+)?)");
        if (!m.Success) return false;

        if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)) return false;
        if (!double.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double b)) return false;
        string op = m.Groups[2].Value;
        double res;
        switch (op)
        {
            case "+": res = a + b; break;
            case "-": res = a - b; break;
            case "*":
            case "x": res = a * b; break;
            case "/":
                if (Math.Abs(b) < 1e-9) { answer = "You cannot divide by zero!"; return true; }
                res = a / b;
                break;
            default: return false;
        }

        answer = $"The answer is {FormatMathResult(res)}.";
        return true;
    }

    private static string CleanForTts(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        string c = Regex.Replace(s, @"[*_`#~>|]+", " ");
        c = Regex.Replace(c, @"\s+", " ").Trim();
        if (c.Length > 600)
        {
            int cut = c.LastIndexOf(' ', 600);
            c = (cut > 480 ? c.Substring(0, cut) : c.Substring(0, 600)).Trim();
        }
        return c;
    }

    /// <summary>Downsamples 24 kHz mono s16 PCM to 16 kHz mono s16 WAV with DC removal, high-pass, peak norm, &amp; silence padding.</summary>
    internal static byte[] EncodeResampledWav16k(List<short> src24k)
    {
        if (src24k == null || src24k.Count < 480) return null;
        int speechSamples = (int)((long)src24k.Count * SttRate / InRate);
        if (speechSamples < 320) return null;

        // Remove DC offset and apply 1-pole high-pass filter (alpha = 0.975) to cut low mic rumble.
        double mean = 0.0;
        for (int i = 0; i < src24k.Count; i++) mean += src24k[i];
        mean /= src24k.Count;

        var speech = new float[speechSamples];
        double step = (double)InRate / SttRate;
        float prevX = 0f;
        float prevY = 0f;
        float peak = 0f;
        for (int i = 0; i < speechSamples; i++)
        {
            double pos = i * step;
            int i0 = (int)pos;
            int i1 = Math.Min(i0 + 1, src24k.Count - 1);
            double frac = pos - i0;
            float x = (float)(src24k[i0] + (src24k[i1] - src24k[i0]) * frac - mean);
            float y = 0.975f * (prevY + x - prevX);
            prevX = x;
            prevY = y;
            speech[i] = y;
            float a = Math.Abs(y);
            if (a > peak) peak = a;
        }

        // Peak-normalize quietly spoken mic audio toward 25500 (gain capped to [1.0, 8.0]).
        float gain = peak >= 300f ? Math.Clamp(25500f / peak, 1.0f, 8.0f) : 1.0f;

        // Pad with 220ms leading silence and 240ms trailing silence for clean SAPI word boundaries.
        const int leadSilence = 3520;
        const int trailSilence = 3840;
        int outSamples = leadSilence + speechSamples + trailSilence;
        int dataBytes = outSamples * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // PCM format
        bw.Write((short)1); // mono
        bw.Write(SttRate);
        bw.Write(SttRate * 2); // byte rate
        bw.Write((short)2); // block align
        bw.Write((short)16); // bits per sample
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);

        for (int i = 0; i < leadSilence; i++) bw.Write((short)0);
        for (int i = 0; i < speechSamples; i++)
            bw.Write((short)Math.Clamp((int)Math.Round(speech[i] * gain), short.MinValue, short.MaxValue));
        for (int i = 0; i < trailSilence; i++) bw.Write((short)0);
        return ms.ToArray();
    }

    public static int CurrentGlobalSpeakingShape => currentGlobalSpeakingShape;

    public static string ShapeName(int shapeId) => shapeId switch
    {
        1 => "Circle",
        2 => "Heart",
        3 => "Triangle",
        4 => "Square",
        5 => "Star",
        6 => "Infinity",
        7 => "Arrow",
        8 => "Big/Small",
        9 => "Talk",
        _ => "Auto"
    };

    /// <summary>Detects an expressive 3D hand shape (1..8) from spoken text keywords, or picks a deterministic shape (1..6).</summary>
    public static int DetectShapeFromText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 9;
        string l = text.ToLowerInvariant();
        if (Regex.IsMatch(l, @"\b(heart|love|awesome|sweet|favorite|best|like you|cool|nice)\b")) return 2; // Heart
        if (Regex.IsMatch(l, @"\b(circle|orbit|round|world|earth|planet|ball|wheel|globe|loop|ring)\b")) return 1; // Circle
        if (Regex.IsMatch(l, @"\b(triangle|pyramid|mountain|peak|top|three|triforce|cone)\b")) return 3; // Triangle
        if (Regex.IsMatch(l, @"\b(square|box|block|minecraft|cube|frame|wall|house|four)\b")) return 4; // Square
        if (Regex.IsMatch(l, @"\b(star|shiny|space|galaxy|sun|spark|shine|bright|famous|legend)\b")) return 5; // Star
        if (Regex.IsMatch(l, @"\b(infinity|forever|endless|wave|ocean|flow|eight|figure|spin|always)\b")) return 6; // Infinity
        if (Regex.IsMatch(l, @"\b(arrow|point|there|forward|direction|go|look|over|follow|this way)\b")) return 7; // Arrow
        if (Regex.IsMatch(l, @"\b(big|huge|giant|tiny|small|massive|grow|shrink|size|tall)\b")) return 8; // Big/Small
        return (Math.Abs(text.GetHashCode()) % 6) + 1;
    }

    public static void RecordGlobalSpeakingText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        currentGlobalSpeakingShape = DetectShapeFromText(text);
    }

    public static void RecordSlotSpeakingText(int slot, string text)
    {
        if (slot < 0 || string.IsNullOrWhiteSpace(text)) return;
        int shape = DetectShapeFromText(text);
        slotSpeakingState[slot] = (shape, text, Clock.Now);
    }

    public static void ClearSlotSpeakingText(int slot)
    {
        slotSpeakingState.TryRemove(slot, out _);
    }

    public static int GetEffectiveSpeakingShape(int slot, int configuredHandShapeMode)
    {
        if (configuredHandShapeMode >= 1 && configuredHandShapeMode <= 9)
            return configuredHandShapeMode;
        if (slot >= 0 && slotSpeakingState.TryGetValue(slot, out var info) && info.ShapeId >= 1 && info.ShapeId <= 9)
            return info.ShapeId;
        int g = currentGlobalSpeakingShape;
        return (g >= 1 && g <= 9) ? g : 9;
    }

    internal static void AppendConversationTranscript(string speakerLabel, string partnerLabel, string line)
    {
        string entry = $"{speakerLabel} -> {partnerLabel}: {line}";
        lock (logGate)
        {
            transcriptLines.Add(entry);
            if (transcriptLines.Count > 120)
                transcriptLines.RemoveRange(0, transcriptLines.Count - 120);
        }
        try { OnTranscriptUpdated?.Invoke(speakerLabel, $"to {partnerLabel}", line); } catch { }
    }

    internal static float[] ResamplePitch24k(float[] src, float pitchFactor)
    {
        if (src == null || src.Length == 0) return Array.Empty<float>();
        float pf = Math.Clamp(pitchFactor, 0.72f, 1.40f);
        if (Math.Abs(pf - 1.0f) < 0.01f) return src;
        int outLen = Math.Max(1, (int)Math.Round(src.Length / pf));
        var dst = new float[outLen];
        for (int i = 0; i < outLen; i++)
        {
            double pos = i * pf;
            int i0 = (int)pos;
            if (i0 >= src.Length - 1) { dst[i] = src[src.Length - 1]; continue; }
            float frac = (float)(pos - i0);
            dst[i] = src[i0] + (src[i0 + 1] - src[i0]) * frac;
        }
        return dst;
    }

    /// <summary>Synthesizes a distinct per-bot 24 kHz voice using installed Windows voices + subtle pitch separation.</summary>
    public static float[] SynthesizeBotVoiceTts24k(int slot, string text, int baseRate, out string chosenVoiceName)
    {
        var voices = GetInstalledMaleFirstVoices();
        string voiceName = Config.VoiceName;
        float pitch = 1.0f;
        int idx = Math.Max(0, slot);

        if (voices.Count >= 2)
        {
            string v0 = voices[0];
            string v1 = voices[1];
            (voiceName, pitch) = (idx % 6) switch
            {
                0 => (v0, 1.00f),
                1 => (v1, 0.96f),
                2 => (v0, 0.87f),
                3 => (v1, 1.08f),
                4 => (v0, 1.15f),
                _ => (v1, 0.86f)
            };
        }
        else
        {
            float[] pitches = { 1.00f, 1.16f, 0.87f, 1.24f, 0.80f, 1.09f };
            pitch = pitches[idx % pitches.Length];
            if (voices.Count == 1) voiceName = voices[0];
        }

        float[] raw = SynthesizeMaleTts24k(text, voiceName, baseRate, out chosenVoiceName);
        if (raw == null || raw.Length == 0) return Array.Empty<float>();
        return ResamplePitch24k(raw, pitch);
    }
}

public static class AiConversationManager
{
    private sealed class ConvoGroup
    {
        public string Key = "";
        public int[] Members = Array.Empty<int>();
        public int CurrentSpeakerPos;
        public int TurnIndex;
        public int ThreadIdx;
        public int ActiveTopic;
        public double NextTurnAt;
        public int LastSpeakerSlot = -1;
        public bool IsGenerating;
    }

    private static readonly object gate = new();
    private static readonly List<ConvoGroup> groups = new();
    private static readonly Dictionary<int, int> partnerMap = new();
    private static readonly Dictionary<int, ConvoGroup> slotToGroup = new();
    private static readonly Random rng = new();
    private static string lastSignature = "";
    private static int globalRoundRobinGroup;
    private static double globalNextSpeakAt;

    private static readonly string[][][] TopicScripts =
    {
        // 0: Random Mix placeholder (cycles 1..5)
        Array.Empty<string[]>(),
        // 1: Gorilla Tag & Movement
        new[]
        {
            new[]
            {
                "Hey bro, can you Lucio run up the big wall in Forest yet?",
                "Almost! I keep pushing too far out instead of down and back.",
                "Yeah, keep your hands tight in a circle rhythm and look at the next edge!",
                "Oh nice, I'm going to try pointing straight up toward the branch line next!"
            },
            new[]
            {
                "What's your favorite map to mess around in?",
                "Forest for sure, because the stump and giant tree are legend!",
                "True, though Mountains slides are super fast when you go in a big loop.",
                "Fair point! Nothing beats tagging lava monkes in a triangle ambush around stump."
            },
            new[]
            {
                "Watch out, did you hear that creepy PBBV ghost story?",
                "Haha yeah, people always freak out over the community creepypastas!",
                "It's wild how big the legend got, even though it's just fun stories.",
                "Right? Anyway I'm focused on getting free shiny rocks every single day!"
            }
        },
        // 2: Comedy & Friendly Roasts
        new[]
        {
            new[]
            {
                "Bro, why did you fall off the stump before the round even started?",
                "Excuse me, I was doing a tactical vertical triangle drop!",
                "Uh-huh, you looked like a square brick tumbling down the ramp.",
                "Okay that was funny, I love a good friendly roast!"
            },
            new[]
            {
                "Quick joke: why did the monke bring a ladder to Forest?",
                "I don't know, to reach a tiny box of bananas?",
                "Because he wanted to climb to the high branches like a star!",
                "Haha, that's actually pretty awesome, I'll give you that one."
            },
            new[]
            {
                "Do you think my jukes are getting faster?",
                "Oh yeah, huge improvement! Yesterday you ran in a literal circle straight into the lava monke.",
                "Hey! That was a figure eight infinity juke!",
                "Sure buddy, a giant spinning infinity juke right into being tagged!"
            }
        },
        // 3: Space, Science & Facts
        new[]
        {
            new[]
            {
                "Fun fact: a single day on Venus is longer than a whole year on Venus.",
                "Wait what? A planet spinning slower than its entire orbit circle?",
                "Yeah! And octopuses have three hearts and blue blood too.",
                "Whoa, space and ocean facts are seriously awesome!"
            },
            new[]
            {
                "Which planet is the biggest one in our solar system?",
                "Easy, Jupiter is massive! It's way bigger than Earth.",
                "And Mars is the red planet right next door.",
                "Imagine how bright a star like the Sun would look from Mercury!"
            },
            new[]
            {
                "Did you know honey never spoils, even after thousands of years?",
                "No way! Does it stay sweet forever like an infinity snack?",
                "Yep, and sharks existed on Earth before trees did.",
                "My mind is blown, that's pure legend trivia."
            }
        },
        // 4: Gaming & Debates
        new[]
        {
            new[]
            {
                "Serious debate: Minecraft blocks or Gorilla Tag branching?",
                "Gorilla Tag for movement, Minecraft for building a giant square base!",
                "True! Fortnite has awesome emotes too though.",
                "Love all three, honestly gaming right now is top tier!"
            },
            new[]
            {
                "Pineapple on pizza: yes or no?",
                "Oh no, don't start this debate! I love it, sweet and savory.",
                "Bold take! I'm more of a giant pepperoni box kind of monke.",
                "Haha fair enough, we can split a huge pizza in a circle!"
            },
            new[]
            {
                "If you could fly like a star or climb any wall forever, which one?",
                "Flight all day! Imagine pointing forward like an arrow past everyone.",
                "Wall climbing is super cool though, zero chance anyone tags you!",
                "Okay, combo deal: fly to the peak of the mountain and wave!"
            }
        },
        // 5: Shapes Show-and-Tell (explicitly showcases every 3D hand shape!)
        new[]
        {
            new[]
            {
                "Watch this, I'm drawing a big heart right in front of me!",
                "Oh nice! Now look at my crisp triangle peak!",
                "Wait till you see this spinning star shine bright!",
                "Beat my smooth infinity wave loop!"
            },
            new[]
            {
                "Look here, I can trace a clean circle like a round planet!",
                "Sick! Check out my giant square box frame!",
                "Follow this arrow pointing straight over there!",
                "And watch it go massive big and tiny small!"
            }
        }
    };

    public static void Reset()
    {
        lock (gate)
        {
            groups.Clear();
            partnerMap.Clear();
            slotToGroup.Clear();
            lastSignature = "";
        }
        MicPipeline.StopAllSlotTts();
    }

    public static int GetPartnerSlot(int mySlot)
    {
        lock (gate)
            return partnerMap.TryGetValue(mySlot, out int p) ? p : -1;
    }

    public static int GetCurrentSpeakerForGroup(int mySlot)
    {
        lock (gate)
            return slotToGroup.TryGetValue(mySlot, out var g) ? g.LastSpeakerSlot : -1;
    }

    /// <summary>Deterministic helper for selftests to generate a topic line and its detected hand shape.</summary>
    public static string GenerateLineForTest(int topic, int turnIndex, out int detectedShape)
    {
        int t = topic == 0 ? 1 : Math.Clamp(topic, 1, TopicScripts.Length - 1);
        var threads = TopicScripts[t];
        var lines = threads[0];
        string line = lines[Math.Abs(turnIndex) % lines.Length];
        detectedShape = AiBotBrain.DetectShapeFromText(line);
        return line;
    }

    public static void Tick(BotState state, IReadOnlyList<int> activeConvoSlots, double now)
    {
        if (state == null || activeConvoSlots == null || activeConvoSlots.Count == 0)
        {
            if (lastSignature.Length > 0) Reset();
            return;
        }

        var sortedSlots = activeConvoSlots.Distinct().OrderBy(x => x).ToList();
        int convoMode = Math.Clamp(state.aiConvoMode, 0, 2);
        int convoTopic = Math.Clamp(state.aiConvoTopic, 0, TopicScripts.Length - 1);

        var sigSb = new StringBuilder();
        sigSb.Append(convoMode).Append('|').Append(string.Join(",", sortedSlots)).Append('|');
        if (convoMode == 2 && state.slotOverrides != null)
        {
            for (int i = 0; i < sortedSlots.Count; i++)
            {
                int s = sortedSlots[i];
                int p = (s >= 0 && s < state.slotOverrides.Length && state.slotOverrides[s] != null)
                    ? state.slotOverrides[s].aiPartnerSlot
                    : -1;
                sigSb.Append(s).Append(':').Append(p).Append(';');
            }
        }
        string sig = sigSb.ToString();

        List<ConvoGroup> readyGroups = null;
        if (MicPipeline.AnySlotTtsPlaying || AiBotBrain.IsSpeaking)
            return;

        lock (gate)
        {
            if (!string.Equals(sig, lastSignature, StringComparison.Ordinal))
            {
                RebuildGroupsLocked(sortedSlots, state, convoMode, convoTopic, now);
                lastSignature = sig;
            }

            if (now < globalNextSpeakAt || groups.Count == 0)
                return;

            for (int offset = 0; offset < groups.Count; offset++)
            {
                int idx = (globalRoundRobinGroup + offset) % groups.Count;
                var g = groups[idx];
                if (g.Members.Length == 0 || g.IsGenerating) continue;
                int speaker = g.LastSpeakerSlot;
                if (speaker >= 0 && MicPipeline.IsSlotTtsPlaying(speaker))
                    continue;
                if (now < g.NextTurnAt) continue;

                g.IsGenerating = true;
                globalRoundRobinGroup = (idx + 1) % groups.Count;
                globalNextSpeakAt = now + 1.2;
                readyGroups = new List<ConvoGroup>(1) { g };
                break;
            }
        }

        if (readyGroups == null) return;
        float vol = Math.Clamp(AiBotBrain.Config.TtsVolume, 0f, 2.5f);
        int baseRate = AiBotBrain.Config.SpeechRate;

        for (int i = 0; i < readyGroups.Count; i++)
        {
            var g = readyGroups[i];
            int speakerSlot = g.Members[g.CurrentSpeakerPos % g.Members.Length];
            int partnerSlot = g.Members.Length > 1
                ? g.Members[(g.CurrentSpeakerPos + 1) % g.Members.Length]
                : -1;

            int effectiveTopic = convoTopic == 0
                ? (g.ActiveTopic >= 1 && g.ActiveTopic < TopicScripts.Length ? g.ActiveTopic : 1)
                : convoTopic;
            var threads = TopicScripts[effectiveTopic];
            int tIdx = g.ThreadIdx % threads.Length;
            var script = threads[tIdx];
            string line = script[g.TurnIndex % script.Length];

            int nextSpeakerPos = (g.CurrentSpeakerPos + 1) % g.Members.Length;
            int nextTurn = g.TurnIndex + 1;
            int nextThread = g.ThreadIdx;
            int nextTopic = g.ActiveTopic;
            if (nextTurn >= script.Length)
            {
                nextTurn = 0;
                nextThread++;
                if (convoTopic == 0)
                    nextTopic = (nextTopic % (TopicScripts.Length - 1)) + 1;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    float[] pcm = AiBotBrain.SynthesizeBotVoiceTts24k(speakerSlot, line, baseRate, out string voiceName);
                    if (pcm != null && pcm.Length > 0)
                    {
                        AiBotBrain.RecordSlotSpeakingText(speakerSlot, line);
                        int shape = AiBotBrain.GetEffectiveSpeakingShape(speakerSlot, state.aiHandShapeMode);
                        MicPipeline.PlaySlotTts(speakerSlot, pcm, vol);
                        string pLabel = partnerSlot >= 0 ? $"Bot {partnerSlot}" : "Group";
                        AiBotBrain.AppendConversationTranscript($"Bot {speakerSlot}", pLabel, line);
                        Log.Write($"[ai-convo] Bot {speakerSlot} -> {pLabel} ({voiceName}, {AiBotBrain.ShapeName(shape)}): \"{line}\"");
                    }
                }
                catch (Exception ex)
                {
                    Log.Write($"[ai-convo] error: {ex.Message}");
                }
                finally
                {
                    lock (gate)
                    {
                        g.LastSpeakerSlot = speakerSlot;
                        g.CurrentSpeakerPos = nextSpeakerPos;
                        g.TurnIndex = nextTurn;
                        g.ThreadIdx = nextThread;
                        g.ActiveTopic = nextTopic;
                        g.NextTurnAt = Clock.Now + 1.1;
                        globalNextSpeakAt = Clock.Now + 0.65;
                        g.IsGenerating = false;
                    }
                }
            });
        }
    }

    private static void RebuildGroupsLocked(List<int> sortedSlots, BotState state, int convoMode, int convoTopic, double now)
    {
        groups.Clear();
        partnerMap.Clear();
        slotToGroup.Clear();

        void AddGroup(int[] members, int idx)
        {
            if (members == null || members.Length == 0) return;
            var g = new ConvoGroup
            {
                Key = string.Join("-", members),
                Members = members,
                CurrentSpeakerPos = 0,
                TurnIndex = 0,
                ThreadIdx = idx,
                ActiveTopic = convoTopic == 0 ? ((idx % (TopicScripts.Length - 1)) + 1) : convoTopic,
                NextTurnAt = now + 0.4 + idx * 0.35,
                LastSpeakerSlot = -1
            };
            groups.Add(g);
            for (int i = 0; i < members.Length; i++)
            {
                slotToGroup[members[i]] = g;
                if (members.Length >= 2)
                    partnerMap[members[i]] = members[(i + 1) % members.Length];
            }
        }

        if (convoMode == 1) // Group Circle
        {
            AddGroup(sortedSlots.ToArray(), 0);
            return;
        }

        var assigned = new HashSet<int>();
        if (convoMode == 2 && state.slotOverrides != null) // Custom Partner
        {
            for (int i = 0; i < sortedSlots.Count; i++)
            {
                int a = sortedSlots[i];
                if (assigned.Contains(a)) continue;
                int wanted = (a >= 0 && a < state.slotOverrides.Length && state.slotOverrides[a] != null)
                    ? state.slotOverrides[a].aiPartnerSlot
                    : -1;
                if (wanted >= 0 && wanted != a && sortedSlots.Contains(wanted) && !assigned.Contains(wanted))
                {
                    assigned.Add(a);
                    assigned.Add(wanted);
                    AddGroup(new[] { a, wanted }, groups.Count);
                }
            }
        }

        // Pair remaining slots cleanly (Auto Pairs fallback)
        var remaining = sortedSlots.Where(x => !assigned.Contains(x)).ToList();
        int r = 0;
        while (r < remaining.Count)
        {
            int left = remaining.Count - r;
            if (left == 3)
            {
                AddGroup(new[] { remaining[r], remaining[r + 1], remaining[r + 2] }, groups.Count);
                break;
            }
            if (left >= 2)
            {
                AddGroup(new[] { remaining[r], remaining[r + 1] }, groups.Count);
                r += 2;
            }
            else
            {
                AddGroup(new[] { remaining[r] }, groups.Count);
                r++;
            }
        }
    }
}
