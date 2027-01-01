using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Concentus.Enums;
using Concentus.Structs;
using Fmod5Sharp;
using Fmod5Sharp.FmodTypes;
using NVorbis;

namespace BotEngine;

public sealed class FortniteEmoteDef
{
    public int Index { get; init; }
    public string Category { get; init; }
    public string Title { get; init; }
    public string AnimationName { get; init; }
    public string SoundName { get; init; }
    public string IntroSoundName { get; init; }
    public bool Loop { get; init; }
    public string BundleKey { get; init; } = "fn";
    public string AudioBundleKey { get; init; }
    public string DisplayName => $"[{Category}] {ToTitleCase(Title)}";

    private static string ToTitleCase(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        bool start = true;
        foreach (char c in s.ToLowerInvariant())
        {
            sb.Append(start ? char.ToUpperInvariant(c) : c);
            start = c == ' ' || c == '&';
        }
        return sb.ToString();
    }
}

public struct EmoteFrame
{
    public V3 BodyOffset;
    public Q4 BodyRot;
    public Q4 HeadRot;
    public V3 LHandPos;
    public Q4 LHandRot;
    public V3 RHandPos;
    public Q4 RHandRot;
    public bool HasLegData;
    public V3 LegHipsOffset;
    public V3 LFootLocal;
    public V3 RFootLocal;
    public float LFootPitchDeg;
    public float RFootPitchDeg;
    public float LegHipRollDeg;
    public float LegHipYawDeg;
}

public sealed class BakedEmoteClip
{
    public string Name { get; init; }
    public float Duration { get; init; }
    public float SampleRate { get; init; }
    public bool Loop { get; init; }
    public bool HasFullBodyRotation { get; init; }
    public bool IsConcertEvent { get; init; }
    public bool UsesRawConcertHands { get; init; }
    public EmoteFrame[] Frames { get; init; }

    public EmoteFrame Sample(double elapsedSeconds, bool loop)
    {
        if (Frames == null || Frames.Length == 0)
            return DefaultFrame();
        if (Frames.Length == 1 || Duration <= 0.001f)
            return Frames[0];

        double t = Math.Max(0.0, elapsedSeconds);
        if (loop)
            t %= Duration;
        else if (t >= Duration)
            return Frames[Frames.Length - 1];

        double fIdx = t * SampleRate;
        int i0 = Math.Clamp((int)Math.Floor(fIdx), 0, Frames.Length - 1);
        int i1 = loop ? (i0 + 1) % Frames.Length : Math.Min(i0 + 1, Frames.Length - 1);
        float frac = (float)(fIdx - i0);
        if (frac <= 0.0001f || i0 == i1) return Frames[i0];

        EmoteFrame a = Frames[i0];
        EmoteFrame b = Frames[i1];
        return new EmoteFrame
        {
            BodyOffset = RigMath.Lerp(a.BodyOffset, b.BodyOffset, frac),
            BodyRot = RigMath.Slerp(a.BodyRot, b.BodyRot, frac),
            HeadRot = RigMath.Slerp(a.HeadRot, b.HeadRot, frac),
            LHandPos = RigMath.Lerp(a.LHandPos, b.LHandPos, frac),
            LHandRot = RigMath.Slerp(a.LHandRot, b.LHandRot, frac),
            RHandPos = RigMath.Lerp(a.RHandPos, b.RHandPos, frac),
            RHandRot = RigMath.Slerp(a.RHandRot, b.RHandRot, frac),
            HasLegData = a.HasLegData && b.HasLegData,
            LegHipsOffset = RigMath.Lerp(a.LegHipsOffset, b.LegHipsOffset, frac),
            LFootLocal = RigMath.Lerp(a.LFootLocal, b.LFootLocal, frac),
            RFootLocal = RigMath.Lerp(a.RFootLocal, b.RFootLocal, frac),
            LFootPitchDeg = a.LFootPitchDeg + (b.LFootPitchDeg - a.LFootPitchDeg) * frac,
            RFootPitchDeg = a.RFootPitchDeg + (b.RFootPitchDeg - a.RFootPitchDeg) * frac,
            LegHipRollDeg = a.LegHipRollDeg + (b.LegHipRollDeg - a.LegHipRollDeg) * frac,
            LegHipYawDeg = a.LegHipYawDeg + (b.LegHipYawDeg - a.LegHipYawDeg) * frac
        };
    }

    private static EmoteFrame DefaultFrame() => new()
    {
        BodyOffset = new V3(0, 0, 0),
        BodyRot = RigMath.Identity,
        HeadRot = RigMath.Identity,
        LHandPos = new V3(-0.18f, 0.9f, 0.15f),
        LHandRot = RigMath.Identity,
        RHandPos = new V3(0.18f, 0.9f, 0.15f),
        RHandRot = RigMath.Identity
    };
}

public static class FortniteEmoteCatalog
{
    public const int BaseFnCount = 57;
    private static readonly List<FortniteEmoteDef> baseList = BuildCatalog();
    private static volatile FortniteEmoteDef[] snapshot = baseList.ToArray();
    private static readonly object catalogGate = new();

    public static IReadOnlyList<FortniteEmoteDef> All => snapshot;

    internal static void SetAtlasEmotes(List<FortniteEmoteDef> atlasDefs) =>
        SetExtraEmotes(atlasDefs, null);

    internal static void SetExtraEmotes(List<FortniteEmoteDef> atlasDefs, List<FortniteEmoteDef> zlothDefs, List<FortniteEmoteDef> extraDefs = null)
    {
        lock (catalogGate)
        {
            int atlasCount = atlasDefs?.Count ?? 0;
            int zlothCount = zlothDefs?.Count ?? 0;
            int extraCount = extraDefs?.Count ?? 0;
            if (atlasCount == 0 && zlothCount == 0 && extraCount == 0)
            {
                snapshot = baseList.ToArray();
                return;
            }

            var combined = new FortniteEmoteDef[baseList.Count + atlasCount + zlothCount + extraCount];
            baseList.CopyTo(combined, 0);
            int cur = baseList.Count;
            if (atlasDefs != null)
            {
                for (int i = 0; i < atlasDefs.Count; i++)
                {
                    var d = atlasDefs[i];
                    combined[cur++] = new FortniteEmoteDef
                    {
                        Index = cur - 1,
                        Category = d.Category,
                        Title = d.Title,
                        AnimationName = d.AnimationName,
                        SoundName = d.SoundName,
                        IntroSoundName = d.IntroSoundName,
                        Loop = d.Loop,
                        BundleKey = "atlas",
                        AudioBundleKey = d.AudioBundleKey
                    };
                }
            }
            if (zlothDefs != null)
            {
                for (int i = 0; i < zlothDefs.Count; i++)
                {
                    var d = zlothDefs[i];
                    combined[cur++] = new FortniteEmoteDef
                    {
                        Index = cur - 1,
                        Category = d.Category,
                        Title = d.Title,
                        AnimationName = d.AnimationName,
                        SoundName = d.SoundName,
                        IntroSoundName = d.IntroSoundName,
                        Loop = d.Loop,
                        BundleKey = "zloth",
                        AudioBundleKey = d.AudioBundleKey
                    };
                }
            }
            if (extraDefs != null)
            {
                for (int i = 0; i < extraDefs.Count; i++)
                {
                    var d = extraDefs[i];
                    combined[cur++] = new FortniteEmoteDef
                    {
                        Index = cur - 1,
                        Category = d.Category,
                        Title = d.Title,
                        AnimationName = d.AnimationName,
                        SoundName = d.SoundName,
                        IntroSoundName = d.IntroSoundName,
                        Loop = d.Loop,
                        BundleKey = d.BundleKey,
                        AudioBundleKey = d.AudioBundleKey
                    };
                }
            }
            snapshot = combined;
        }
    }

    internal static string FormatAtlasTitle(string animName)
    {
        string s = (animName ?? "").Trim();
        if (s.StartsWith("Emote_", StringComparison.OrdinalIgnoreCase))
            s = s.Substring(6);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s*\(\s*Player\s*\d+\s*\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?:^|[\s_\-])Loop$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"Loop$", "");
        s = s.Replace('_', ' ').Replace('-', ' ');
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=[a-z0-9])(?=[A-Z])", " ");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        return string.IsNullOrEmpty(s) ? (animName ?? "EMOTE").ToUpperInvariant() : s.ToUpperInvariant();
    }

    private static List<FortniteEmoteDef> BuildCatalog()
    {
        var list = new List<FortniteEmoteDef>(57);
        int idx = 0;
        void E(string cat, string title, string anim, string sound, bool loop = true) =>
            list.Add(new FortniteEmoteDef { Index = idx++, Category = cat, Title = title, AnimationName = anim, SoundName = sound, Loop = loop });

        // ORIGINAL 1
        E("ORIGINAL 1", "DANCE MOVES", "Dance Moves", "default", false);
        E("ORIGINAL 1", "TAKE THE L", "TakeTheL", "takethel", true);
        E("ORIGINAL 1", "REANIMATED", "Reanimated", "reanimated");
        E("ORIGINAL 1", "ELECTRO SHUFFLE", "ElectroShuffle", "electroshuffle");
        E("ORIGINAL 1", "ORANGE JUSTICE", "OrangeJustice", "oj");
        E("ORIGINAL 1", "RIDE THE PONY", "RideThePony", "ridethepony");
        E("ORIGINAL 1", "FRESH", "Emote_Fresh", "fresh");
        E("ORIGINAL 1", "ELECTRO SWING", "ElectroSwing", "swing");

        // ORIGINAL 2
        E("ORIGINAL 2", "FLOSS", "Emote_FlossDance_CMM", "floss", true);
        E("ORIGINAL 2", "DISCO FEVER", "DiscoFever", "discofever", true);
        E("ORIGINAL 2", "BOOGIE DOWN", "BoogieDownLoop", "boogiedown", true);
        E("ORIGINAL 2", "THE ROBOT", "Emote_RobotDance", "therobot");
        E("ORIGINAL 2", "BEST MATES", "BestMates", "bestmates", true);

        // NEW
        E("NEW", "PAWS & CLAWS", "Paws&Claws", "pawsclaws");
        E("NEW", "GET GRIDDY", "Get Griddy", "Emote_Griddles_Music_Loop_01");
        E("NEW", "PULL UP", "Pull Up", "Gas_Station_Loop");
        E("NEW", "POPULAR VIBE", "Popular Vibe", "Emote_SpeedDial_Loop");
        E("NEW", "LUCID DREAMS", "Lucid DreamsLoop", "Emote_KelpLinen_Music_Loop");
        E("NEW", "EMPTY OUT YOUR POCKETS", "Empty Out Your PocketsLoop", "eoyp");
        E("NEW", "WHAT YOU WANT", "WhatYouWant", "whatyouwant");
        E("NEW", "THE RENEGADE", "The Renegade", "Emote_Just_Home_Music_Loop");

        // COMMISSIONS 1
        E("COMMISSIONS 1", "JABBA SWITCHWAY", "Jabba Switchway Loop", "Emote_January_Bop_Loop");
        E("COMMISSIONS 1", "INFINITE DAB", "InfinidabLoop", "infinitedab");
        E("COMMISSIONS 1", "CELEBRATE ME", "Celebrate Me", "IP_Emote_Cottontail_Loop");
        E("COMMISSIONS 1", "BILLY BOUNCE", "BillyBounce", "billybounce");
        E("COMMISSIONS 1", "WINDMILL FLOSS", "WindmillFloss", "whirlfloss");
        E("COMMISSIONS 1", "HYPE", "Hype", "hype");
        E("COMMISSIONS 1", "ENTRANCED", "Entranced", "entranced");
        E("COMMISSIONS 1", "LAUGH IT UP", "LaughItUp", "Emote_Laugh_01", false);

        // COMMISSIONS 2
        E("COMMISSIONS 2", "SNOOP WALK", "SnoopWalk", "snoopwalk");
        E("COMMISSIONS 2", "SCENARIO", "Scenario", "scenario");
        E("COMMISSIONS 2", "NIGHT OUT", "Night Out", "nightout");
        E("COMMISSIONS 2", "POINT AND STRUT", "pointandstrut", "pointandstrut");
        E("COMMISSIONS 2", "MOONGAZER", "moongazer", "moongazer");
        E("COMMISSIONS 2", "ROLLIE", "Rollie", "Emote_Twist_Daytona_Music_Loop_01");
        E("COMMISSIONS 2", "HEEL CLICK BREAKDOWN", "HEEL", "heelclickbreakdown");
        E("COMMISSIONS 2", "SWITCHSTEP", "SwitchStep", "switchstep");

        // COMMISSIONS 3
        E("COMMISSIONS 3", "FREESTYLIN'", "Freestylin'", "freestylin");
        E("COMMISSIONS 3", "GO MUFASA", "Go Mufasa", "Emote_Sandwich_Bop_Loop");
        E("COMMISSIONS 3", "JUBI SLIDE", "jubislide", "Emote_GoodbyeUpbeat_Loop");
        E("COMMISSIONS 3", "RUNNING MAN", "RunningMan", "Athena_Emote_Music_RunningMan");
        E("COMMISSIONS 3", "ZANY", "Zany", "zany");
        E("COMMISSIONS 3", "PUMPERNICKEL", "pumpernickel2", "Athena_Emotes_Music_PumpDance");
        E("COMMISSIONS 3", "PONY UP", "RideThePony", "ponyup");
        E("COMMISSIONS 3", "HULA", "HULA", "emote_hula_01");

        // COMMISSIONS 4
        E("COMMISSIONS 4", "NEVER GONNA'", "Never Gonna Loop", "Emote_NeverGonna_Loop_01", true);
        E("COMMISSIONS 4", "SAY SO", "Say So", "Emote_HotPink_Loop_258");
        E("COMMISSIONS 4", "TAKE IT SLOW", "Takeitslow", "takeitslow");
        E("COMMISSIONS 4", "MACARENA", "Macarena", "Emote_Macaroon_Music_Loop_01");
        E("COMMISSIONS 4", "CUPID'S ARROW", "cupid", "cupid");
        E("COMMISSIONS 4", "GANGNAM STYLE", "gangnam", "gangnam");
        E("COMMISSIONS 4", "REAL SLIM SHADY", "realslimshady", "slim");
        E("COMMISSIONS 4", "PARTY HIPS", "partyhips", "partyhips");

        // COMMISSIONS 5
        E("COMMISSIONS 5", "OUT WEST", "outwest", "outwest");
        E("COMMISSIONS 5", "MY WORLD", "myworld", "Myworld");
        E("COMMISSIONS 5", "JAKE BUG DANCE", "Jake", "jake");
        E("COMMISSIONS 5", "MIKU MIKU BEAM", "miku", "miku");

        return list;
    }

    public static string BuildMenuCatalogJson()
    {
        FortniteEmoteLibrary.EnsureLoaded(out _);
        var all = All;
        var eIdx = new int[all.Count];
        var eCat = new string[all.Count];
        var eName = new string[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            eIdx[i] = all[i].Index;
            eCat[i] = all[i].Category ?? "EMOTES";
            eName[i] = all[i].Title ?? $"Emote #{all[i].Index}";
        }
        return System.Text.Json.JsonSerializer.Serialize(new { t = "emotes", eIdx, eCat, eName });
    }
}

public static class FortniteEmoteLibrary
{
    private sealed class SkelNode
    {
        public int ParentId;
        public int AxesId;
        public string Name;
        public V3 BindPos;
        public Q4 BindRot;
        public V3 BindScale;
    }

    private sealed class BoneAxes
    {
        public Q4 PreQ;
        public Q4 PostQ;
        public V3 Sgn;
        public V3 Min;
        public V3 Max;
    }

