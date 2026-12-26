using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NLayer;
using NVorbis;

namespace BotEngine;

public sealed class SoundboardEntry
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Root";
    public string RelativePath { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string Extension { get; set; } = "";
    public long SizeBytes { get; set; }
}

public sealed class SoundboardConfig
{
    public string FolderPath { get; set; } = "";
    public bool Loop { get; set; }
    public bool Overlap { get; set; }
    public float Volume { get; set; } = 1.0f;
    public float Speed { get; set; } = 1.0f;
    public bool HearLocally { get; set; }
}

/// <summary>
/// Manages a configurable Sounds folder (.mp3,.wav,.ogg,.aiff/.aif) with subfolder categories,
/// live FileSystemWatcher updates, cached 24 kHz mono PCM decoding, and optional local speaker preview.
/// </summary>
public static class SoundboardLibrary
{
    public const int TargetSampleRate = 24000;
    private const int MaxDecodedSamples = 14_400_000; // 10 min @ 24 kHz
    private static readonly HashSet<string> SupportedExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".aiff", ".aif"
    };

    private static readonly object gate = new();
    private static readonly Dictionary<string, (DateTime mtime, float[] pcm)> pcmCache = new(StringComparer.OrdinalIgnoreCase);
    private static List<SoundboardEntry> entries = new();
    private static string configPath = "";
    private static string baseDir = "";
    private static SoundboardConfig config = new();
    private static FileSystemWatcher watcher;
    private static System.Threading.Timer debounceTimer;
    private static int playGen;
    private static string nowPlayingName = "";

    public static event Action CatalogChanged;

    public static List<SoundboardEntry> GetEntriesSnapshot()
    {
        lock (gate) return new List<SoundboardEntry>(entries);
    }

    public static SoundboardConfig Config
    {
        get { lock (gate) return new SoundboardConfig { FolderPath = config.FolderPath, Loop = config.Loop, Overlap = config.Overlap, Volume = config.Volume, Speed = config.Speed, HearLocally = config.HearLocally }; }
    }

    public static string FolderPath
    {
        get { lock (gate) return config.FolderPath; }
    }

    public static string NowPlayingName
    {
        get
        {
            string active = MicPipeline.ActiveSoundboardName;
            if (!string.IsNullOrEmpty(active)) return active;
            lock (gate) return nowPlayingName;
        }
    }

    public static void Initialize(string appBaseDir)
    {
        lock (gate)
        {
            baseDir = string.IsNullOrWhiteSpace(appBaseDir) ? AppContext.BaseDirectory : appBaseDir;
            configPath = Path.Combine(baseDir, "soundboard.json");
            config = LoadConfigLocked(configPath, baseDir);
            EnsureFolderExists(config.FolderPath);
            MicPipeline.SoundboardVolume = Math.Clamp(config.Volume, 0f, 2.5f);
            MicPipeline.SoundboardSpeed = Math.Clamp(config.Speed, 0.4f, 2.5f);
            MicPipeline.SoundboardLoop = config.Loop;
            MicPipeline.SoundboardOverlap = config.Overlap;
        }
        Refresh();
        RestartWatcher();
    }

    public static void SetFolder(string newFolder)
    {
        if (string.IsNullOrWhiteSpace(newFolder)) return;
        string full = Path.GetFullPath(newFolder.Trim());
        EnsureFolderExists(full);
        lock (gate)
        {
            config.FolderPath = full;
            pcmCache.Clear();
            SaveConfigLocked();
        }
        Refresh();
        RestartWatcher();
    }

    public static void UpdateSettings(float? volume = null, float? speed = null, bool? loop = null, bool? overlap = null, bool? hearLocally = null, bool save = true)
    {
        lock (gate)
        {
            if (volume.HasValue) config.Volume = Math.Clamp(volume.Value, 0.05f, 2.5f);
            if (speed.HasValue) config.Speed = Math.Clamp(speed.Value, 0.4f, 2.5f);
            if (loop.HasValue) config.Loop = loop.Value;
            if (overlap.HasValue) config.Overlap = overlap.Value;
            if (hearLocally.HasValue) config.HearLocally = hearLocally.Value;

            MicPipeline.SoundboardVolume = config.Volume;
            MicPipeline.SoundboardSpeed = config.Speed;
            MicPipeline.SoundboardLoop = config.Loop;
            MicPipeline.SoundboardOverlap = config.Overlap;
            if (save) SaveConfigLocked();
        }
    }

    public static SoundboardEntry[] GetSnapshot()
    {
        lock (gate) return entries.ToArray();
    }

    public static string[] GetCategories()
    {
        lock (gate)
        {
            return entries.Select(e => e.Category)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => string.Equals(c, "Root", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public static void Refresh()
    {
        string folder;
        lock (gate) folder = config.FolderPath;
        if (string.IsNullOrWhiteSpace(folder)) return;

        EnsureFolderExists(folder);
        var scanned = ScanDirectoryInternal(folder);

        // Also include built-in MP3s self-extracted from BotEngine.exe (without duplicating user files)
        // plus any user audio dropped into BananaBotMenu\Sounds.
        var extraDirs = new List<string>();
        string bundledSoundsDir = EmbeddedAssets.GetBundledSoundsDir();
        if (!string.IsNullOrEmpty(bundledSoundsDir)) extraDirs.Add(bundledSoundsDir);
        try { extraDirs.Add(Path.Combine(baseDir, "BananaBotMenu", "Sounds")); } catch { }
        try { extraDirs.Add(Path.Combine(baseDir, "..", "BananaBotMenu", "Sounds")); } catch { }
        try
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(pf86))
                extraDirs.Add(Path.Combine(pf86, "Steam", "steamapps", "common", "Gorilla Tag", "BananaBotMenu", "Sounds"));
        }
        catch { }

        string normUser = "";
        try { normUser = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); } catch { }
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(normUser)) seenDirs.Add(normUser);
        var seenRel = new HashSet<string>(scanned.Select(e => e.RelativePath), StringComparer.OrdinalIgnoreCase);
        bool mergedAny = false;

        foreach (string rawDir in extraDirs)
        {
            if (string.IsNullOrWhiteSpace(rawDir) || !Directory.Exists(rawDir)) continue;
            string normExtra;
            try { normExtra = Path.GetFullPath(rawDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch { continue; }
            if (!seenDirs.Add(normExtra)) continue;

            foreach (var be in ScanDirectoryInternal(normExtra))
            {
                if (seenRel.Add(be.RelativePath))
                {
                    scanned.Add(be);
                    mergedAny = true;
                }
            }
        }

        if (mergedAny)
        {
            scanned = scanned
                .OrderBy(e => string.Equals(e.Category, "Root", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (int i = 0; i < scanned.Count; i++)
                scanned[i].Index = i;
        }

        lock (gate)
        {
            entries = scanned;
            var livePaths = new HashSet<string>(scanned.Select(e => e.FullPath), StringComparer.OrdinalIgnoreCase);
            foreach (var k in pcmCache.Keys.Where(k => !livePaths.Contains(k)).ToList())
                pcmCache.Remove(k);
        }
        try { CatalogChanged?.Invoke(); } catch { }
    }

    internal static List<SoundboardEntry> ScanDirectoryForTest(string folder) => ScanDirectoryInternal(folder);

    private static List<SoundboardEntry> ScanDirectoryInternal(string folder)
    {
        var list = new List<SoundboardEntry>();
        if (!Directory.Exists(folder)) return list;

        string[] files;
        try { files = Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories); }
        catch { return list; }

        var raw = new List<SoundboardEntry>(files.Length);
        foreach (string file in files)
        {
            string ext = Path.GetExtension(file);
            if (!SupportedExts.Contains(ext)) continue;

            string rel = Path.GetRelativePath(folder, file).Replace('\\', '/');
            int slash = rel.LastIndexOf('/');
            string cat = slash > 0 ? rel.Substring(0, slash) : "Root";
            string name = Path.GetFileNameWithoutExtension(file).Replace('_', ' ').Trim();
            if (string.IsNullOrEmpty(name)) name = Path.GetFileName(file);
            long size = 0;
            try { size = new FileInfo(file).Length; } catch { }

            raw.Add(new SoundboardEntry
            {
                Name = name,
                Category = cat,
                RelativePath = rel,
                FullPath = file,
                Extension = ext.TrimStart('.').ToUpperInvariant(),
                SizeBytes = size
            });
        }

        var sorted = raw
            .OrderBy(e => string.Equals(e.Category, "Root", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (int i = 0; i < sorted.Count; i++)
            sorted[i].Index = i;
        return sorted;
    }

    public static float[] DecodeTo24kMono(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
            return Array.Empty<float>();

        DateTime mtime = DateTime.MinValue;
        try { mtime = File.GetLastWriteTimeUtc(fullPath); } catch { }
        lock (gate)
        {
            if (pcmCache.TryGetValue(fullPath, out var cached) && cached.mtime == mtime && cached.pcm != null)
                return cached.pcm;
        }

        string ext = Path.GetExtension(fullPath).ToLowerInvariant();
        float[] mono;
        int srcRate;
        switch (ext)
        {
            case ".mp3":
                mono = DecodeMp3(fullPath, out srcRate);
                break;
            case ".ogg":
                mono = DecodeOgg(fullPath, out srcRate);
                break;
            case ".wav":
                mono = DecodeWav(fullPath, out srcRate);
                break;
            case ".aiff":
            case ".aif":
                mono = DecodeAiff(fullPath, out srcRate);
                break;
            default:
                return Array.Empty<float>();
        }

        if (mono == null || mono.Length == 0 || srcRate <= 0)
            return Array.Empty<float>();

        float[] resampled = srcRate == TargetSampleRate ? mono : ResampleLinear(mono, srcRate, TargetSampleRate);
        if (resampled.Length > MaxDecodedSamples)
            Array.Resize(ref resampled, MaxDecodedSamples);

        for (int i = 0; i < resampled.Length; i++)
        {
            float v = resampled[i];
            resampled[i] = float.IsFinite(v) ? Math.Clamp(v, -1f, 1f) : 0f;
        }

        lock (gate)
            pcmCache[fullPath] = (mtime, resampled);
        return resampled;
    }

    private static float[] DecodeMp3(string path, out int sampleRate)
    {
        using var mp3 = new MpegFile(path);
        sampleRate = mp3.SampleRate;
        int channels = Math.Max(1, mp3.Channels);
        var buf = new float[8192 * channels];
        var mono = new List<float>(sampleRate * 4);
        int read;
        while ((read = mp3.ReadSamples(buf, 0, buf.Length)) > 0)
        {
            int frames = read / channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                int off = f * channels;
                for (int c = 0; c < channels; c++) sum += buf[off + c];
                mono.Add(sum / channels);
            }
            if ((long)mono.Count * TargetSampleRate / Math.Max(1, sampleRate) > MaxDecodedSamples) break;
        }
        return mono.ToArray();
    }

    private static float[] DecodeOgg(string path, out int sampleRate)
    {
        using var vorbis = new VorbisReader(path);
        sampleRate = vorbis.SampleRate;
        int channels = Math.Max(1, vorbis.Channels);
        var buf = new float[8192 * channels];
        var mono = new List<float>(sampleRate * 4);
        int read;
        while ((read = vorbis.ReadSamples(buf, 0, buf.Length)) > 0)
        {
            int frames = read / channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                int off = f * channels;
                for (int c = 0; c < channels; c++) sum += buf[off + c];
                mono.Add(sum / channels);
            }
            if ((long)mono.Count * TargetSampleRate / Math.Max(1, sampleRate) > MaxDecodedSamples) break;
        }
        return mono.ToArray();
    }

    private static float[] DecodeWav(string path, out int sampleRate)
    {
        using var reader = new WaveFileReader(path);
        return ReadSampleProvider(reader.ToSampleProvider(), out sampleRate);
    }

    private static float[] DecodeAiff(string path, out int sampleRate)
    {
        using var reader = new AiffFileReader(path);
        return ReadSampleProvider(reader.ToSampleProvider(), out sampleRate);
    }

    private static float[] ReadSampleProvider(ISampleProvider sp, out int sampleRate)
    {
        sampleRate = sp.WaveFormat.SampleRate;
        int channels = Math.Max(1, sp.WaveFormat.Channels);
        var buf = new float[8192 * channels];
        var mono = new List<float>(sampleRate * 4);
        int read;
        while ((read = sp.Read(buf, 0, buf.Length)) > 0)
        {
            int frames = read / channels;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                int off = f * channels;
                for (int c = 0; c < channels; c++) sum += buf[off + c];
                mono.Add(sum / channels);
            }
            if ((long)mono.Count * TargetSampleRate / Math.Max(1, sampleRate) > MaxDecodedSamples) break;
        }
        return mono.ToArray();
    }

    private static float[] ResampleLinear(float[] src, int srcRate, int dstRate)
    {
        double ratio = (double)srcRate / dstRate;
        int dstLen = (int)Math.Min(MaxDecodedSamples, Math.Max(1, Math.Round(src.Length / ratio)));
        var dst = new float[dstLen];
        for (int i = 0; i < dstLen; i++)
        {
            double pos = i * ratio;
            int i0 = (int)pos;
            if (i0 >= src.Length - 1) { dst[i] = src[src.Length - 1]; continue; }
            float frac = (float)(pos - i0);
            dst[i] = src[i0] + (src[i0 + 1] - src[i0]) * frac;
        }
        return dst;
    }

    public static bool PlayIndex(
        int index,
        float? volume = null,
        float? speed = null,
        bool? loop = null,
        bool? overlap = null,
        bool? hearLocally = null,
        Action<string> onError = null,
        Action onStarted = null)
    {
        SoundboardEntry entry;
        SoundboardConfig cfg;
        lock (gate)
        {
            entry = entries.FirstOrDefault(e => e.Index == index);
            if (entry == null) return false;
            cfg = new SoundboardConfig
            {
                Volume = volume.HasValue ? Math.Clamp(volume.Value, 0.05f, 2.5f) : config.Volume,
                Speed = speed.HasValue ? Math.Clamp(speed.Value, 0.4f, 2.5f) : config.Speed,
                Loop = loop ?? config.Loop,
                Overlap = overlap ?? config.Overlap,
                HearLocally = hearLocally ?? config.HearLocally
            };
        }

        int gen = Interlocked.Increment(ref playGen);
        Task.Run(() =>
        {
            try
            {
                float[] pcm = DecodeTo24kMono(entry.FullPath);
                if (pcm == null || pcm.Length == 0)
                {
                    onError?.Invoke($"Could not decode '{entry.Name}' ({entry.Extension}).");
                    return;
                }
                if (!cfg.Overlap && Volatile.Read(ref playGen) != gen) return;

                lock (gate) nowPlayingName = entry.Name;
                MicPipeline.PlaySoundboard(pcm, entry.Name, cfg.Loop, cfg.Overlap, cfg.Volume, cfg.Speed);
                MicPipeline.AnnounceAll();
                if (cfg.HearLocally)
                    SoundboardLocalOut.Play(pcm, cfg.Volume, cfg.Speed, cfg.Loop, cfg.Overlap);
                onStarted?.Invoke();
            }
            catch (Exception ex)
            {
                onError?.Invoke($"Soundboard error playing '{entry.Name}': {ex.Message}");
            }
        });
        return true;
    }

    public static void StopAll()
    {
        Interlocked.Increment(ref playGen);
        lock (gate) nowPlayingName = "";
        MicPipeline.StopSoundboard();
        SoundboardLocalOut.Stop();
    }

    public static string BuildMenuCatalogJson()
    {
        bool needInit;
        lock (gate) needInit = string.IsNullOrEmpty(baseDir);
        if (needInit) Initialize(AppContext.BaseDirectory);
        lock (gate)
            return BuildMenuCatalogJsonInternal(entries, config, NowPlayingName);
    }

    internal static string BuildMenuCatalogJsonForTest(List<SoundboardEntry> list, SoundboardConfig cfg, string playing = "")
        => BuildMenuCatalogJsonInternal(list, cfg ?? new SoundboardConfig(), playing ?? "");

    private static string BuildMenuCatalogJsonInternal(List<SoundboardEntry> list, SoundboardConfig cfg, string playing)
    {
        var payload = new
        {
            t = "soundboard",
            sIdx = list.Select(e => e.Index).ToArray(),
            sCat = list.Select(e => e.Category).ToArray(),
            sName = list.Select(e => e.Name).ToArray(),
            sPlaying = playing ?? "",
            sLoop = cfg.Loop,
            sOverlap = cfg.Overlap,
            sVol = cfg.Volume,
            sSpd = cfg.Speed,
            sFolder = cfg.FolderPath ?? ""
        };
        return JsonSerializer.Serialize(payload);
    }

    public static void Dispose()
    {
        StopAll();
        lock (gate)
        {
            try { debounceTimer?.Dispose(); } catch { }
            debounceTimer = null;
            try { watcher?.Dispose(); } catch { }
            watcher = null;
        }
    }

    private static void RestartWatcher()
    {
        lock (gate)
        {
            try { watcher?.Dispose(); } catch { }
            watcher = null;
            if (string.IsNullOrWhiteSpace(config.FolderPath) || !Directory.Exists(config.FolderPath)) return;
            try
            {
                var w = new FileSystemWatcher(config.FolderPath)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                FileSystemEventHandler onFs = (_, _) => ScheduleRefresh();
                RenamedEventHandler onRen = (_, _) => ScheduleRefresh();
                w.Created += onFs;
                w.Deleted += onFs;
                w.Changed += onFs;
                w.Renamed += onRen;
                w.Error += (_, _) => { };
                w.EnableRaisingEvents = true;
                watcher = w;
            }
            catch { }
        }
    }

    private static void ScheduleRefresh()
    {
        lock (gate)
        {
            if (debounceTimer == null)
                debounceTimer = new System.Threading.Timer(_ => Refresh(), null, 250, Timeout.Infinite);
            else
                debounceTimer.Change(250, Timeout.Infinite);
        }
    }

    private static void EnsureFolderExists(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                string readme = Path.Combine(folder, "README_Put_Sounds_Here.txt");
                if (!File.Exists(readme))
                {
                    File.WriteAllText(readme,
                        "Drop .mp3, .wav, .ogg, or .aiff sound files into this folder!\r\n" +
                        "Subfolders become categories in both BotEngine GUI and the in-game Sounds tab.\r\n" +
                        "Changes are detected automatically.\r\n");
                }
            }
        }
        catch { }
    }

    private static SoundboardConfig LoadConfigLocked(string path, string appBase)
    {
        string defaultDir = Path.Combine(appBase, "Sounds");
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<SoundboardConfig>(File.ReadAllText(path));
                if (loaded != null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.FolderPath))
                        loaded.FolderPath = defaultDir;
                    loaded.Volume = Math.Clamp(loaded.Volume <= 0f ? 1f : loaded.Volume, 0.05f, 2.5f);
                    loaded.Speed = Math.Clamp(loaded.Speed <= 0f ? 1f : loaded.Speed, 0.4f, 2.5f);
                    return loaded;
                }
            }
        }
        catch { }
        return new SoundboardConfig { FolderPath = defaultDir, Volume = 1.0f, Speed = 1.0f };
    }

    private static void SaveConfigLocked()
    {
        if (string.IsNullOrWhiteSpace(configPath)) return;
        try
        {
            string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(configPath, json);
        }
        catch { }
    }
}