    private sealed class AvatarModel
    {
        public SkelNode[] Nodes;
        public BoneAxes[] Axes;
        public int[] HumanBoneIndex; // 25 Unity HumanBones -> Nodes index (-1 if missing)
        public float HumanScale;
        public int Spine2NodeIndex;
        public int LeftHandNodeIndex;
        public int RightHandNodeIndex;
        public int HeadNodeIndex;
        public int HipsNodeIndex;
        public int LeftFootNodeIndex;
        public int RightFootNodeIndex;
        public float StartHipsY;
        public Q4 Spine2RestRot;
    }

    private sealed class StreamedKeyframe
    {
        public float Time;
        public List<(uint CurveIndex, float C0, float C1, float C2, float C3)> Curves = new();
    }

    private sealed class AudioClipMeta
    {
        public string Name;
        public ulong Offset;
        public ulong Size;
    }

    private sealed class BundleContext
    {
        public AssetsManager Mgr;
        public AssetsFileInstance AssetsFile;
        public AvatarModel Avatar;
        public byte[] ResourceBytes;
        public readonly Dictionary<string, AssetFileInfo> AnimClips = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, AudioClipMeta> AudioClips = new(StringComparer.OrdinalIgnoreCase);

        public void Dispose()
        {
            try { Mgr?.UnloadAll(); } catch { }
            Mgr = null;
            AssetsFile = null;
            Avatar = null;
            ResourceBytes = null;
            AnimClips.Clear();
            AudioClips.Clear();
        }
    }

    private static readonly object gate = new();
    private static string customBundlePath;
    private static bool loaded;
    private static string loadError;

    private static BundleContext fnBundle;
    private static BundleContext atlasBundle;
    private static BundleContext zlothBundle;
    public static int FnEmoteCount => FortniteEmoteCatalog.BaseFnCount;
    public static int AtlasEmoteCount { get; private set; }
    public static int ZlothEmoteCount { get; private set; }
    public static int ExtraEmbeddedEmoteCount { get; private set; }