/// <summary>Optional local Windows speaker preview for soundboard clips using winmm.dll waveOut.</summary>
internal static class SoundboardLocalOut
{
    private const uint WAVE_MAPPER = 0xFFFFFFFF;
    private const int SampleRate = SoundboardLibrary.TargetSampleRate;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveOutOpen(out IntPtr phwo, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(IntPtr hwo);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(IntPtr hwo);

    private static readonly object gate = new();
    private static readonly List<ActivePlayback> active = new();

    private sealed class ActivePlayback
    {
        public IntPtr Handle;
        public IntPtr HdrPtr;
        public IntPtr DataPtr;
        public CancellationTokenSource Cts = new();
    }

    public static void Play(float[] pcm24k, float volume, float speed, bool loop, bool overlap)
    {
        if (pcm24k == null || pcm24k.Length == 0) return;
        if (!overlap) Stop();

        float spd = Math.Clamp(speed, 0.4f, 2.5f);
        float vol = Math.Clamp(volume, 0f, 2.5f);
        int outLen = Math.Max(1, (int)Math.Round(pcm24k.Length / spd));
        outLen = Math.Min(outLen, SampleRate * 180); // Cap local preview at 3 min
        var pcmBytes = new byte[outLen * 2];
        for (int i = 0; i < outLen; i++)
        {
            double pos = i * spd;
            int i0 = Math.Min((int)pos, pcm24k.Length - 1);
            short s = (short)Math.Clamp((int)Math.Round(pcm24k[i0] * vol * 32767f), short.MinValue, short.MaxValue);
            pcmBytes[i * 2] = (byte)(s & 0xFF);
            pcmBytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        var fmt = new WAVEFORMATEX
        {
            wFormatTag = 1,
            nChannels = 1,
            nSamplesPerSec = SampleRate,
            nAvgBytesPerSec = SampleRate * 2,
            nBlockAlign = 2,
            wBitsPerSample = 16,
            cbSize = 0
        };

        var pb = new ActivePlayback();
        try
        {
            uint rc = waveOutOpen(out pb.Handle, WAVE_MAPPER, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
            if (rc != 0 || pb.Handle == IntPtr.Zero) return;

            pb.DataPtr = Marshal.AllocHGlobal(pcmBytes.Length);
            Marshal.Copy(pcmBytes, 0, pb.DataPtr, pcmBytes.Length);

            uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
            var hdr = new WAVEHDR
            {
                lpData = pb.DataPtr,
                dwBufferLength = (uint)pcmBytes.Length,
                dwFlags = loop ? 0x00000004u | 0x00000008u : 0u, // WHDR_BEGINLOOP | WHDR_ENDLOOP
                dwLoops = loop ? 0xFFFFFFFFu : 0u
            };
            pb.HdrPtr = Marshal.AllocHGlobal((int)hdrSize);
            Marshal.StructureToPtr(hdr, pb.HdrPtr, false);

            waveOutPrepareHeader(pb.Handle, pb.HdrPtr, hdrSize);
            waveOutWrite(pb.Handle, pb.HdrPtr, hdrSize);

            lock (gate) active.Add(pb);

            if (!loop)
            {
                int ms = Math.Clamp((int)(outLen * 1000.0 / SampleRate) + 250, 200, 185000);
                _ = Task.Run(async () =>
                {
                    try { await Task.Delay(ms, pb.Cts.Token); } catch { }
                    ReleasePlayback(pb);
                });
            }
        }
        catch
        {
            ReleasePlayback(pb);
        }
    }

    public static void Stop()
    {
        ActivePlayback[] list;
        lock (gate)
        {
            list = active.ToArray();
            active.Clear();
        }
        foreach (var pb in list)
        {
            try { pb.Cts.Cancel(); } catch { }
            ReleasePlayback(pb);
        }
    }

    private static void ReleasePlayback(ActivePlayback pb)
    {
        if (pb == null) return;
        lock (gate) active.Remove(pb);
        uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
        if (pb.Handle != IntPtr.Zero)
        {
            try { waveOutReset(pb.Handle); } catch { }
            if (pb.HdrPtr != IntPtr.Zero)
            {
                try { waveOutUnprepareHeader(pb.Handle, pb.HdrPtr, hdrSize); } catch { }
            }
            try { waveOutClose(pb.Handle); } catch { }
            pb.Handle = IntPtr.Zero;
        }
        if (pb.HdrPtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pb.HdrPtr);
            pb.HdrPtr = IntPtr.Zero;
        }
        if (pb.DataPtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pb.DataPtr);
            pb.DataPtr = IntPtr.Zero;
        }
    }
}