    private static readonly Dictionary<string, string> ZlothIntroAudioMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["freeflow"] = "freeflowintro",
        ["shout"] = "shoutintro",
        ["feelit"] = "feelitintro",
        ["byebyebye"] = "byebyebyeintro",
        ["rebellious"] = "rebelliousintro",
        ["moongazer"] = "moongazerintro",
        ["lushlife"] = "lushlifeintro"
    };

    private static readonly HashSet<string> ZlothSkipAnims = new(StringComparer.OrdinalIgnoreCase)
    {
        "idle", "tpose", "default", "bindpose", "newstate",
        "shoutintro", "freeflowintro", "feelitintro", "byebyebyeintro", "rebelliousintro", "moongazerintro",
        "cryformeintro", "dancetherapyintro", "havanaintro", "swolecatintro", "youreawinnerstart"
    };

    private static readonly Dictionary<string, string> ZlothAudioAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["carshearerdance"] = "carshearer",
        ["cryformeintro"] = "cryforme",
        ["dancetherapyintro"] = "dancetherapy",
        ["daoankhadance"] = "ankha",
        ["daobichov2"] = "bicho",
        ["daobrooklinbloodpop"] = "brooklynbloodpop",
        ["daohamood"] = "hamood",
        ["daydream1"] = "daydream",
        ["dihdihdihhoppin"] = "hoppingdih",
        ["emoteinternetyamerosmooth"] = "internetyamero",
        ["internetyamerosmooth"] = "internetyamero",
        ["evesdancemotionbpsenorita"] = "senorita",
        ["evesdancemotionegotistic"] = "egotistic",
        ["evesdancemotionrockabye1"] = "rockabye",
        ["evesdancemotiontemperature"] = "temperature",
        ["gozalopart1"] = "gozalo",
        ["gozalopart2"] = "gozalo",
        ["havanaintro"] = "havana",
        ["jeffreyepsteindancingmeme"] = "epstein",
        ["lipsaremovin"] = "lipsaremoving",
        ["onthefloorbyevendora"] = "onthefloor",
        ["overthetopdance"] = "overthetop",
        ["pubgtocatoca"] = "tocatoca",
        ["sadcatdancebyparadox237"] = "sadcatdance",
        ["sadcatdanceloopbyparadox237"] = "sadcatdance",
        ["sardefaultdance"] = "sar",
        ["sevenrings"] = "7rings",
        ["shoutbreakout"] = "shout",
        ["smughatkid"] = "smugdance",
        ["spookyscaryskeleton"] = "spookyscaryskeletons",
        ["squashstretch"] = "squashandstretch",
        ["swolecatintro"] = "swolecat",
        ["toothlessdance"] = "phonklessdance",
        ["worm"] = "theworm",
        ["youreawinnerstart"] = "youreawinner"
    };

    private static readonly Dictionary<string, (string BundleKey, string SoundName)> ZlothCrossBundleAudioOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jeffreyepsteindancingmeme"] = ("atlas", "jeffreyepstein"),
        ["socialcredit"] = ("atlas", "socialcredit")
    };

    private static BundleContext ResolveBundle(string bundleKey) => bundleKey switch
    {
        "atlas" => atlasBundle,
        "zloth" => zlothBundle,
        _ => fnBundle
    };

    private static readonly Dictionary<int, BakedEmoteClip> bakedCache = new();
    private static readonly HashSet<int> bakingInFlight = new();
    private static readonly Dictionary<string, float[]> audioCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> AtlasAudioAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["waittheydonloveyou"] = "waittheydontloveyou",
        ["mrtakeyabtch"] = "takeyabitch",
        ["boomboomboomboomvegaboys"] = "boomboomboomboom",
        ["jeffreydance"] = "jeffreyepstein",
        ["caramelldansendancev2"] = "caramelldansenv2",
        ["themacarena"] = "macarena",
        ["therenegade"] = "renegade",
        ["vegtablejuice"] = "vegetablejuice",
        ["chickenwingit"] = "chickenwing",
        ["getgriddy"] = "griddy",
        ["yournextopponentisyou"] = "yournextopponent",
        ["phao2phuthonkaizremix"] = "phao2phuthon",
        ["pawsclaws"] = "pawsandclaws",
        ["therobot"] = "robot"
    };

    public static void SetBundlePath(string path)
    {
        lock (gate)
        {
            customBundlePath = path;
            loaded = false;
            loadError = null;
            bakedCache.Clear();
            audioCache.Clear();
            fnBundle?.Dispose();
            fnBundle = null;
            atlasBundle?.Dispose();
            atlasBundle = null;
            AtlasEmoteCount = 0;
            zlothBundle?.Dispose();
            zlothBundle = null;
            ZlothEmoteCount = 0;
            FortniteEmoteCatalog.SetExtraEmotes(null, null);
        }
    }

    public static string FindBundlePath()
    {
        if (!string.IsNullOrEmpty(customBundlePath) && File.Exists(customBundlePath))
            return customBundlePath;

        return EmbeddedAssets.FindBundledFile("fn", includeEmoteWheelFallback: true);
    }

    public static string FindAtlasBundlePath() =>
        EmbeddedAssets.FindBundledFile("atlasemotes");

    public static string FindZlothBundlePath() =>
        EmbeddedAssets.FindBundledFile("colossalemotes");

    private static BundleContext LoadBundleContext(string path, string label)
    {
        var mgr = new AssetsManager();
        var bunInst = mgr.LoadBundleFile(path, unpackIfPacked: true);

        byte[] resBytes = null;
        int mainIdx = 0;
        var dirs = bunInst.file.BlockAndDirInfo.DirectoryInfos;
        for (int i = 0; i < dirs.Count; i++)
        {
            var d = dirs[i];
            if (d.Name.EndsWith(".resource", StringComparison.OrdinalIgnoreCase))
            {
                var reader = bunInst.file.DataReader;
                reader.Position = d.Offset;
                resBytes = reader.ReadBytes((int)d.DecompressedSize);
            }
            else if (!d.Name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase))
            {
                mainIdx = i;
            }
        }

        var aFile = mgr.LoadAssetsFileFromBundle(bunInst, mainIdx, false);
        var af = aFile.file;

        AvatarModel av = null;
        foreach (var info in af.GetAssetsOfType(AssetClassID.Avatar))
        {
            av = ParseAvatar(mgr.GetBaseField(aFile, info));
            break;
        }
        if (av == null)
            throw new Exception($"KyleRobotAvatar missing from '{label}' bundle.");

        var ctx = new BundleContext
        {
            Mgr = mgr,
            AssetsFile = aFile,
            Avatar = av,
            ResourceBytes = resBytes
        };

        foreach (var info in af.GetAssetsOfType(AssetClassID.AnimationClip))
        {
            var bf = mgr.GetBaseField(aFile, info);
            string name = bf["m_Name"].AsString;
            if (!string.IsNullOrEmpty(name))
                ctx.AnimClips[name] = info;
        }

        foreach (var info in af.GetAssetsOfType(AssetClassID.AudioClip))
        {
            var bf = mgr.GetBaseField(aFile, info);
            string name = bf["m_Name"].AsString;
            var res = bf["m_Resource"];
            if (!string.IsNullOrEmpty(name))
            {
                ctx.AudioClips[name] = new AudioClipMeta
                {
                    Name = name,
                    Offset = res["m_Offset"].AsULong,
                    Size = res["m_Size"].AsULong
                };
            }
        }

        return ctx;
    }

    private static string NormEmoteKey(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\(\s*Player\s*\d+\s*\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\bLoop\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"Loop$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (s.StartsWith("Emote_", StringComparison.OrdinalIgnoreCase))
            s = s.Substring(6);
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    public static bool EnsureLoaded(out string error)
    {
        lock (gate)
        {
            if (loaded) { error = null; return true; }
            if (loadError != null) { error = loadError; return false; }

            string path = FindBundlePath();
            if (path == null)
            {
                loadError = "Fortnite Emotes bundle 'fn' not found next to BotEngine.exe.";
                error = loadError;
                return false;
            }

            try
            {
                fnBundle = LoadBundleContext(path, "fn");

                List<FortniteEmoteDef> atlasDefs = null;
                string atlasPath = FindAtlasBundlePath();
                if (atlasPath != null)
                {
                    try
                    {
                        atlasBundle = LoadBundleContext(atlasPath, "atlasemotes");

                        var normAudio = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string audioName in atlasBundle.AudioClips.Keys)
                        {
                            string nk = NormEmoteKey(audioName);
                            if (!string.IsNullOrEmpty(nk) && !normAudio.ContainsKey(nk))
                                normAudio[nk] = audioName;
                        }

                        var animNames = new List<string>(atlasBundle.AnimClips.Keys);
                        animNames.Sort(StringComparer.OrdinalIgnoreCase);

                        atlasDefs = new List<FortniteEmoteDef>(animNames.Count);
                        foreach (string animName in animNames)
                        {
                            string nk = NormEmoteKey(animName);
                            string soundName = null;
                            if (atlasBundle.AudioClips.ContainsKey(animName))
                            {
                                soundName = animName;
                            }
                            else if (!string.IsNullOrEmpty(nk) && normAudio.TryGetValue(nk, out var exactNorm))
                            {
                                soundName = exactNorm;
                            }
                            else if (!string.IsNullOrEmpty(nk) && AtlasAudioAliases.TryGetValue(nk, out var alias) &&
                                     atlasBundle.AudioClips.ContainsKey(alias))
                            {
                                soundName = alias;
                            }

                            atlasDefs.Add(new FortniteEmoteDef
                            {
                                Category = "ATLAS",
                                Title = FortniteEmoteCatalog.FormatAtlasTitle(animName),
                                AnimationName = animName,
                                SoundName = soundName,
                                Loop = true,
                                BundleKey = "atlas"
                            });
                        }

                        AtlasEmoteCount = atlasDefs.Count;
                    }
                    catch (Exception atlasEx)
                    {
                        atlasBundle?.Dispose();
                        atlasBundle = null;
                        AtlasEmoteCount = 0;
                        atlasDefs = null;
                        Log.Write($"[emote] warning: failed loading 'atlasemotes': {atlasEx.Message}");
                    }
                }
                else
                {
                    AtlasEmoteCount = 0;
                }

                // Load ZlothYDances 'colossalemotes' bundle & append only unique dances not already in fn/atlas
                List<FortniteEmoteDef> zlothDefs = null;
                string zlothPath = FindZlothBundlePath();
                if (zlothPath != null)
                {
                    try
                    {
                        zlothBundle = LoadBundleContext(zlothPath, "colossalemotes");

                        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var b in FortniteEmoteCatalog.All)
                        {
                            string k1 = NormEmoteKey(b.Title);
                            string k2 = NormEmoteKey(b.AnimationName);
                            if (!string.IsNullOrEmpty(k1)) seenKeys.Add(k1);
                            if (!string.IsNullOrEmpty(k2)) seenKeys.Add(k2);
                        }
                        if (atlasDefs != null)
                        {
                            foreach (var a in atlasDefs)
                            {
                                string k1 = NormEmoteKey(a.Title);
                                string k2 = NormEmoteKey(a.AnimationName);
                                if (!string.IsNullOrEmpty(k1)) seenKeys.Add(k1);
                                if (!string.IsNullOrEmpty(k2)) seenKeys.Add(k2);
                            }
                        }

                        var normAudio = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string audioName in zlothBundle.AudioClips.Keys)
                        {
                            string nk = NormEmoteKey(audioName);
                            if (!string.IsNullOrEmpty(nk) && !normAudio.ContainsKey(nk))
                                normAudio[nk] = audioName;
                        }

                        var zAnims = new List<string>(zlothBundle.AnimClips.Keys);
                        zAnims.Sort(StringComparer.OrdinalIgnoreCase);
                        zlothDefs = new List<FortniteEmoteDef>(zAnims.Count);
                        foreach (string animName in zAnims)
                        {
                            string nk = NormEmoteKey(animName);
                            if (string.IsNullOrEmpty(nk) || ZlothSkipAnims.Contains(nk) || ZlothSkipAnims.Contains(animName))
                                continue;
                            if (!seenKeys.Add(nk))
                                continue;

                            string audioBundleKey = "zloth";
                            string soundName = null;
                            if (zlothBundle.AudioClips.ContainsKey(animName))
                                soundName = animName;
                            else if (normAudio.TryGetValue(nk, out var exactNorm))
                                soundName = exactNorm;
                            else if (ZlothAudioAliases.TryGetValue(nk, out var zAlias) && normAudio.TryGetValue(NormEmoteKey(zAlias), out var aliasNorm))
                                soundName = aliasNorm;

                            string introName = null;
                            if (ZlothIntroAudioMap.TryGetValue(nk, out var mappedIntro) && normAudio.TryGetValue(NormEmoteKey(mappedIntro), out var foundIntro))
                                introName = foundIntro;

                            if (ZlothCrossBundleAudioOverrides.TryGetValue(nk, out var cross))
                            {
                                var crossCtx = ResolveBundle(cross.BundleKey);
                                if (crossCtx != null && crossCtx.AudioClips.ContainsKey(cross.SoundName))
                                {
                                    audioBundleKey = cross.BundleKey;
                                    soundName = cross.SoundName;
                                    introName = null;
                                }
                            }

                            zlothDefs.Add(new FortniteEmoteDef
                            {
                                Category = "ZLOTHY",
                                Title = FortniteEmoteCatalog.FormatAtlasTitle(animName),
                                AnimationName = animName,
                                SoundName = soundName,
                                IntroSoundName = introName,
                                Loop = true,
                                BundleKey = "zloth",
                                AudioBundleKey = audioBundleKey
                            });
                        }
                        ZlothEmoteCount = zlothDefs.Count;
                    }
                    catch (Exception zEx)
                    {
                        zlothBundle?.Dispose();
                        zlothBundle = null;
                        ZlothEmoteCount = 0;
                        zlothDefs = null;
                        Log.Write($"[emote] warning: failed loading 'colossalemotes': {zEx.Message}");
                    }
                }
                else
                {
                    ZlothEmoteCount = 0;
                }

                var seenAll = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var b in FortniteEmoteCatalog.All)
                {
                    string k1 = NormEmoteKey(b.Title);
                    string k2 = NormEmoteKey(b.AnimationName);
                    if (!string.IsNullOrEmpty(k1)) seenAll.Add(k1);
                    if (!string.IsNullOrEmpty(k2)) seenAll.Add(k2);
                }
                if (atlasDefs != null)
                {
                    foreach (var a in atlasDefs)
                    {
                        string k1 = NormEmoteKey(a.Title);
                        string k2 = NormEmoteKey(a.AnimationName);
                        if (!string.IsNullOrEmpty(k1)) seenAll.Add(k1);
                        if (!string.IsNullOrEmpty(k2)) seenAll.Add(k2);
                    }
                }
                if (zlothDefs != null)
                {
                    foreach (var z in zlothDefs)
                    {
                        string k1 = NormEmoteKey(z.Title);
                        string k2 = NormEmoteKey(z.AnimationName);
                        if (!string.IsNullOrEmpty(k1)) seenAll.Add(k1);
                        if (!string.IsNullOrEmpty(k2)) seenAll.Add(k2);
                    }
                }

                List<FortniteEmoteDef> extraDefs = null;
                foreach (var (title, animName, soundName, category, loop) in EmbeddedColossalEmotes)
                {
                    string nk = NormEmoteKey(animName);
                    if (string.IsNullOrEmpty(nk) || seenAll.Contains(nk))
                        continue;
                    if (!HasEmbeddedResource(EmbeddedEmotePrefix + animName + ".baked"))
                        continue;
                    extraDefs ??= new List<FortniteEmoteDef>();
                    extraDefs.Add(new FortniteEmoteDef
                    {
                        Category = category,
                        Title = title,
                        AnimationName = animName,
                        SoundName = HasEmbeddedAudioResource(soundName) ? soundName : null,
                        Loop = loop,
                        BundleKey = "colossal_embedded"
                    });
                    seenAll.Add(nk);
                }

                ExtraEmbeddedEmoteCount = extraDefs?.Count ?? 0;
                foreach (var (title, key, acts) in MultiActConcertEvents)
                {
                    string nk = NormEmoteKey(key);
                    if (string.IsNullOrEmpty(nk) || seenAll.Contains(nk))
                        continue;
                    bool hasAnyAct = false;
                    foreach (var act in acts)
                    {
                        var actCtx = ResolveBundle(act.BundleKey);
                        if (actCtx != null && actCtx.AnimClips.ContainsKey(act.AnimName))
                        {
                            hasAnyAct = true;
                            break;
                        }
                    }
                    if (!hasAnyAct) continue;
                    extraDefs ??= new List<FortniteEmoteDef>();
                    extraDefs.Add(new FortniteEmoteDef
                    {
                        Category = "LIVE EVENTS",
                        Title = title,
                        AnimationName = key,
                        SoundName = key,
                        Loop = false,
                        BundleKey = "concert_medley",
                        AudioBundleKey = "concert_medley"
                    });
                    seenAll.Add(nk);
                }
                ExtraEmbeddedEmoteCount = extraDefs?.Count ?? 0;
                FortniteEmoteCatalog.SetExtraEmotes(atlasDefs, zlothDefs, extraDefs);

                loaded = true;
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                fnBundle?.Dispose();
                fnBundle = null;
                atlasBundle?.Dispose();
                atlasBundle = null;
                zlothBundle?.Dispose();
                zlothBundle = null;
                AtlasEmoteCount = 0;
                ZlothEmoteCount = 0;
                loadError = "Failed to load 'fn' bundle: " + ex.Message;
                error = loadError;
                return false;
            }
        }
    }

    private const uint BakedMagic = 0x424B4531; // "BKE1"
    private const uint BakedMagicV2 = 0x424B4532; // "BKE2" (concert events with per-frame legs)
    private const string EmbeddedEmotePrefix = "BotEngine.EmbeddedEmotes.";

    public const double TravisIntroHideSec = 1.733; // Start1 activation time decoded from 'travis' AssetBundle event clip
    public const float TravisUndergroundDepth = 22.0f;

    // Only keep the beginning walking purple-glitch flashes during StartAnimation (event time = baked + 1.733s).
    private static readonly (double Start, double End)[] TravisGlitchHideWindows =
    {
        (7.108, 7.441),
        (7.900, 8.108),
        (8.941, 9.191),
        (9.441, 9.816),
        (10.400, 11.025)
    };

    public static bool IsTravisConcertClip(BakedEmoteClip clip) =>
        clip != null && string.Equals(clip.Name, "travis_concert", StringComparison.OrdinalIgnoreCase);

    public static bool EvaluateTravisVisibility(BakedEmoteClip clip, double sampleTime, out double animTime)
    {
        if (!IsTravisConcertClip(clip))
        {
            animTime = sampleTime;
            return false;
        }
        if (sampleTime < TravisIntroHideSec)
        {
            animTime = 0.0;
            return true;
        }
        animTime = sampleTime - TravisIntroHideSec;
        for (int i = 0; i < TravisGlitchHideWindows.Length; i++)
        {
            var (st, en) = TravisGlitchHideWindows[i];
            if (sampleTime >= st && sampleTime < en)
                return true;
        }
        return false;
    }

    private static readonly (string Title, string AnimName, string SoundName, string Category, bool Loop)[] EmbeddedColossalEmotes =
    {
        ("TRAVIS SCOTT EVENT", "travis_concert", "travis_concert", "LIVE EVENTS", false),
        ("JUICE WRLD EVENT", "juicewrld_concert", "juicewrld_concert", "LIVE EVENTS", false),
        ("PLAYBOI CARTI EVENT", "carti_concert", "carti_concert", "LIVE EVENTS", false),
        ("TETO WIGGLE", "tetowiggle", "tetowiggle", "COLOSSAL", true),
        ("BIRDBRAIN (TETO)", "birdbrain", "birdbrain", "COLOSSAL", true)
    };

    private sealed record ConcertChoreoCue(string BundleKey, string AnimName);
    private sealed record ConcertMedleyAct(string BundleKey, string AnimName, string SoundName, int AudioRepeats, ConcertChoreoCue[] ExtraAnims = null);

    private static readonly (string Title, string Key, ConcertMedleyAct[] Acts)[] MultiActConcertEvents =
    {
        ("FORTNITE REMIX EVENT", "remix_concert", new[]
        {
            new ConcertMedleyAct("fn", "SnoopWalk", "snoopwalk", 2, new[] { new ConcertChoreoCue("fn", "Get Griddy"), new ConcertChoreoCue("fn", "pointandstrut") }),
            new ConcertMedleyAct("fn", "realslimshady", "slim", 2, new[] { new ConcertChoreoCue("fn", "Hype"), new ConcertChoreoCue("fn", "Freestylin'") }),
            new ConcertMedleyAct("atlas", "Boy\u00b4s A Liar Ice Spice", "boysaliaricespice", 2, new[] { new ConcertChoreoCue("fn", "Say So"), new ConcertChoreoCue("fn", "partyhips") })
        }),
        ("HATSUNE MIKU EVENT", "miku_concert", new[]
        {
            new ConcertMedleyAct("zloth", "MikuLive", "mikulive", 1, new[] { new ConcertChoreoCue("zloth", "MikuSpin") }),
            new ConcertMedleyAct("zloth", "MikuMikuBeam", "mikumikubeam", 1, new[] { new ConcertChoreoCue("atlas", "StarPower") }),
            new ConcertMedleyAct("fn", "miku", "miku", 1, new[] { new ConcertChoreoCue("zloth", "MikuSpin"), new ConcertChoreoCue("fn", "BoogieDownLoop") }),
            new ConcertMedleyAct("zloth", "vegtablejuice", "vegetablejuice", 1, new[] { new ConcertChoreoCue("atlas", "StarPower"), new ConcertChoreoCue("fn", "Celebrate Me") })
        }),
        ("MARSHMELLO EVENT", "marshmello_concert", new[]
        {
            new ConcertMedleyAct("zloth", "Marsh Walk", "marshwalk", 2, new[] { new ConcertChoreoCue("fn", "ElectroShuffle"), new ConcertChoreoCue("fn", "Hype") }),
            new ConcertMedleyAct("zloth", "Lean On", "leanon", 1, new[] { new ConcertChoreoCue("fn", "ElectroSwing"), new ConcertChoreoCue("fn", "Go Mufasa"), new ConcertChoreoCue("fn", "RunningMan"), new ConcertChoreoCue("fn", "Celebrate Me") })
        }),
        ("ARIANA GRANDE EVENT", "ariana_concert", new[]
        {
            new ConcertMedleyAct("zloth", "Seven Rings", "7rings", 1, new[] { new ConcertChoreoCue("fn", "Say So"), new ConcertChoreoCue("fn", "moongazer") }),
            new ConcertMedleyAct("zloth", "Cupid's Arrow Loop", "cupidsarrow", 1, new[] { new ConcertChoreoCue("fn", "Takeitslow"), new ConcertChoreoCue("atlas", "StarPower"), new ConcertChoreoCue("fn", "Celebrate Me") })
        }),
        ("THE WEEKND EVENT", "weeknd_concert", new[]
        {
            new ConcertMedleyAct("atlas", "Blinding Lights Loop", "blindinglights", 2, new[] { new ConcertChoreoCue("fn", "Night Out"), new ConcertChoreoCue("fn", "ElectroSwing") }),
            new ConcertMedleyAct("atlas", "Popular Vibe", "popularvibe", 2, new[] { new ConcertChoreoCue("fn", "Takeitslow"), new ConcertChoreoCue("fn", "Celebrate Me") })
        }),
        ("DRAKE OUT OF TIME EVENT", "drake_concert", new[]
        {
            new ConcertMedleyAct("atlas", "godsplan", "godsplan", 2, new[] { new ConcertChoreoCue("fn", "BillyBounce"), new ConcertChoreoCue("fn", "Get Griddy"), new ConcertChoreoCue("fn", "Hype") }),
            new ConcertMedleyAct("atlas", "Toosie Slide", "toosieslide", 1, new[] { new ConcertChoreoCue("fn", "Rollie"), new ConcertChoreoCue("fn", "pointandstrut"), new ConcertChoreoCue("fn", "Pull Up") }),
            new ConcertMedleyAct("atlas", "godsplan", "godsplan", 1, new[] { new ConcertChoreoCue("fn", "Celebrate Me"), new ConcertChoreoCue("fn", "SwitchStep") })
        })
    };

    private static ConcertMedleyAct[] FindMedleyActs(string key)
    {
        foreach (var m in MultiActConcertEvents)
            if (string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase))
                return m.Acts;
        return null;
    }

    private static float[] DecodeBundleAudioPcm24k(string bundleKey, string soundName)
    {
        if (string.IsNullOrEmpty(soundName)) return null;
        var ctx = ResolveBundle(bundleKey);
        if (ctx == null || ctx.ResourceBytes == null) return null;
        if (!ctx.AudioClips.TryGetValue(soundName, out var meta)) return null;
        if (meta.Offset + meta.Size > (ulong)ctx.ResourceBytes.Length || meta.Size == 0) return null;
        var fsbBytes = new byte[meta.Size];
        Buffer.BlockCopy(ctx.ResourceBytes, (int)meta.Offset, fsbBytes, 0, (int)meta.Size);
        return DecodeFsbToMono24k(fsbBytes);
    }

    private static EmoteFrame LerpEmoteFrame(in EmoteFrame a, in EmoteFrame b, float t) => new()
    {
        BodyOffset = RigMath.Lerp(a.BodyOffset, b.BodyOffset, t),
        BodyRot = RigMath.Slerp(a.BodyRot, b.BodyRot, t),
        HeadRot = RigMath.Slerp(a.HeadRot, b.HeadRot, t),
        LHandPos = RigMath.Lerp(a.LHandPos, b.LHandPos, t),
        LHandRot = RigMath.Slerp(a.LHandRot, b.LHandRot, t),
        RHandPos = RigMath.Lerp(a.RHandPos, b.RHandPos, t),
        RHandRot = RigMath.Slerp(a.RHandRot, b.RHandRot, t),
        HasLegData = a.HasLegData || b.HasLegData,
        LegHipsOffset = RigMath.Lerp(a.LegHipsOffset, b.LegHipsOffset, t),
        LFootLocal = RigMath.Lerp(a.LFootLocal, b.LFootLocal, t),
        RFootLocal = RigMath.Lerp(a.RFootLocal, b.RFootLocal, t),
        LFootPitchDeg = a.LFootPitchDeg + (b.LFootPitchDeg - a.LFootPitchDeg) * t,
        RFootPitchDeg = a.RFootPitchDeg + (b.RFootPitchDeg - a.RFootPitchDeg) * t,
        LegHipRollDeg = a.LegHipRollDeg + (b.LegHipRollDeg - a.LegHipRollDeg) * t,
        LegHipYawDeg = a.LegHipYawDeg + (b.LegHipYawDeg - a.LegHipYawDeg) * t
    };

    private static float ConcertSmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / Math.Max(1e-5f, b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float ConcertBell(float x, float start, float end, float ramp)
    {
        if (x <= start || x >= end) return 0f;
        float r = Math.Min(ramp, (end - start) * 0.45f);
        return ConcertSmoothStep(start, start + r, x) * (1f - ConcertSmoothStep(end - r, end, x));
    }

    private static void ApplyLiveConcertChoreography(EmoteFrame[] frames, string concertKey, float fps)
    {
        if (frames == null || frames.Length == 0) return;
        float dur = frames.Length / Math.Max(1f, fps);
        float dt = 1f / Math.Max(1f, fps);

        float levPeak = 1.35f;
        float orbitSign = 1f;
        float jumpPeak = 0.85f;
        switch ((concertKey ?? "").ToLowerInvariant())
        {
            case "drake_concert":      levPeak = 1.35f; orbitSign =  1f; jumpPeak = 0.85f; break;
            case "ariana_concert":     levPeak = 1.60f; orbitSign = -1f; jumpPeak = 0.80f; break;
            case "marshmello_concert": levPeak = 1.45f; orbitSign =  1f; jumpPeak = 0.95f; break;
            case "miku_concert":       levPeak = 1.40f; orbitSign = -1f; jumpPeak = 0.90f; break;
            case "weeknd_concert":     levPeak = 1.25f; orbitSign =  1f; jumpPeak = 0.80f; break;
            case "remix_concert":      levPeak = 1.15f; orbitSign = -1f; jumpPeak = 0.85f; break;
        }

        // Smooth Hermite stage blocking waypoints (u, x, z, yawDeg); strictly anchored at (0,0,0) at u=0
        float s = orbitSign;
        (float u, float x, float z, float yaw)[] wps =
        {
            (0.00f,  0.00f,      0.00f,   0f),
            (0.05f,  0.00f,      0.55f,   0f),
            (0.14f,  1.35f * s,  1.35f,  28f * s),
            (0.26f, -1.45f * s,  1.05f, -30f * s),
            (0.34f,  0.00f,     -0.30f, 360f * s),
            (0.44f, -0.85f * s,  0.90f, 344f * s),
            (0.54f,  0.95f * s,  0.85f, 378f * s),
            (0.64f,  1.50f * s, -0.65f, 336f * s),
            (0.74f,  0.00f,      0.35f, 360f * s),
            (0.83f, -1.25f * s, -0.35f, 386f * s),
            (0.91f,  0.00f,      1.45f, 720f * s),
            (0.96f,  0.00f,      0.45f, 720f * s),
            (1.00f,  0.00f,      0.30f, 720f * s)
        };

        void SampleStage(float u, out float sx, out float sz, out float syaw, out float sy)
        {
            u = Math.Clamp(u, 0f, 1f);
            int idx = 0;
            while (idx < wps.Length - 2 && u > wps[idx + 1].u) idx++;
            var p0 = wps[idx];
            var p1 = wps[idx + 1];
            float tLocal = Math.Clamp((u - p0.u) / Math.Max(1e-5f, p1.u - p0.u), 0f, 1f);
            float h = tLocal * tLocal * (3f - 2f * tLocal);
            sx = p0.x + (p1.x - p0.x) * h;
            sz = p0.z + (p1.z - p0.z) * h;
            syaw = p0.yaw + (p1.yaw - p0.yaw) * h;

            // Vertical setpiece curve: stays strictly 0 on 0.16..0.28 and 0.38..0.60 so mid-concert frames are grounded
            sy = 0f;
            if (u >= 0.025f && u <= 0.060f)
                sy = (float)Math.Sin(((u - 0.025f) / 0.035f) * Math.PI) * 0.45f;
            else if (u >= 0.30f && u <= 0.355f)
                sy = (float)Math.Sin(((u - 0.30f) / 0.055f) * Math.PI) * jumpPeak;
            else if (u >= 0.66f && u <= 0.82f)
            {
                float frac = (u - 0.66f) / 0.16f;
                float env = (float)Math.Pow(Math.Max(0.0, Math.Sin(frac * Math.PI)), 1.2);
                float hover = (float)Math.Sin(u * 48f) * 0.08f * env;
                sy = env * levPeak + hover;
            }
            else if (u >= 0.87f && u <= 0.925f)
                sy = (float)Math.Sin(((u - 0.87f) / 0.055f) * Math.PI) * jumpPeak;
        }

        float prevSX = 0f, prevSZ = 0f;
        float walkCycleRad = 0f;

        for (int i = 0; i < frames.Length; i++)
        {
            float t = i * dt;
            float u = frames.Length > 1 ? (float)i / (frames.Length - 1) : 0f;
            float stageX, stageZ, stageYawDeg, stageY;
            if (i == 0)
            {
                stageX = 0f; stageZ = 0f; stageYawDeg = 0f; stageY = 0f;
            }
            else
            {
                SampleStage(u, out stageX, out stageZ, out stageYawDeg, out stageY);
            }

            float vx = i > 0 ? (stageX - prevSX) / dt : 0f;
            float vz = i > 0 ? (stageZ - prevSZ) / dt : 0f;
            float speedXZ = (float)Math.Sqrt(vx * vx + vz * vz);
            prevSX = stageX;
            prevSZ = stageZ;
            walkCycleRad += speedXZ * dt * 6.5f;

            EmoteFrame f = frames[i];

            // 1) Base legs from clip or groove fallback, then layer stage-walk stride or mid-air tuck
            V3 hipsOff, lFoot, rFoot;
            float lPitch, rPitch, hipRoll, hipYaw;
            if (f.HasLegData)
            {
                hipsOff = f.LegHipsOffset;
                lFoot = f.LFootLocal;
                rFoot = f.RFootLocal;
                lPitch = f.LFootPitchDeg;
                rPitch = f.RFootPitchDeg;
                hipRoll = f.LegHipRollDeg;
                hipYaw = f.LegHipYawDeg;
            }
            else
            {
                ResolveEmoteLegPose(f, t, out hipsOff, out lFoot, out rFoot, out lPitch, out rPitch, out hipRoll, out hipYaw);
            }

            if (stageY < 0.12f && speedXZ > 0.18f)
            {
                float strideB = Math.Clamp((speedXZ - 0.18f) / 0.90f, 0f, 0.85f);
                float sinW = (float)Math.Sin(walkCycleRad);
                float liftL = Math.Max(0f, (float)Math.Cos(walkCycleRad)) * 0.12f;
                float liftR = Math.Max(0f, -(float)Math.Cos(walkCycleRad)) * 0.12f;
                V3 strideL = new(0.15f, Math.Clamp(0.60f - liftL, 0.40f, 0.66f), sinW * 0.24f);
                V3 strideR = new(-0.15f, Math.Clamp(0.60f - liftR, 0.40f, 0.66f), -sinW * 0.24f);
                lFoot = RigMath.Lerp(lFoot, strideL, strideB);
                rFoot = RigMath.Lerp(rFoot, strideR, strideB);
                lPitch = lPitch + (Math.Clamp(sinW * 18f, -20f, 20f) - lPitch) * strideB;
                rPitch = rPitch + (Math.Clamp(-sinW * 18f, -20f, 20f) - rPitch) * strideB;
                hipRoll += sinW * 3.5f * strideB;
            }
            else if (stageY > 0.15f)
            {
                float airB = Math.Clamp((stageY - 0.15f) / 0.45f, 0f, 0.85f);
                V3 airL = new(0.16f, 0.56f, 0.16f);
                V3 airR = new(-0.16f, 0.64f, -0.14f);
                lFoot = RigMath.Lerp(lFoot, airL, airB);
                rFoot = RigMath.Lerp(rFoot, airR, airB);
                lPitch = lPitch + (22f - lPitch) * airB;
                rPitch = rPitch + (18f - rPitch) * airB;
            }

            f.HasLegData = true;
            f.LegHipsOffset = new V3(
                float.IsFinite(hipsOff.x) ? Math.Clamp(hipsOff.x, -0.25f, 0.25f) : 0f,
                float.IsFinite(hipsOff.y) ? Math.Clamp(hipsOff.y, -0.25f, 0.25f) : 0f,
                float.IsFinite(hipsOff.z) ? Math.Clamp(hipsOff.z, -0.25f, 0.25f) : 0f);
            f.LFootLocal = new V3(
                float.IsFinite(lFoot.x) ? Math.Clamp(lFoot.x, -0.60f, 0.60f) : 0.15f,
                float.IsFinite(lFoot.y) ? Math.Clamp(lFoot.y, 0.22f, 0.88f) : 0.60f,
                float.IsFinite(lFoot.z) ? Math.Clamp(lFoot.z, -0.60f, 0.65f) : 0f);
            f.RFootLocal = new V3(
                float.IsFinite(rFoot.x) ? Math.Clamp(rFoot.x, -0.60f, 0.60f) : -0.15f,
                float.IsFinite(rFoot.y) ? Math.Clamp(rFoot.y, 0.22f, 0.88f) : 0.60f,
                float.IsFinite(rFoot.z) ? Math.Clamp(rFoot.z, -0.60f, 0.65f) : 0f);
            f.LFootPitchDeg = float.IsFinite(lPitch) ? Math.Clamp(lPitch, -55f, 55f) : 0f;
            f.RFootPitchDeg = float.IsFinite(rPitch) ? Math.Clamp(rPitch, -55f, 55f) : 0f;
            f.LegHipRollDeg = float.IsFinite(hipRoll) ? Math.Clamp(hipRoll, -25f, 25f) : 0f;
            f.LegHipYawDeg = float.IsFinite(hipYaw) ? Math.Clamp(hipYaw, -35f, 35f) : 0f;

            // 2) Expressive live-concert arm/head/torso overlays
            float bowPitchDeg = 0f;

            // Entrance reveal (0.0s..2.0s)
            float revealB = ConcertBell(t, 0.0f, 2.0f, 0.45f) * 0.72f;
            if (revealB > 0.001f)
            {
                f.LHandPos = RigMath.Lerp(f.LHandPos, new V3(-0.56f, 0.28f, 0.22f), revealB);
                f.RHandPos = RigMath.Lerp(f.RHandPos, new V3(0.56f, 0.28f, 0.22f), revealB);
                f.HeadRot = RigMath.Slerp(f.HeadRot, RigMath.FromUnityEulerDeg(-8f, (float)Math.Sin(t * 2.6f) * 26f, 0f), revealB);
            }

            // Crowd-hype mic & pointing breaks (u in 0.21..0.27 and 0.58..0.64)
            float hypeB = Math.Max(ConcertBell(u, 0.21f, 0.27f, 0.015f), ConcertBell(u, 0.58f, 0.64f, 0.015f)) * 0.78f;
            if (hypeB > 0.001f)
            {
                f.LHandPos = RigMath.Lerp(f.LHandPos, new V3(-0.14f, 0.08f, 0.34f), hypeB);
                f.RHandPos = RigMath.Lerp(f.RHandPos, new V3(0.30f, 0.34f + (float)Math.Sin(t * 12f) * 0.18f, 0.46f), hypeB);
                f.HeadRot = RigMath.Slerp(f.HeadRot, RigMath.FromUnityEulerDeg(-10f, (float)Math.Sin(t * 4.5f) * 14f, 0f), hypeB);
            }

            // Stadium finale victory pose & bow (last 2.8s)
            float rem = dur - t;
            if (dur > 6f && rem <= 2.8f)
            {
                if (rem > 1.0f)
                {
                    float vicB = ConcertBell(rem, 1.0f, 2.8f, 0.45f) * 0.88f;
                    f.LHandPos = RigMath.Lerp(f.LHandPos, new V3(-0.44f, 0.62f, 0.26f), vicB);
                    f.RHandPos = RigMath.Lerp(f.RHandPos, new V3(0.44f, 0.62f, 0.26f), vicB);
                    f.HeadRot = RigMath.Slerp(f.HeadRot, RigMath.FromUnityEulerDeg(-16f, 0f, 0f), vicB);
                }
                else
                {
                    float bowB = ConcertBell(rem, 0.0f, 1.0f, 0.30f);
                    f.LHandPos = RigMath.Lerp(f.LHandPos, new V3(-0.46f, -0.18f, 0.28f), bowB * 0.85f);
                    f.RHandPos = RigMath.Lerp(f.RHandPos, new V3(0.46f, -0.18f, 0.28f), bowB * 0.85f);
                    f.HeadRot = RigMath.Slerp(f.HeadRot, RigMath.FromUnityEulerDeg(20f, 0f, 0f), bowB);
                    bowPitchDeg = 22f * bowB;
                }
            }

            // 3) Apply staged XYZ + stage yaw & bow pitch onto frame
            float dampBaseY = stageY > 0.05f ? 0.25f : 0.70f;
            float baseX = i == 0 ? 0f : f.BodyOffset.x * 0.45f;
            float baseZ = i == 0 ? 0f : f.BodyOffset.z * 0.45f;
            float baseY = i == 0 ? 0f : Math.Clamp(f.BodyOffset.y, -0.30f, 0.35f) * dampBaseY;
            f.BodyOffset = new V3(
                Math.Clamp(stageX + baseX, -3.2f, 3.2f),
                Math.Clamp(stageY + baseY, -0.60f, 2.60f),
                Math.Clamp(stageZ + baseZ, -3.2f, 3.2f));
            Q4 stageRot = RigMath.FromUnityEulerDeg(bowPitchDeg, stageYawDeg, 0f);
            f.BodyRot = RigMath.Normalize(RigMath.Mul(stageRot, f.BodyRot));

            frames[i] = f;
        }
    }

    private static bool HasEmbeddedResource(string resourceName) =>
        typeof(FortniteEmoteLibrary).Assembly.GetManifestResourceInfo(resourceName) != null;

    private static bool HasEmbeddedAudioResource(string soundKey) =>
        HasEmbeddedResource(EmbeddedEmotePrefix + soundKey + ".fsb") ||
        HasEmbeddedResource(EmbeddedEmotePrefix + soundKey + ".ogg");

    private static float[] DecodeOggStreamToMono24k(Stream stream)
    {
        using var vr = new VorbisReader(stream, closeOnDispose: false);
        int ch = Math.Max(1, vr.Channels);
        int srcRate = Math.Max(1, vr.SampleRate);
        var chunks = new List<float[]>();
        var buf = new float[4096 * ch];
        int totalFrames = 0;
        int read;
        while ((read = vr.ReadSamples(buf, 0, buf.Length)) > 0)
        {
            int frames = read / ch;
            var mono = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                float sum = 0f;
                for (int c = 0; c < ch; c++) sum += buf[i * ch + c];
                mono[i] = sum / ch;
            }
            chunks.Add(mono);
            totalFrames += frames;
        }
        if (totalFrames == 0) return Array.Empty<float>();
        var all = new float[totalFrames];
        int pos = 0;
        foreach (var part in chunks)
        {
            Array.Copy(part, 0, all, pos, part.Length);
            pos += part.Length;
        }
        if (srcRate == 24000) return all;
        int outLen = Math.Max(1, (int)Math.Round(totalFrames * (24000.0 / srcRate)));
        var resampled = new float[outLen];
        double ratio = (double)srcRate / 24000.0;
        for (int i = 0; i < outLen; i++)
        {
            double sIdx = i * ratio;
            int i0 = Math.Min(totalFrames - 1, (int)sIdx);
            int i1 = Math.Min(totalFrames - 1, i0 + 1);
            float f = (float)(sIdx - i0);
            resampled[i] = all[i0] + (all[i1] - all[i0]) * f;
        }
        return resampled;
    }

    private static void WriteBakedClip(BakedEmoteClip clip, string path)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var bw = new BinaryWriter(fs, System.Text.Encoding.UTF8);
        bw.Write(BakedMagic);
        bw.Write(clip.Name ?? "");
        bw.Write(clip.Duration);
        bw.Write(clip.SampleRate);
        bw.Write(clip.Loop);
        bw.Write(clip.HasFullBodyRotation);
        var frames = clip.Frames ?? Array.Empty<EmoteFrame>();
        bw.Write(frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            var f = frames[i];
            bw.Write(f.BodyOffset.x); bw.Write(f.BodyOffset.y); bw.Write(f.BodyOffset.z);
            bw.Write(f.BodyRot.x); bw.Write(f.BodyRot.y); bw.Write(f.BodyRot.z); bw.Write(f.BodyRot.w);
            bw.Write(f.HeadRot.x); bw.Write(f.HeadRot.y); bw.Write(f.HeadRot.z); bw.Write(f.HeadRot.w);
            bw.Write(f.LHandPos.x); bw.Write(f.LHandPos.y); bw.Write(f.LHandPos.z);
            bw.Write(f.LHandRot.x); bw.Write(f.LHandRot.y); bw.Write(f.LHandRot.z); bw.Write(f.LHandRot.w);
            bw.Write(f.RHandPos.x); bw.Write(f.RHandPos.y); bw.Write(f.RHandPos.z);
            bw.Write(f.RHandRot.x); bw.Write(f.RHandRot.y); bw.Write(f.RHandRot.z); bw.Write(f.RHandRot.w);
        }
    }

    private static readonly HashSet<string> FullBodyAcrobaticEmoteKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "backflip", "frontflip", "breakdance", "breakin", "breakneck",
        "theworm", "worm", "pushups", "pushup", "goofyfloat",
        "jorkonground", "handstand", "headspin", "cartwheel", "plank",
        "situp", "situps"
    };

    internal static bool IsFullBodyAcrobaticEmote(string animName, string title = null)
    {
        string k1 = NormEmoteKey(animName);
        if (!string.IsNullOrEmpty(k1) && FullBodyAcrobaticEmoteKeys.Contains(k1))
            return true;
        if (!string.IsNullOrEmpty(title))
        {
            string k2 = NormEmoteKey(title);
            if (!string.IsNullOrEmpty(k2) && FullBodyAcrobaticEmoteKeys.Contains(k2))
                return true;
        }
        return false;
    }

    private static BakedEmoteClip LoadEmbeddedBakedClip(string animKey)
    {
        string resName = EmbeddedEmotePrefix + animKey + ".baked";
        using var stream = typeof(FortniteEmoteLibrary).Assembly.GetManifestResourceStream(resName);
        if (stream == null) return null;
        using var br = new BinaryReader(stream, System.Text.Encoding.UTF8);
        uint magic = br.ReadUInt32();
        bool isV2 = magic == BakedMagicV2;
        if (magic != BakedMagic && !isV2) return null;
        string name = br.ReadString();
        float duration = br.ReadSingle();
        float sampleRate = br.ReadSingle();
        bool loop = br.ReadBoolean();
        bool hasFullBodyRot = br.ReadBoolean();
        int count = br.ReadInt32();
        if (count < 0 || count > 200000) return null;
        bool flattenToUpright = !isV2 && hasFullBodyRot && !IsFullBodyAcrobaticEmote(animKey, name);
        var frames = new EmoteFrame[count];
        for (int i = 0; i < count; i++)
        {
            var fr = new EmoteFrame
            {
                BodyOffset = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                BodyRot = new Q4 { x = br.ReadSingle(), y = br.ReadSingle(), z = br.ReadSingle(), w = br.ReadSingle() },
                HeadRot = new Q4 { x = br.ReadSingle(), y = br.ReadSingle(), z = br.ReadSingle(), w = br.ReadSingle() },
                LHandPos = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                LHandRot = new Q4 { x = br.ReadSingle(), y = br.ReadSingle(), z = br.ReadSingle(), w = br.ReadSingle() },
                RHandPos = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
                RHandRot = new Q4 { x = br.ReadSingle(), y = br.ReadSingle(), z = br.ReadSingle(), w = br.ReadSingle() }
            };
            if (isV2)
            {
                fr.HasLegData = br.ReadBoolean();
                fr.LegHipsOffset = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                fr.LFootLocal = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                fr.RFootLocal = new V3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                fr.LFootPitchDeg = br.ReadSingle();
                fr.RFootPitchDeg = br.ReadSingle();
                fr.LegHipRollDeg = br.ReadSingle();
                fr.LegHipYawDeg = br.ReadSingle();
            }
            if (flattenToUpright)
            {
                Q4 normBody = RigMath.Normalize(fr.BodyRot);
                V3 fwd = RigMath.ForwardFrom(normBody);
                float yaw = (float)(Math.Atan2(fwd.x, fwd.z) * 180.0 / Math.PI);
                Q4 uprightRot = RigMath.FromYawDeg(yaw);
                Q4 delta = RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(uprightRot), normBody));
                fr.BodyRot = uprightRot;
                fr.HeadRot = RigMath.Normalize(RigMath.Mul(delta, fr.HeadRot));
                fr.LHandPos = RigMath.Rotate(delta, fr.LHandPos);
                fr.LHandRot = RigMath.Normalize(RigMath.Mul(delta, fr.LHandRot));
                fr.RHandPos = RigMath.Rotate(delta, fr.RHandPos);
                fr.RHandRot = RigMath.Normalize(RigMath.Mul(delta, fr.RHandRot));
            }
            frames[i] = fr;
        }
        return new BakedEmoteClip
        {
            Name = name,
            Duration = duration,
            SampleRate = sampleRate,
            Loop = loop,
            HasFullBodyRotation = flattenToUpright ? false : hasFullBodyRot,
            IsConcertEvent = isV2,
            UsesRawConcertHands = isV2,
            Frames = frames
        };
    }

    private static byte[] LoadEmbeddedFsbBytes(string soundKey)
    {
        string resName = EmbeddedEmotePrefix + soundKey + ".fsb";
        using var stream = typeof(FortniteEmoteLibrary).Assembly.GetManifestResourceStream(resName);
        if (stream == null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool ExportSingleEmoteFromBundle(
        string bundlePath, string animName, string soundName, string outBakedPath, string outFsbPath, out string detail)
    {
        BundleContext ctx = null;
        try
        {
            ctx = LoadBundleContext(bundlePath, "export");
            if (!ctx.AnimClips.TryGetValue(animName, out var animInfo))
            {
                detail = $"AnimationClip '{animName}' not found in bundle.";
                return false;
            }
            var bf = ctx.Mgr.GetBaseField(ctx.AssetsFile, animInfo);
            var baked = BakeClip(ctx.Avatar, bf, loop: true, allowFullBodyRot: false);
            if (baked == null || baked.Frames == null || baked.Frames.Length == 0)
            {
                detail = $"Failed to bake animation '{animName}'.";
                return false;
            }
            WriteBakedClip(baked, outBakedPath);

            if (!string.IsNullOrEmpty(soundName))
            {
                if (ctx.ResourceBytes == null || !ctx.AudioClips.TryGetValue(soundName, out var meta) ||
                    meta.Size == 0 || meta.Offset + meta.Size > (ulong)ctx.ResourceBytes.Length)
                {
                    detail = $"AudioClip '{soundName}' not found or invalid in bundle.";
                    return false;
                }
                string fsbDir = Path.GetDirectoryName(outFsbPath);
                if (!string.IsNullOrEmpty(fsbDir)) Directory.CreateDirectory(fsbDir);
                var fsbBytes = new byte[meta.Size];
                Buffer.BlockCopy(ctx.ResourceBytes, (int)meta.Offset, fsbBytes, 0, (int)meta.Size);
                File.WriteAllBytes(outFsbPath, fsbBytes);
            }

            detail = $"Exported '{animName}' (frames={baked.Frames.Length}, dur={baked.Duration:F2}s, fsb={(File.Exists(outFsbPath) ? new FileInfo(outFsbPath).Length : 0)}B)";
            return true;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return false;
        }
        finally
        {
            ctx?.Dispose();
        }
    }

    public static bool HasAssetsForEmote(int emoteIndex, out string detail)
    {
        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count)
        {
            detail = "Invalid emote index";
            return false;
        }
        if (!EnsureLoaded(out string err))
        {
            detail = err;
            return false;
        }

        var def = FortniteEmoteCatalog.All[emoteIndex];
        if (string.Equals(def.BundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase))
        {
            bool hasEmbAnim = HasEmbeddedResource(EmbeddedEmotePrefix + def.AnimationName + ".baked");
            bool needsEmbAudio = !string.IsNullOrEmpty(def.SoundName);
            bool hasEmbAudio = !needsEmbAudio || HasEmbeddedAudioResource(def.SoundName);
            detail = $"bundle=colossal_embedded, anim={hasEmbAnim} ({def.AnimationName}), audio={(needsEmbAudio ? hasEmbAudio.ToString() : "none")} ({def.SoundName ?? "-"})";
            return hasEmbAnim && hasEmbAudio;
        }
        if (string.Equals(def.BundleKey, "concert_medley", StringComparison.OrdinalIgnoreCase))
        {
            var acts = FindMedleyActs(def.AnimationName);
            int validActs = 0;
            if (acts != null)
            {
                foreach (var act in acts)
                {
                    var actCtx = ResolveBundle(act.BundleKey);
                    if (actCtx != null && actCtx.AnimClips.ContainsKey(act.AnimName) && actCtx.AudioClips.ContainsKey(act.SoundName))
                        validActs++;
                }
            }
            detail = $"bundle=concert_medley, key={def.AnimationName}, validActs={validActs}/{acts?.Length ?? 0}";
            return validActs > 0;
        }
        var ctx = ResolveBundle(def.BundleKey);
        if (ctx == null)
        {
            detail = $"Bundle '{def.BundleKey}' not loaded";
            return false;
        }

        string audioBundleKey = string.IsNullOrEmpty(def.AudioBundleKey) ? def.BundleKey : def.AudioBundleKey;
        var audioCtx = ResolveBundle(audioBundleKey);
        bool hasAnim = ctx.AnimClips.ContainsKey(def.AnimationName);
        bool needsAudio = !string.IsNullOrEmpty(def.SoundName);
        bool hasAudio = !needsAudio || (audioCtx != null && audioCtx.AudioClips.ContainsKey(def.SoundName));
        detail = $"bundle={def.BundleKey}, audioBundle={audioBundleKey}, anim={hasAnim} ({def.AnimationName}), audio={(needsAudio ? hasAudio.ToString() : "none")} ({def.SoundName ?? "-"})";
        return hasAnim && hasAudio;
    }

    /// <summary>
    /// Non-blocking emote clip lookup used by the 144 Hz bot tick loop: returns cached clip immediately
    /// when ready, or starts one background bake task on miss so the tick loop never stalls.
    /// </summary>
    public static void ResolveEmoteLegPose(
        EmoteFrame ef,
        double sampleTime,
        out V3 legHipsOffset,
        out V3 lFootLocal,
        out V3 rFootLocal,
        out float lFootPitchDeg,
        out float rFootPitchDeg,
        out float hipRollDeg,
        out float hipYawDeg)
    {
        if (ef.HasLegData)
        {
            legHipsOffset = ef.LegHipsOffset;
            lFootLocal = ef.LFootLocal;
            rFootLocal = ef.RFootLocal;
            lFootPitchDeg = ef.LFootPitchDeg;
            rFootPitchDeg = ef.RFootPitchDeg;
            hipRollDeg = ef.LegHipRollDeg;
            hipYawDeg = ef.LegHipYawDeg;
            return;
        }

        // Fallback grounded rhythmic groove for legacy clips without baked foot tracks
        float beat = (float)(sampleTime * 6.2831853 * 1.95);
        float sway = (float)Math.Sin(beat * 0.5) * 0.055f;
        float bodyDip = Math.Clamp(-ef.BodyOffset.y * 0.28f, -0.04f, 0.07f);
        float bounce = Math.Abs((float)Math.Sin(beat)) * 0.045f + bodyDip;
        float armDiffZ = ef.LHandPos.z - ef.RHandPos.z;
        float armDiffY = ef.LHandPos.y - ef.RHandPos.y;
        float armSpread = Math.Clamp((ef.RHandPos.x - ef.LHandPos.x - 0.35f) * 0.12f, -0.02f, 0.07f);
        float stanceX = 0.17f + armSpread;
        float stepL = Math.Max(0f, (float)Math.Sin(beat)) * 0.085f + Math.Max(0f, -armDiffY) * 0.05f;
        float stepR = Math.Max(0f, -(float)Math.Sin(beat)) * 0.085f + Math.Max(0f, armDiffY) * 0.05f;
        float stepZ = (float)Math.Sin(beat * 0.5) * 0.10f + armDiffZ * 0.06f;

        legHipsOffset = new V3(0f, Math.Clamp(ef.BodyOffset.y * 0.30f - bounce * 0.25f, -0.10f, 0.14f), 0f);
        lFootLocal = new V3(
            Math.Clamp(stanceX + sway, -0.45f, 0.45f),
            Math.Clamp(0.60f - stepL - bounce * 0.25f, 0.44f, 0.62f),
            Math.Clamp(0.02f + stepZ, -0.12f, 0.12f));
        rFootLocal = new V3(
            Math.Clamp(-stanceX + sway, -0.45f, 0.45f),
            Math.Clamp(0.60f - stepR - bounce * 0.25f, 0.44f, 0.62f),
            Math.Clamp(0.02f - stepZ, -0.12f, 0.12f));
        lFootPitchDeg = Math.Clamp(stepL * 110f, -15f, 24f);
        rFootPitchDeg = Math.Clamp(stepR * 110f, -15f, 24f);
        hipRollDeg = (float)Math.Sin(beat * 0.5) * 4.5f;
        hipYawDeg = (float)Math.Cos(beat * 0.5) * 7f + armDiffZ * 6f;
    }

    public static bool TryGetBakedClipAsync(int emoteIndex, out BakedEmoteClip clip)
    {
        clip = null;
        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count) return false;

        lock (gate)
        {
            if (bakedCache.TryGetValue(emoteIndex, out clip))
                return clip != null;

            if (!bakingInFlight.Add(emoteIndex))
                return false;
        }

        _ = Task.Run(() =>
        {
            try
            {
                GetBakedClip(emoteIndex);
            }
            catch { }
            finally
            {
                lock (gate)
                {
                    bakingInFlight.Remove(emoteIndex);
                }
            }
        });
        return false;
    }

    public static BakedEmoteClip GetBakedClip(int emoteIndex)
    {
        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count) return null;
        if (!EnsureLoaded(out _)) return null;

        lock (gate)
        {
            if (bakedCache.TryGetValue(emoteIndex, out var cached)) return cached;
        }

        var def = FortniteEmoteCatalog.All[emoteIndex];
        if (string.Equals(def.BundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase))
        {
            var embBaked = LoadEmbeddedBakedClip(def.AnimationName);
            if (embBaked != null)
            {
                lock (gate)
                    bakedCache[emoteIndex] = embBaked;
            }
            return embBaked;
        }
        if (string.Equals(def.BundleKey, "concert_medley", StringComparison.OrdinalIgnoreCase))
        {
            var acts = FindMedleyActs(def.AnimationName);
            if (acts == null || acts.Length == 0) return null;
            const float medleyFps = 30f;
            const int phraseXfadeFrames = 11; // 0.37s smooth crossfade between choreography phrases
            const int actXfadeFrames = 12;    // 0.40s smooth crossfade between acts
            const int targetPhraseFrames = 225; // ~7.5s per phrase
            var allFrames = new List<EmoteFrame>(3072);
            foreach (var act in acts)
            {
                var actCtx = ResolveBundle(act.BundleKey);
                if (actCtx == null || !actCtx.AnimClips.TryGetValue(act.AnimName, out var actInfo))
                    continue;
                AssetTypeValueField actBf;
                lock (gate)
                    actBf = actCtx.Mgr.GetBaseField(actCtx.AssetsFile, actInfo);
                var actClip = BakeClip(actCtx.Avatar, actBf, true, false);
                if (actClip == null || actClip.Frames == null || actClip.Frames.Length == 0)
                    continue;

                var actPool = new List<BakedEmoteClip> { actClip };
                if (act.ExtraAnims != null)
                {
                    foreach (var extra in act.ExtraAnims)
                    {
                        if (extra == null || string.IsNullOrEmpty(extra.AnimName)) continue;
                        var exCtx = ResolveBundle(extra.BundleKey);
                        if (exCtx == null || !exCtx.AnimClips.TryGetValue(extra.AnimName, out var exInfo))
                            continue;
                        AssetTypeValueField exBf;
                        lock (gate)
                            exBf = exCtx.Mgr.GetBaseField(exCtx.AssetsFile, exInfo);
                        var exClip = BakeClip(exCtx.Avatar, exBf, true, false);
                        if (exClip != null && exClip.Frames != null && exClip.Frames.Length > 0)
                            actPool.Add(exClip);
                    }
                }

                float[] actPcm = DecodeBundleAudioPcm24k(act.BundleKey, act.SoundName);
                if (actPcm == null || actPcm.Length == 0)
                    continue;
                int reps = Math.Max(1, act.AudioRepeats);
                double actDurSec = (actPcm.Length * (double)reps) / 24000.0;
                int actFrameCount = Math.Max(30, (int)Math.Round(actDurSec * medleyFps));
                var seg = new EmoteFrame[actFrameCount];

                int phraseCount = actFrameCount >= 360
                    ? Math.Max(3, (int)Math.Round(actFrameCount / (double)targetPhraseFrames))
                    : (actFrameCount >= 220 && actPool.Count > 1 ? 2 : 1);

                var phraseOrder = new int[phraseCount];
                for (int pi = 0; pi < phraseCount; pi++)
                {
                    if (pi == 0 || actPool.Count == 1) phraseOrder[pi] = 0;
                    else if (pi == phraseCount - 1 && phraseCount >= 3) phraseOrder[pi] = 0;
                    else phraseOrder[pi] = 1 + ((pi - 1) % (actPool.Count - 1));
                }

                for (int pi = 0; pi < phraseCount; pi++)
                {
                    int pStart = (pi * actFrameCount) / phraseCount;
                    int pEnd = ((pi + 1) * actFrameCount) / phraseCount;
                    var pClip = actPool[phraseOrder[pi]];
                    for (int fi = pStart; fi < pEnd; fi++)
                        seg[fi] = pClip.Sample((fi - pStart) / (double)medleyFps, loop: true);

                    if (pi > 0)
                    {
                        int k = Math.Min(phraseXfadeFrames, pEnd - pStart);
                        EmoteFrame prevEnd = seg[pStart - 1];
                        for (int j = 0; j < k; j++)
                        {
                            float frac = (j + 1f) / (k + 1f);
                            seg[pStart + j] = LerpEmoteFrame(prevEnd, seg[pStart + j], frac);
                        }
                    }
                }

                if (allFrames.Count > 0)
                {
                    int k = Math.Min(actXfadeFrames, seg.Length);
                    EmoteFrame prevEnd = allFrames[allFrames.Count - 1];
                    for (int j = 0; j < k; j++)
                    {
                        float frac = (j + 1f) / (k + 1f);
                        seg[j] = LerpEmoteFrame(prevEnd, seg[j], frac);
                    }
                }
                allFrames.AddRange(seg);
            }
            if (allFrames.Count == 0) return null;
            var medleyFrames = allFrames.ToArray();
            ApplyLiveConcertChoreography(medleyFrames, def.AnimationName, medleyFps);
            var medleyClip = new BakedEmoteClip
            {
                Name = def.AnimationName,
                Duration = medleyFrames.Length / medleyFps,
                SampleRate = medleyFps,
                Loop = false,
                HasFullBodyRotation = false,
                IsConcertEvent = true,
                UsesRawConcertHands = false,
                Frames = medleyFrames
            };
            lock (gate)
                bakedCache[emoteIndex] = medleyClip;
            return medleyClip;
        }
        var ctx = ResolveBundle(def.BundleKey);
        if (ctx == null || !ctx.AnimClips.TryGetValue(def.AnimationName, out var info))
            return null;

        AssetTypeValueField bf;
        lock (gate)
        {
            bf = ctx.Mgr.GetBaseField(ctx.AssetsFile, info);
        }

        var baked = BakeClip(ctx.Avatar, bf, def.Loop, IsFullBodyAcrobaticEmote(def.AnimationName, def.Title));
        lock (gate)
        {
            bakedCache[emoteIndex] = baked;
        }
        return baked;
    }

    public static float[] GetAudioPcm24k(int emoteIndex)
    {
        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count) return null;
        if (!EnsureLoaded(out _)) return null;

        var def = FortniteEmoteCatalog.All[emoteIndex];
        if (string.IsNullOrEmpty(def.SoundName)) return null;

        string audioBundleKey = string.IsNullOrEmpty(def.AudioBundleKey) ? def.BundleKey : def.AudioBundleKey;
        string cacheKey = $"{audioBundleKey}:{def.IntroSoundName ?? ""}:{def.SoundName}";
        lock (gate)
        {
            if (audioCache.TryGetValue(cacheKey, out var cached)) return cached;
        }

        if (string.Equals(audioBundleKey, "colossal_embedded", StringComparison.OrdinalIgnoreCase))
        {
            float[] embPcm = null;
            byte[] embFsb = LoadEmbeddedFsbBytes(def.SoundName);
            if (embFsb != null && embFsb.Length > 0)
            {
                embPcm = DecodeFsbToMono24k(embFsb);
            }
            else
            {
                using var oggStream = typeof(FortniteEmoteLibrary).Assembly.GetManifestResourceStream(EmbeddedEmotePrefix + def.SoundName + ".ogg");
                if (oggStream != null)
                    embPcm = DecodeOggStreamToMono24k(oggStream);
            }
            if (embPcm != null && embPcm.Length > 0)
            {
                lock (gate)
                    audioCache[cacheKey] = embPcm;
            }
            return embPcm;
        }
        if (string.Equals(audioBundleKey, "concert_medley", StringComparison.OrdinalIgnoreCase))
        {
            var acts = FindMedleyActs(def.SoundName);
            if (acts == null || acts.Length == 0) return null;
            var parts = new List<float[]>();
            int totalSamples = 0;
            const int fadeSamples = 480; // 20ms @ 24kHz
            foreach (var act in acts)
            {
                var actCtx = ResolveBundle(act.BundleKey);
                if (actCtx == null || !actCtx.AnimClips.ContainsKey(act.AnimName))
                    continue;
                float[] actPcm = DecodeBundleAudioPcm24k(act.BundleKey, act.SoundName);
                if (actPcm == null || actPcm.Length == 0) continue;
                int reps = Math.Max(1, act.AudioRepeats);
                for (int r = 0; r < reps; r++)
                {
                    var copy = new float[actPcm.Length];
                    Array.Copy(actPcm, copy, actPcm.Length);
                    int fl = Math.Min(fadeSamples, copy.Length / 4);
                    for (int s = 0; s < fl; s++)
                    {
                        float g = (float)s / fl;
                        copy[s] *= g;
                        copy[copy.Length - 1 - s] *= g;
                    }
                    parts.Add(copy);
                    totalSamples += copy.Length;
                }
            }
            if (totalSamples == 0) return null;
            var joined = new float[totalSamples];
            int writeOff = 0;
            foreach (var part in parts)
            {
                Array.Copy(part, 0, joined, writeOff, part.Length);
                writeOff += part.Length;
            }
            lock (gate)
                audioCache[cacheKey] = joined;
            return joined;
        }

        var ctx = ResolveBundle(audioBundleKey);
        if (ctx == null || ctx.ResourceBytes == null) return null;

        if (!ctx.AudioClips.TryGetValue(def.SoundName, out var meta))
            return null;

        if (meta.Offset + meta.Size > (ulong)ctx.ResourceBytes.Length || meta.Size == 0)
            return null;

        var fsbBytes = new byte[meta.Size];
        Buffer.BlockCopy(ctx.ResourceBytes, (int)meta.Offset, fsbBytes, 0, (int)meta.Size);

        float[] pcm24k = DecodeFsbToMono24k(fsbBytes);
        if (pcm24k != null && !string.IsNullOrEmpty(def.IntroSoundName) && ctx.AudioClips.TryGetValue(def.IntroSoundName, out var introMeta) &&
            introMeta.Size > 0 && introMeta.Offset + introMeta.Size <= (ulong)ctx.ResourceBytes.Length)
        {
            var introBytes = new byte[introMeta.Size];
            Buffer.BlockCopy(ctx.ResourceBytes, (int)introMeta.Offset, introBytes, 0, (int)introMeta.Size);
            float[] introPcm = DecodeFsbToMono24k(introBytes);
            if (introPcm != null && introPcm.Length > 0)
            {
                var combined = new float[introPcm.Length + pcm24k.Length];
                Array.Copy(introPcm, 0, combined, 0, introPcm.Length);
                Array.Copy(pcm24k, 0, combined, introPcm.Length, pcm24k.Length);
                pcm24k = combined;
            }
        }
        if (pcm24k != null)
        {
            lock (gate) audioCache[cacheKey] = pcm24k;
        }
        return pcm24k;
    }

    private static float[] DecodeFsbToMono24k(byte[] fsbBytes)
    {
        FmodSoundBank bank = FsbLoader.LoadFsbFromByteArray(fsbBytes);
        if (bank?.Samples == null || bank.Samples.Count == 0) return null;

        var sample = bank.Samples[0];
        if (!sample.RebuildAsStandardFileFormat(out byte[] rebuilt, out string ext))
            return null;

        using var ms = new MemoryStream(rebuilt);
        if (string.Equals(ext, "ogg", StringComparison.OrdinalIgnoreCase))
        {
            using var vorbis = new VorbisReader(ms, closeOnDispose: true);
            int ch = Math.Max(1, vorbis.Channels);
            int sr = Math.Max(1, vorbis.SampleRate);
            var raw = new List<float>(vorbis.TotalSamples > 0 ? (int)Math.Min(int.MaxValue / 2, vorbis.TotalSamples) : 4096);
            var buf = new float[4096 * ch];
            int read;
            while ((read = vorbis.ReadSamples(buf, 0, buf.Length)) > 0)
            {
                for (int i = 0; i + ch <= read; i += ch)
                {
                    float sum = 0f;
                    for (int c = 0; c < ch; c++) sum += buf[i + c];
                    raw.Add(sum / ch);
                }
            }

            if (sr == 24000) return raw.ToArray();
            return ResampleLinear(raw, sr, 24000);
        }

        return null;
    }

    private static float[] ResampleLinear(IReadOnlyList<float> src, int srcRate, int dstRate)
    {
        if (src.Count == 0) return Array.Empty<float>();
        double ratio = (double)srcRate / dstRate;
        int outLen = Math.Max(1, (int)Math.Floor(src.Count / ratio));
        var dst = new float[outLen];
        for (int i = 0; i < outLen; i++)
        {
            double pos = i * ratio;
            int idx = (int)pos;
            if (idx >= src.Count - 1)
            {
                dst[i] = src[src.Count - 1];
            }
            else
            {
                float frac = (float)(pos - idx);
                dst[i] = src[idx] + (src[idx + 1] - src[idx]) * frac;
            }
        }
        return dst;
    }

    private static AvatarModel ParseAvatar(AssetTypeValueField bf)
    {
        var tos = new Dictionary<uint, string>();
        foreach (var e in bf["m_TOS"]["Array"].Children)
            tos[e["first"].AsUInt] = e["second"].AsString;

        var human = bf["m_Avatar"]["m_Human"]["data"];
        var skel = human["m_Skeleton"]["data"];
        var skelPose = human["m_SkeletonPose"]["data"]["m_X"]["Array"];
        var nodeArr = skel["m_Node"]["Array"];
        var idArr = skel["m_ID"]["Array"];
        var axesArr = skel["m_AxesArray"]["Array"];
        var hbiArr = human["m_HumanBoneIndex"]["Array"];

        int nNodes = nodeArr.Children.Count;
        var nodes = new SkelNode[nNodes];
        int spine2Idx = -1;
        int lHandIdx = -1;
        int rHandIdx = -1;
        int headIdx = -1;
        int hipsIdx = -1;
        int lFootIdx = -1;
        int rFootIdx = -1;

        for (int i = 0; i < nNodes; i++)
        {
            uint id = idArr[i].AsUInt;
            string name = tos.TryGetValue(id, out var n) ? n : "";
            var x = skelPose[i];
            nodes[i] = new SkelNode
            {
                ParentId = nodeArr[i]["m_ParentId"].AsInt,
                AxesId = nodeArr[i]["m_AxesId"].AsInt,
                Name = name,
                BindPos = ReadV3(x["t"]),
                BindRot = RigMath.Normalize(ReadQ4(x["q"])),
                BindScale = ReadV3(x["s"])
            };

            if (name.EndsWith("/Spine2", StringComparison.Ordinal)) spine2Idx = i;
            else if (name.EndsWith("/LeftHand", StringComparison.Ordinal)) lHandIdx = i;
            else if (name.EndsWith("/RightHand", StringComparison.Ordinal)) rHandIdx = i;
            else if (name.EndsWith("/Head", StringComparison.Ordinal)) headIdx = i;
            else if (name.EndsWith("/Hips", StringComparison.Ordinal)) hipsIdx = i;
            else if (name.EndsWith("/LeftFoot", StringComparison.Ordinal)) lFootIdx = i;
            else if (name.EndsWith("/RightFoot", StringComparison.Ordinal)) rFootIdx = i;
        }

        var axes = new BoneAxes[axesArr.Children.Count];
        for (int i = 0; i < axes.Length; i++)
        {
            var a = axesArr[i];
            axes[i] = new BoneAxes
            {
                PreQ = RigMath.Normalize(ReadQ4(a["m_PreQ"])),
                PostQ = RigMath.Normalize(ReadQ4(a["m_PostQ"])),
                Sgn = ReadV3(a["m_Sgn"]),
                Min = ReadV3(a["m_Limit"]["m_Min"]),
                Max = ReadV3(a["m_Limit"]["m_Max"])
            };
        }

        var hbi = new int[hbiArr.Children.Count];
        for (int i = 0; i < hbi.Length; i++) hbi[i] = hbiArr[i].AsInt;

        if (lHandIdx < 0 && hbi.Length > 18) lHandIdx = hbi[18];
        if (rHandIdx < 0 && hbi.Length > 19) rHandIdx = hbi[19];
        if (headIdx < 0 && hbi.Length > 11) headIdx = hbi[11];
        if (spine2Idx < 0 && hbi.Length > 7) spine2Idx = hbi[7];
        if (hipsIdx < 0 && hbi.Length > 0) hipsIdx = hbi[0];
        if (lFootIdx < 0 && hbi.Length > 5) lFootIdx = hbi[5];
        if (rFootIdx < 0 && hbi.Length > 6) rFootIdx = hbi[6];

        float scale = human["m_Scale"].AsFloat;
        if (scale <= 0.01f) scale = 1f;

        // Compute rest-pose world positions/rotations for Spine2 rest orientation and resting Hips height.
        var bindWorldPos = new V3[nNodes];
        var bindWorldRot = new Q4[nNodes];
        for (int i = 0; i < nNodes; i++)
        {
            int p = nodes[i].ParentId;
            if (p < 0)
            {
                bindWorldPos[i] = nodes[i].BindPos;
                bindWorldRot[i] = nodes[i].BindRot;
            }
            else
            {
                V3 scaled = new(
                    nodes[i].BindPos.x * nodes[p].BindScale.x,
                    nodes[i].BindPos.y * nodes[p].BindScale.y,
                    nodes[i].BindPos.z * nodes[p].BindScale.z);
                V3 off = RigMath.Rotate(bindWorldRot[p], scaled);
                bindWorldPos[i] = new V3(bindWorldPos[p].x + off.x, bindWorldPos[p].y + off.y, bindWorldPos[p].z + off.z);
                bindWorldRot[i] = RigMath.Normalize(RigMath.Mul(bindWorldRot[p], nodes[i].BindRot));
            }
        }
        int restSpIdx = spine2Idx >= 0 && spine2Idx < nNodes ? spine2Idx : (nNodes > 3 ? 3 : 0);
        Q4 spine2RestRot = nNodes > 0 ? bindWorldRot[restSpIdx] : RigMath.FromUnityEulerDeg(0f, 0f, -90f);
        float startHipsY = (hipsIdx >= 0 && hipsIdx < nNodes && bindWorldPos[hipsIdx].y > 0.2f) ? bindWorldPos[hipsIdx].y : 0.95f;

        return new AvatarModel
        {
            Nodes = nodes,
            Axes = axes,
            HumanBoneIndex = hbi,
            HumanScale = scale,
            Spine2NodeIndex = spine2Idx,
            LeftHandNodeIndex = lHandIdx,
            RightHandNodeIndex = rHandIdx,
            HeadNodeIndex = headIdx,
            HipsNodeIndex = hipsIdx,
            LeftFootNodeIndex = lFootIdx,
            RightFootNodeIndex = rFootIdx,
            StartHipsY = startHipsY,
            Spine2RestRot = spine2RestRot
        };
    }

    private static BakedEmoteClip BakeClip(AvatarModel av, AssetTypeValueField bf, bool loop, bool allowFullBodyRot = false)
    {
        string clipName = bf["m_Name"].AsString;
        var mc = bf["m_MuscleClip"];
        float startTime = mc["m_StartTime"].AsFloat;
        float stopTime = mc["m_StopTime"].AsFloat;
        float duration = Math.Max(0.1f, stopTime - startTime);

        var clipData = mc["m_Clip"]["data"];
        var streamedField = clipData["m_StreamedClip"];
        var denseField = clipData["m_DenseClip"];
        var constField = clipData["m_ConstantClip"];

        uint streamedCount = streamedField["curveCount"].AsUInt;
        var streamedFrames = ParseStreamedClip(streamedField["data"]["Array"]);

        int denseFrames = denseField["m_FrameCount"].AsInt;
        uint denseCount = denseField["m_CurveCount"].AsUInt;
        float denseSampleRate = denseField["m_SampleRate"].AsFloat;
        float denseBeginTime = denseField["m_BeginTime"].AsFloat;
        var denseArr = denseField["m_SampleArray"]["Array"];
        var denseSamples = new float[denseArr.Children.Count];
        for (int i = 0; i < denseSamples.Length; i++) denseSamples[i] = denseArr[i].AsFloat;

        var constArr = constField["data"]["Array"];
        var constValues = new float[constArr.Children.Count];
        for (int i = 0; i < constValues.Length; i++) constValues[i] = constArr[i].AsFloat;

        uint totalCurves = streamedCount + denseCount + (uint)constValues.Length;

        // Map Humanoid attribute (7..96) -> curveIndex (and root Transform fallback for transform-only clips like MikuSpin)
        var attrToCurve = new Dictionary<uint, int>();
        int rootTransformCurve = -1;
        uint rootTransformAttr = 0;
        var bindings = bf["m_ClipBindingConstant"]["genericBindings"]["Array"];
        int curveCursor = 0;
        foreach (var b in bindings.Children)
        {
            int typeId = b["typeID"].AsInt;
            uint attr = b["attribute"].AsUInt;
            uint path = b["path"].AsUInt;
            int width = (typeId == 4) ? (attr == 2 ? 4 : 3) : 1;
            if (typeId == 95 && attr >= 7 && attr <= 96)
                attrToCurve[attr] = curveCursor;
            else if (typeId == 4 && path == 0 && (attr == 2 || attr == 4) && rootTransformCurve < 0)
            {
                rootTransformCurve = curveCursor;
                rootTransformAttr = attr;
            }
            curveCursor += width;
        }

        const float bakeRate = 30f;
        int frameCount = Math.Max(2, (int)Math.Ceiling(duration * bakeRate) + 1);
        var frames = new EmoteFrame[frameCount];
        var curveValues = new float[totalCurves];
        var streamedLatest = new (float time, float c0, float c1, float c2, float c3)[streamedCount];
        var streamedHas = new bool[streamedCount];
        var savedInputs = allowFullBodyRot ? new (V3 rootPos, Q4 rootRot, float[] dof)[frameCount] : null;

        V3 startRootPos = ReadV3(mc["m_StartX"]["t"]);
        Q4 startRootRot = RigMath.Normalize(ReadQ4(mc["m_StartX"]["q"]));

        float maxTiltDeg = 0f;
        int streamedHint = 0;
        float prevAbsT = float.NegativeInfinity;
        for (int f = 0; f < frameCount; f++)
        {
            float t = Math.Min(duration, f / bakeRate);
            float absT = startTime + t;

            // Evaluate all curves at absT in O(N) amortized time
            EvaluateStreamed(streamedFrames, absT, curveValues, streamedCount, streamedLatest, streamedHas, ref streamedHint, ref prevAbsT);
            EvaluateDense(denseSamples, denseFrames, denseCount, denseSampleRate, denseBeginTime, absT, curveValues, (int)streamedCount);
            if (constValues.Length > 0)
                Array.Copy(constValues, 0, curveValues, (int)(streamedCount + denseCount), constValues.Length);

            float Val(uint attr, float fallback = 0f) =>
                attrToCurve.TryGetValue(attr, out int ci) && ci >= 0 && ci < curveValues.Length ? curveValues[ci] : fallback;

            V3 rootPos = new(Val(7, startRootPos.x), Val(8, startRootPos.y), Val(9, startRootPos.z));
            Q4 rootRot = RigMath.Normalize(new Q4 { x = Val(10, startRootRot.x), y = Val(11, startRootRot.y), z = Val(12, startRootRot.z), w = Val(13, startRootRot.w) });
            if (attrToCurve.Count == 0 && rootTransformCurve >= 0)
            {
                if (rootTransformAttr == 4 && rootTransformCurve + 2 < curveValues.Length)
                    rootRot = RigMath.Normalize(RigMath.FromUnityEulerDeg(curveValues[rootTransformCurve], curveValues[rootTransformCurve + 1], curveValues[rootTransformCurve + 2]));
                else if (rootTransformAttr == 2 && rootTransformCurve + 3 < curveValues.Length)
                    rootRot = RigMath.Normalize(new Q4 { x = curveValues[rootTransformCurve], y = curveValues[rootTransformCurve + 1], z = curveValues[rootTransformCurve + 2], w = curveValues[rootTransformCurve + 3] });
            }

            var dof = new float[55];
            for (int m = 0; m < 55; m++)
                dof[m] = Val((uint)(42 + m), 0f);

            if (savedInputs != null)
                savedInputs[f] = (rootPos, rootRot, dof);

            frames[f] = EvaluateHumanPoseToRigFrame(av, rootPos, rootRot, startRootPos, dof, useFullBodyRot: allowFullBodyRot, out float frameTiltDeg);
            if (frameTiltDeg > maxTiltDeg) maxTiltDeg = frameTiltDeg;
        }

        bool useFull = allowFullBodyRot && maxTiltDeg >= 20f;
        if (allowFullBodyRot && !useFull && savedInputs != null)
        {
            for (int f = 0; f < frameCount; f++)
            {
                var inp = savedInputs[f];
                frames[f] = EvaluateHumanPoseToRigFrame(av, inp.rootPos, inp.rootRot, startRootPos, inp.dof, useFullBodyRot: false, out _);
            }
        }

        // Disable HasLegData on static-leg / upper-body-only clips so ResolveEmoteLegPose generates dance footwork.
        bool anyLegs = false;
        float minLx = 9f, maxLx = -9f, minLy = 9f, maxLy = -9f, minLz = 9f, maxLz = -9f;
        float minRx = 9f, maxRx = -9f, minRy = 9f, maxRy = -9f, minRz = 9f, maxRz = -9f;
        for (int f = 0; f < frameCount; f++)
        {
            var fr = frames[f];
            if (!fr.HasLegData) continue;
            anyLegs = true;
            if (fr.LFootLocal.x < minLx) minLx = fr.LFootLocal.x;
            if (fr.LFootLocal.x > maxLx) maxLx = fr.LFootLocal.x;
            if (fr.LFootLocal.y < minLy) minLy = fr.LFootLocal.y;
            if (fr.LFootLocal.y > maxLy) maxLy = fr.LFootLocal.y;
            if (fr.LFootLocal.z < minLz) minLz = fr.LFootLocal.z;
            if (fr.LFootLocal.z > maxLz) maxLz = fr.LFootLocal.z;
            if (fr.RFootLocal.x < minRx) minRx = fr.RFootLocal.x;
            if (fr.RFootLocal.x > maxRx) maxRx = fr.RFootLocal.x;
            if (fr.RFootLocal.y < minRy) minRy = fr.RFootLocal.y;
            if (fr.RFootLocal.y > maxRy) maxRy = fr.RFootLocal.y;
            if (fr.RFootLocal.z < minRz) minRz = fr.RFootLocal.z;
            if (fr.RFootLocal.z > maxRz) maxRz = fr.RFootLocal.z;
        }
        if (anyLegs)
        {
            float totalFootSpan = (maxLx - minLx) + (maxLy - minLy) + (maxLz - minLz)
                                + (maxRx - minRx) + (maxRy - minRy) + (maxRz - minRz);
            if (totalFootSpan < 0.10f)
            {
                for (int f = 0; f < frameCount; f++)
                    frames[f].HasLegData = false;
            }
        }

        return new BakedEmoteClip
        {
            Name = clipName,
            Duration = duration,
            SampleRate = bakeRate,
            Loop = loop,
            HasFullBodyRotation = useFull,
            Frames = frames
        };
    }

    private static EmoteFrame EvaluateHumanPoseToRigFrame(AvatarModel av, V3 rootPos, Q4 rootRot, V3 startRootPos, float[] dof, bool useFullBodyRot, out float tiltDeg)
    {
        int n = av.Nodes.Length;
        var localPos = new V3[n];
        var localRot = new Q4[n];
        for (int i = 0; i < n; i++)
        {
            localPos[i] = av.Nodes[i].BindPos;
            localRot[i] = av.Nodes[i].BindRot;
        }

        // Hips (HumanBone[0]) receives RootX relative to HumanScale
        int hipsIdx = av.HumanBoneIndex.Length > 0 ? av.HumanBoneIndex[0] : -1;
        if (hipsIdx >= 0 && hipsIdx < n)
        {
            localPos[hipsIdx] = new V3(
                rootPos.x * av.HumanScale,
                rootPos.y * av.HumanScale,
                rootPos.z * av.HumanScale);
            localRot[hipsIdx] = RigMath.Normalize(RigMath.Mul(rootRot, av.Nodes[hipsIdx].BindRot));
        }

        void Apply3(int humanBone, float mz, float my, float mx)
        {
            if (humanBone < 0 || humanBone >= av.HumanBoneIndex.Length) return;
            int nodeIdx = av.HumanBoneIndex[humanBone];
            if (nodeIdx < 0 || nodeIdx >= n) return;
            int axId = av.Nodes[nodeIdx].AxesId;
            if (axId < 0 || axId >= av.Axes.Length) return;
            var ax = av.Axes[axId];

            float rx = (mx >= 0f ? mx * ax.Max.x : -mx * ax.Min.x) * ax.Sgn.x;
            float ry = (my >= 0f ? my * ax.Max.y : -my * ax.Min.y) * ax.Sgn.y;
            float rz = (mz >= 0f ? mz * ax.Max.z : -mz * ax.Min.z) * ax.Sgn.z;

            Q4 swing = RigMath.Mul(RigMath.FromAxisAngleZ(rz), RigMath.Mul(RigMath.FromAxisAngleY(ry), RigMath.FromAxisAngleX(rx)));
            localRot[nodeIdx] = RigMath.Normalize(RigMath.Mul(ax.PreQ, RigMath.Mul(swing, RigMath.Conjugate(ax.PostQ))));
        }

        // Spine (7) absorbs Chest (3..5) and UpperChest (6..8) when avatar lacks separate Chest bones
        float spZ = Math.Clamp(dof[0] + (av.HumanBoneIndex[8] < 0 ? dof[3] * 0.7f : 0f) + (av.HumanBoneIndex[9] < 0 ? dof[6] * 0.5f : 0f), -1.2f, 1.2f);
        float spY = Math.Clamp(dof[1] + (av.HumanBoneIndex[8] < 0 ? dof[4] * 0.7f : 0f) + (av.HumanBoneIndex[9] < 0 ? dof[7] * 0.5f : 0f), -1.2f, 1.2f);
        float spX = Math.Clamp(dof[2] + (av.HumanBoneIndex[8] < 0 ? dof[5] * 0.7f : 0f) + (av.HumanBoneIndex[9] < 0 ? dof[8] * 0.5f : 0f), -1.2f, 1.2f);
        Apply3(7, spZ, spY, spX);
        Apply3(8, dof[3], dof[4], dof[5]);
        Apply3(9, dof[6], dof[7], dof[8]);
        Apply3(10, dof[9], dof[10], dof[11]);   // Neck
        Apply3(11, dof[12], dof[13], dof[14]); // Head

        // Arms & Hands
        Apply3(12, dof[37], dof[38], 0f);      // LeftShoulder
        Apply3(14, dof[39], dof[40], dof[41]); // LeftUpperArm
        Apply3(16, dof[42], 0f, dof[43]);      // LeftForearm
        Apply3(18, dof[44], dof[45], 0f);      // LeftHand

        Apply3(13, dof[46], dof[47], 0f);      // RightShoulder
        Apply3(15, dof[48], dof[49], dof[50]); // RightUpperArm
        Apply3(17, dof[51], 0f, dof[52]);      // RightForearm
        Apply3(19, dof[53], dof[54], 0f);      // RightHand

        // Real Unity Humanoid Legs & Feet for full-body bipedal / My Legs emotes
        Apply3(1, dof[21], dof[22], dof[23]);  // LeftUpperLeg
        Apply3(3, dof[24], 0f, dof[25]);       // LeftLowerLeg
        Apply3(5, dof[26], dof[27], 0f);       // LeftFoot
        Apply3(2, dof[29], dof[30], dof[31]);  // RightUpperLeg
        Apply3(4, dof[32], 0f, dof[33]);       // RightLowerLeg
        Apply3(6, dof[34], dof[35], 0f);       // RightFoot

        // Forward kinematics from ROOT (nodes are topologically sorted parent < child)
        var worldPos = new V3[n];
        var worldRot = new Q4[n];
        for (int i = 0; i < n; i++)
        {
            int p = av.Nodes[i].ParentId;
            if (p < 0)
            {
                worldPos[i] = localPos[i];
                worldRot[i] = localRot[i];
            }
            else
            {
                V3 scaled = new(
                    localPos[i].x * av.Nodes[p].BindScale.x,
                    localPos[i].y * av.Nodes[p].BindScale.y,
                    localPos[i].z * av.Nodes[p].BindScale.z);
                V3 rotOff = RigMath.Rotate(worldRot[p], scaled);
                worldPos[i] = new V3(worldPos[p].x + rotOff.x, worldPos[p].y + rotOff.y, worldPos[p].z + rotOff.z);
                worldRot[i] = RigMath.Normalize(RigMath.Mul(worldRot[p], localRot[i]));
            }
        }

        // Exact mapping from Movement.cs (FortniteEmotes.FollowEmote):
        //   rig.transform.position = spine2.pos - spine2.right / 2.5f
        //   rig.transform.rotation = Quaternion.Euler(0, spine2.euler.y, 0)
        //   leftHand.rot = lHand.rot * Euler(0, 0, 75)
        //   rightHand.rot = rHand.rot * Euler(180, 0, -75)
        //   head.rot = head.rot * Euler(0, 0, 90)
        int spIdx = av.Spine2NodeIndex >= 0 ? av.Spine2NodeIndex : 3;
        V3 spinePos = worldPos[spIdx];
        Q4 spineRot = worldRot[spIdx];
        V3 spineRight = RigMath.Rotate(spineRot, new V3(1f, 0f, 0f));
        V3 rigWorldPos = new(spinePos.x - spineRight.x * 0.4f, spinePos.y - spineRight.y * 0.4f, spinePos.z - spineRight.z * 0.4f);

        Q4 fullBodyRot = RigMath.Normalize(RigMath.Mul(spineRot, RigMath.Conjugate(av.Spine2RestRot)));
        V3 bodyUp = RigMath.Rotate(fullBodyRot, new V3(0f, 1f, 0f));
        tiltDeg = (float)(Math.Acos(Math.Clamp(bodyUp.y, -1f, 1f)) * 180.0 / Math.PI);

        V3 spineFwd = RigMath.ForwardFrom(fullBodyRot);
        float rigYaw = (float)(Math.Atan2(spineFwd.x, spineFwd.z) * 180.0 / Math.PI);
        Q4 yawRot = RigMath.FromYawDeg(rigYaw);

        Q4 rigBodyRot;
        if (useFullBodyRot)
        {
            rigBodyRot = fullBodyRot;
        }
        else
        {
            Q4 rel = RigMath.Normalize(RigMath.Mul(RigMath.Conjugate(yawRot), fullBodyRot));
            // Extract clamped pitch/roll groove (±32°) so Billy Bounce lean & Take The L bounce match Fortnite 1:1
            float sinp = 2f * (rel.w * rel.x - rel.y * rel.z);
            float gPitchRad = Math.Abs(sinp) >= 1f ? MathF.CopySign(MathF.PI * 0.5f, sinp) : MathF.Asin(sinp);
            float sinrCosp = 2f * (rel.w * rel.z + rel.x * rel.y);
            float cosrCosp = 1f - 2f * (rel.x * rel.x + rel.z * rel.z);
            float gRollRad = MathF.Atan2(sinrCosp, cosrCosp);
            float gPitchDeg = Math.Clamp(gPitchRad * (180f / MathF.PI) * 0.35f, -6f, 6f);
            float gRollDeg = Math.Clamp(gRollRad * (180f / MathF.PI) * 0.35f, -6f, 6f);
            rigBodyRot = RigMath.Normalize(RigMath.Mul(yawRot, RigMath.FromUnityEulerDeg(gPitchDeg, 0f, gRollDeg)));
        }
        Q4 invBodyRot = RigMath.Conjugate(rigBodyRot);

        // Anchor offset relative to upright KyleRobot standing Spine2/rig height (~1.53m) and start XZ
        V3 bodyOffset = new(
            rigWorldPos.x - startRootPos.x,
            rigWorldPos.y - 1.53f,
            rigWorldPos.z - startRootPos.z);

        V3 lHandWorld = worldPos[av.LeftHandNodeIndex];
        Q4 lHandWorldRot = RigMath.Mul(worldRot[av.LeftHandNodeIndex], RigMath.FromUnityEulerDeg(0f, 0f, 75f));

        V3 rHandWorld = worldPos[av.RightHandNodeIndex];
        Q4 rHandWorldRot = RigMath.Mul(worldRot[av.RightHandNodeIndex], RigMath.FromUnityEulerDeg(180f, 0f, -75f));

        Q4 headWorldRot = RigMath.Mul(worldRot[av.HeadNodeIndex], RigMath.FromUnityEulerDeg(0f, 0f, 90f));

        // Convert hands & head into VRRig local coordinates (what PackHandPosRotForNetwork & PackQuaternionForNetwork expect)
        V3 ToLocalHand(V3 wp)
        {
            V3 d = new(wp.x - rigWorldPos.x, wp.y - rigWorldPos.y, wp.z - rigWorldPos.z);
            V3 l = RigMath.Rotate(invBodyRot, d);
            return new V3(
                Math.Clamp(l.x, -1.8f, 1.8f),
                Math.Clamp(l.y, -1.8f, 1.8f),
                Math.Clamp(l.z, -1.8f, 1.8f));
        }

        bool hasLegData = false;
        V3 legHipsOffset = default;
        V3 lFootLocal = new(0.17f, 0.70f, 0.04f);
        V3 rFootLocal = new(-0.17f, 0.70f, 0.04f);
        float lFootPitchDeg = 0f;
        float rFootPitchDeg = 0f;
        float legHipRollDeg = 0f;
        float legHipYawDeg = 0f;

        if (av.LeftFootNodeIndex >= 0 && av.LeftFootNodeIndex < n &&
            av.RightFootNodeIndex >= 0 && av.RightFootNodeIndex < n)
        {
            V3 hipsWorld = (av.HipsNodeIndex >= 0 && av.HipsNodeIndex < n)
                ? worldPos[av.HipsNodeIndex]
                : new V3(rigWorldPos.x, rigWorldPos.y - 0.55f, rigWorldPos.z);
            float humanLegLen = Math.Max(0.55f, av.StartHipsY - 0.08f);
            float legScale = 0.82f / humanLegLen;

            V3 lFootWorld = worldPos[av.LeftFootNodeIndex];
            V3 rFootWorld = worldPos[av.RightFootNodeIndex];

            // Project feet against upright yaw (not tilted torso) so Billy Bounce lean-back never skews legs.
            Q4 legRefInv = useFullBodyRot ? invBodyRot : RigMath.Conjugate(yawRot);
            V3 dL = RigMath.Rotate(legRefInv, new V3(lFootWorld.x - hipsWorld.x, lFootWorld.y - hipsWorld.y, lFootWorld.z - hipsWorld.z));
            V3 dR = RigMath.Rotate(legRefInv, new V3(rFootWorld.x - hipsWorld.x, rFootWorld.y - hipsWorld.y, rFootWorld.z - hipsWorld.z));
            dL = new V3(dL.x * legScale, dL.y * legScale, dL.z * legScale);
            dR = new V3(dR.x * legScale, dR.y * legScale, dR.z * legScale);

            // Map upright upper-body local space (+X=right, +Y=up, +Z=fwd) into Rz(180°) flipped leg-bot space (+X=left, +Y=down, +Z=fwd)
            lFootLocal = new V3(
                Math.Clamp(-dL.x, -0.62f, 0.62f),
                Math.Clamp(-dL.y, 0.06f, 0.88f),
                Math.Clamp(dL.z, -0.62f, 0.68f));
            rFootLocal = new V3(
                Math.Clamp(-dR.x, -0.62f, 0.62f),
                Math.Clamp(-dR.y, 0.06f, 0.88f),
                Math.Clamp(dR.z, -0.62f, 0.68f));

            float hipsY = (av.HipsNodeIndex >= 0 && av.HipsNodeIndex < n) ? worldPos[av.HipsNodeIndex].y : av.StartHipsY;
            legHipsOffset = new V3(0f, Math.Clamp(hipsY - av.StartHipsY, -0.28f, 0.35f), 0f);
            legHipRollDeg = Math.Clamp((dL.y - dR.y) * 35f, -18f, 18f);
            legHipYawDeg = Math.Clamp((dL.z - dR.z) * 28f, -24f, 24f);
            lFootPitchDeg = Math.Clamp((0.62f - lFootLocal.y) * 58f + Math.Max(0f, lFootLocal.z - 0.10f) * 65f, -30f, 52f);
            rFootPitchDeg = Math.Clamp((0.62f - rFootLocal.y) * 58f + Math.Max(0f, rFootLocal.z - 0.10f) * 65f, -30f, 52f);
            hasLegData = float.IsFinite(lFootLocal.x) && float.IsFinite(lFootLocal.y) && float.IsFinite(lFootLocal.z)
                      && float.IsFinite(rFootLocal.x) && float.IsFinite(rFootLocal.y) && float.IsFinite(rFootLocal.z);
        }

        return new EmoteFrame
        {
            BodyOffset = bodyOffset,
            BodyRot = rigBodyRot,
            HeadRot = RigMath.Normalize(RigMath.Mul(invBodyRot, headWorldRot)),
            LHandPos = ToLocalHand(lHandWorld),
            LHandRot = RigMath.Normalize(RigMath.Mul(invBodyRot, lHandWorldRot)),
            RHandPos = ToLocalHand(rHandWorld),
            RHandRot = RigMath.Normalize(RigMath.Mul(invBodyRot, rHandWorldRot)),
            HasLegData = hasLegData,
            LegHipsOffset = legHipsOffset,
            LFootLocal = lFootLocal,
            RFootLocal = rFootLocal,
            LFootPitchDeg = lFootPitchDeg,
            RFootPitchDeg = rFootPitchDeg,
            LegHipRollDeg = legHipRollDeg,
            LegHipYawDeg = legHipYawDeg
        };
    }

    private static List<StreamedKeyframe> ParseStreamedClip(AssetTypeValueField dataArr)
    {
        var frames = new List<StreamedKeyframe>();
        var children = dataArr.Children;
        int i = 0;
        while (i + 1 < children.Count)
        {
            float time = BitConverter.Int32BitsToSingle((int)children[i++].AsUInt);
            int count = (int)children[i++].AsUInt;
            if (count < 0 || i + count * 5 > children.Count) break;

            var kf = new StreamedKeyframe { Time = time };
            for (int c = 0; c < count; c++)
            {
                uint curveIdx = children[i++].AsUInt;
                float c0 = BitConverter.Int32BitsToSingle((int)children[i++].AsUInt);
                float c1 = BitConverter.Int32BitsToSingle((int)children[i++].AsUInt);
                float c2 = BitConverter.Int32BitsToSingle((int)children[i++].AsUInt);
                float c3 = BitConverter.Int32BitsToSingle((int)children[i++].AsUInt);
                kf.Curves.Add((curveIdx, c0, c1, c2, c3));
            }
            if (!float.IsInfinity(time))
                frames.Add(kf);
        }
        return frames;
    }

    private static void EvaluateStreamed(
        List<StreamedKeyframe> frames,
        float t,
        float[] output,
        uint streamedCount,
        (float time, float c0, float c1, float c2, float c3)[] latest,
        bool[] has,
        ref int hint,
        ref float prevT)
    {
        if (streamedCount == 0 || frames.Count == 0) return;

        if (t < prevT)
        {
            hint = 0;
            Array.Clear(has, 0, has.Length);
        }
        prevT = t;

        while (hint < frames.Count)
        {
            var kf = frames[hint];
            if (kf.Time > t && hint > 0) break;
            var curves = kf.Curves;
            for (int c = 0; c < curves.Count; c++)
            {
                var item = curves[c];
                if (item.CurveIndex < streamedCount)
                {
                    latest[item.CurveIndex] = (kf.Time, item.C0, item.C1, item.C2, item.C3);
                    has[item.CurveIndex] = true;
                }
            }
            hint++;
        }

        for (int i = 0; i < streamedCount; i++)
        {
            if (!has[i]) continue;
            var l = latest[i];
            float dt = Math.Max(0f, t - l.time);
            output[i] = ((l.c0 * dt + l.c1) * dt + l.c2) * dt + l.c3;
        }
    }

    private static void EvaluateDense(float[] samples, int frameCount, uint curveCount, float sampleRate, float beginTime, float t, float[] output, int outOffset)
    {
        if (curveCount == 0 || frameCount <= 0 || samples.Length == 0) return;

        float rel = (t - beginTime) * sampleRate;
        int f0 = Math.Clamp((int)Math.Floor(rel), 0, frameCount - 1);
        int f1 = Math.Clamp(f0 + 1, 0, frameCount - 1);
        float frac = Math.Clamp(rel - f0, 0f, 1f);

        int base0 = f0 * (int)curveCount;
        int base1 = f1 * (int)curveCount;
        for (int c = 0; c < curveCount; c++)
        {
            if (base0 + c >= samples.Length || base1 + c >= samples.Length) break;
            float v0 = samples[base0 + c];
            float v1 = samples[base1 + c];
            output[outOffset + c] = v0 + (v1 - v0) * frac;
        }
    }

    private static V3 ReadV3(AssetTypeValueField f) => new(f["x"].AsFloat, f["y"].AsFloat, f["z"].AsFloat);
    private static Q4 ReadQ4(AssetTypeValueField f) => new() { x = f["x"].AsFloat, y = f["y"].AsFloat, z = f["z"].AsFloat, w = f["w"].AsFloat };
}

/// <summary>
/// Shared start barrier so all bots' emote animations and MicPipeline emote audio launch at the exact same timestamp.
/// </summary>
public static class EmoteSyncClock
{
    private static readonly object gate = new();
    private static int activeSeq = -1;
    private static int activeEmoteIndex = -1;
    private static bool isReady;
    private static double startAt;

    public static void BeginSync(int emoteSeq, int emoteIndex)
    {
        lock (gate)
        {
            activeSeq = emoteSeq;
            activeEmoteIndex = emoteIndex;
            isReady = false;
            startAt = 0.0;
        }
    }

    public static void CommitStart(int emoteSeq, int emoteIndex, double syncStartAt)
    {
        lock (gate)
        {
            if (activeSeq == emoteSeq && activeEmoteIndex == emoteIndex)
            {
                isReady = true;
                startAt = syncStartAt;
            }
        }
    }

    public static void Clear()
    {
        lock (gate)
        {
            activeSeq = -1;
            activeEmoteIndex = -1;
            isReady = false;
            startAt = 0.0;
        }
    }

    public static bool TryGetState(int emoteSeq, int emoteIndex, out bool preparing, out bool ready, out double syncStartAt)
    {
        lock (gate)
        {
            if (activeSeq == emoteSeq && activeEmoteIndex == emoteIndex)
            {
                preparing = !isReady;
                ready = isReady;
                syncStartAt = startAt;
                return true;
            }
            preparing = false;
            ready = false;
            syncStartAt = 0.0;
            return false;
        }
    }
}

public static class EmoteAudioPlayer
{
    private const int SamplingRate = 24000;
    private const int FrameSamples = 1440;
    private const int MaxFrameBytes = 1275;

    private static readonly object gate = new();
    public static int CurrentEmoteIndex { get; private set; } = -1;

    /// <summary>
    /// Pre-bakes the emote animation and decodes its audio BEFORE committing one shared start timestamp,
    /// so every bot starts moving and emitting audio in exact lockstep.
    /// </summary>
    public static void PlaySynced(int emoteSeq, int emoteIndex, bool withAudio, float volume, float speed, Func<bool> shouldCancel = null)
    {
        if (shouldCancel != null && shouldCancel())
            return;

        EmoteSyncClock.BeginSync(emoteSeq, emoteIndex);
        StopAudioOnly();

        if (emoteIndex < 0 || emoteIndex >= FortniteEmoteCatalog.All.Count)
        {
            EmoteSyncClock.Clear();
            return;
        }

        // Pre-bake animation and decode audio before releasing the shared start barrier.
        try
        {
            _ = FortniteEmoteLibrary.GetBakedClip(emoteIndex);
        }
        catch (Exception ex)
        {
            Log.Write($"[emote] bake error for index {emoteIndex}: {ex.Message}");
        }

        float[] pcm = null;
        if (withAudio)
        {
            try
            {
                pcm = FortniteEmoteLibrary.GetAudioPcm24k(emoteIndex);
            }
            catch (Exception ex)
            {
                Log.Write($"[emote] audio decode error for index {emoteIndex}: {ex.Message}");
            }
            if (pcm == null || pcm.Length == 0)
                Log.Write($"[emote] audio unavailable for index {emoteIndex}");
        }

        lock (gate)
        {
            if (shouldCancel != null && shouldCancel())
                return;

            double syncStart = Clock.Now + 0.030;
            EmoteSyncClock.CommitStart(emoteSeq, emoteIndex, syncStart);

            if (pcm != null && pcm.Length > 0)
            {
                var def = FortniteEmoteCatalog.All[emoteIndex];
                CurrentEmoteIndex = emoteIndex;
                MicPipeline.SetEmoteAudioSource(pcm, def.Loop, volume, speed, syncStartAt: syncStart);
            }
        }
    }

    public static void Play(int emoteIndex, float volume, float speed)
    {
        StopAudioOnly();

        float[] pcm = FortniteEmoteLibrary.GetAudioPcm24k(emoteIndex);
        if (pcm == null || pcm.Length == 0)
        {
            Log.Write($"[emote] audio unavailable for index {emoteIndex}");
            return;
        }

        var def = FortniteEmoteCatalog.All[emoteIndex];
        lock (gate)
            CurrentEmoteIndex = emoteIndex;

        MicPipeline.SetEmoteAudioSource(pcm, def.Loop, volume, speed, syncStartAt: Clock.Now + 0.025);
    }

    private static void StopAudioOnly()
    {
        lock (gate)
            CurrentEmoteIndex = -1;
        MicPipeline.ClearEmoteAudioSource();
    }

    public static void Stop()
    {
        EmoteSyncClock.Clear();
        StopAudioOnly();
    }

    public static int TestEncodeFrames(int emoteIndex, int maxFrames = 60)
    {
        float[] pcm = FortniteEmoteLibrary.GetAudioPcm24k(emoteIndex);
        if (pcm == null || pcm.Length == 0) return 0;

        var encoder = new OpusEncoder(SamplingRate, 1, OpusApplication.OPUS_APPLICATION_AUDIO)
        {
            Bitrate = 24000
        };
        var frame = new short[FrameSamples];
        var outBuf = new byte[MaxFrameBytes];
        int encoded = 0;

        for (int off = 0; off + FrameSamples <= pcm.Length && encoded < maxFrames; off += FrameSamples)
        {
            for (int i = 0; i < FrameSamples; i++)
                frame[i] = (short)Math.Clamp(pcm[off + i] * 32767f, short.MinValue, short.MaxValue);
            int len = encoder.Encode(frame.AsSpan(), FrameSamples, outBuf.AsSpan(), MaxFrameBytes);
            if (len > 0) encoded++;
        }
        return encoded;
    }
}
