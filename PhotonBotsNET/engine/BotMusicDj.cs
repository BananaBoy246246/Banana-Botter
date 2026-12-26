using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace BotEngine;

public static class BotMusicDj
{
    public sealed class DjTrack
    {
        public string Title { get; set; } = "";
        public string SourcePath { get; set; } = "";
        public int SoundboardIndex { get; set; } = -1;
        public float[] CachedPcm { get; set; }
    }

    private static readonly HashSet<string> SupportedExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".aiff", ".aif"
    };

    private static readonly object gate = new();
    private static readonly List<DjTrack> queue = new();
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly Random rng = new();

    private static int currentIndex = -1;
    private static bool isPlaying;
    private static bool isPaused;
    private static bool loopPlaylist = true;
    private static bool autoDance;
    private static float volume = 1.0f;
    private static float speed = 1.0f;
    private static double trackStartedAt = -100.0;
    private static int lastAutoDanceTrackIdx = -1;
    private static float currentBassLevel;
    private static float[] pausedPcm;
    private static string pausedTitle = "";

    public static bool SuppressAudioForTest { get; set; }

    public static List<DjTrack> QueueSnapshot
    {
        get { lock (gate) return new List<DjTrack>(queue); }
    }

    public static List<string> QueueTitlesSnapshot
    {
        get
        {
            lock (gate)
            {
                var list = new List<string>(queue.Count);
                for (int i = 0; i < queue.Count; i++) list.Add(queue[i].Title);
                return list;
            }
        }
    }

    public static int CurrentIndex { get { lock (gate) return currentIndex; } }
    public static bool IsPlaying { get { lock (gate) return isPlaying; } }
    public static bool IsPaused { get { lock (gate) return isPaused; } }

    public static bool LoopPlaylist
    {
        get { lock (gate) return loopPlaylist; }
        set { lock (gate) loopPlaylist = value; }
    }

    public static bool AutoDance
    {
        get { lock (gate) return autoDance; }
        set { lock (gate) autoDance = value; }
    }

    public static float Volume
    {
        get { lock (gate) return volume; }
        set { lock (gate) volume = Math.Clamp(value, 0.05f, 2.5f); }
    }

    public static float Speed
    {
        get { lock (gate) return speed; }
        set { lock (gate) speed = Math.Clamp(value, 0.4f, 2.5f); }
    }

    public static string NowPlayingTitle
    {
        get
        {
            lock (gate)
            {
                if (!isPlaying) return "";
                if (currentIndex >= 0 && currentIndex < queue.Count) return queue[currentIndex].Title;
                return "";
            }
        }
    }

    public static float CurrentBassLevel
    {
        get { lock (gate) return currentBassLevel; }
    }

    public static void Reset()
    {
        lock (gate)
        {
            queue.Clear();
            currentIndex = -1;
            isPlaying = false;
            isPaused = false;
            loopPlaylist = true;
            autoDance = false;
            trackStartedAt = -100.0;
            lastAutoDanceTrackIdx = -1;
            currentBassLevel = 0f;
            pausedPcm = null;
            pausedTitle = "";
        }
        if (!SuppressAudioForTest)
            SoundboardLibrary.StopAll();
    }

    public static bool EnqueueSoundboardIndex(int idx)
    {
        var entries = SoundboardLibrary.GetEntriesSnapshot();
        var match = entries.FirstOrDefault(e => e.Index == idx);
        if (match == null) return false;
        lock (gate)
        {
            queue.Add(new DjTrack
            {
                Title = string.IsNullOrWhiteSpace(match.Name) ? $"Clip #{idx}" : match.Name,
                SourcePath = match.FullPath ?? "",
                SoundboardIndex = idx
            });
        }
        return true;
    }

    public static int EnqueueAllSoundboard()
    {
        var entries = SoundboardLibrary.GetEntriesSnapshot();
        int added = 0;
        lock (gate)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                queue.Add(new DjTrack
                {
                    Title = string.IsNullOrWhiteSpace(e.Name) ? $"Clip #{e.Index}" : e.Name,
                    SourcePath = e.FullPath ?? "",
                    SoundboardIndex = e.Index
                });
                added++;
            }
        }
        return added;
    }

    public static bool EnqueueFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string clean = path.Trim().Trim('"');
        if (!File.Exists(clean)) return false;
        string ext = Path.GetExtension(clean);
        if (!SupportedExts.Contains(ext)) return false;
        lock (gate)
        {
            queue.Add(new DjTrack
            {
                Title = Path.GetFileNameWithoutExtension(clean),
                SourcePath = Path.GetFullPath(clean),
                SoundboardIndex = -1
            });
        }
        return true;
    }

    public static int EnqueueFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return 0;
        string clean = folder.Trim().Trim('"');
        if (!Directory.Exists(clean)) return 0;
        var files = Directory.EnumerateFiles(clean, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => SupportedExts.Contains(Path.GetExtension(f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Take(200)
            .ToList();
        int added = 0;
        lock (gate)
        {
            for (int i = 0; i < files.Count; i++)
            {
                queue.Add(new DjTrack
                {
                    Title = Path.GetFileNameWithoutExtension(files[i]),
                    SourcePath = Path.GetFullPath(files[i]),
                    SoundboardIndex = -1
                });
                added++;
            }
        }
        return added;
    }

    public static void EnqueueRawPcmForTest(string title, float[] pcm24k)
    {
        if (pcm24k == null || pcm24k.Length == 0) return;
        lock (gate)
        {
            queue.Add(new DjTrack
            {
                Title = string.IsNullOrWhiteSpace(title) ? "TestTrack" : title,
                SourcePath = "",
                SoundboardIndex = -1,
                CachedPcm = pcm24k
            });
        }
    }

    public static async Task<(bool ok, string msg)> EnqueueUrlAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return (false, "Missing URL.");
        string clean = url.Trim();
        if (!Uri.TryCreate(clean, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return (false, "URL must start with http:// or https://");

        try
        {
            const int MaxBytes = 25 * 1024 * 1024;
            using var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return await TryExtractWithYtDlpAsync(clean, $"HTTP {(int)resp.StatusCode}").ConfigureAwait(false);

            string ctype = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (ctype.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                return await TryExtractWithYtDlpAsync(clean, "HTML page").ConfigureAwait(false);

            if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > MaxBytes)
                return (false, "Audio file exceeds 25 MB limit.");

            using var ms = new MemoryStream();
            using var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
            byte[] buf = new byte[16384];
            int total = 0;
            while (true)
            {
                int read = await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false);
                if (read <= 0) break;
                total += read;
                if (total > MaxBytes) return (false, "Audio stream exceeded 25 MB limit.");
                ms.Write(buf, 0, read);
            }

            string ext = Path.GetExtension(uri.AbsolutePath);
            if (!SupportedExts.Contains(ext))
                ext = ".mp3";

            string cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BananaBotEngine", ".dj_cache");
            Directory.CreateDirectory(cacheDir);
            try { File.SetAttributes(cacheDir, FileAttributes.Hidden | FileAttributes.Directory); } catch { }

            string baseName = Path.GetFileNameWithoutExtension(uri.AbsolutePath);
            if (string.IsNullOrWhiteSpace(baseName)) baseName = $"url_{DateTime.UtcNow.Ticks}";
            foreach (char ch in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(ch, '_');
            string destPath = Path.Combine(cacheDir, $"{baseName}_{Math.Abs(clean.GetHashCode()) % 99999}{ext}");
            File.WriteAllBytes(destPath, ms.ToArray());

            float[] pcm = SoundboardLibrary.DecodeTo24kMono(destPath);
            if (pcm == null || pcm.Length == 0)
                return await TryExtractWithYtDlpAsync(clean, "Direct audio decode failed").ConfigureAwait(false);

            lock (gate)
            {
                queue.Add(new DjTrack
                {
                    Title = baseName,
                    SourcePath = destPath,
                    SoundboardIndex = -1,
                    CachedPcm = pcm
                });
            }
            return (true, $"Queued '{baseName}'");
        }
        catch (Exception ex)
        {
            return (false, $"DJ URL failed: {ex.Message}");
        }
    }

    private static string FindExternalTool(string exeName)
    {
        try
        {
            string local = Path.Combine(AppContext.BaseDirectory, exeName);
            if (File.Exists(local)) return local;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string cand = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static async Task<(bool ok, string msg)> TryExtractWithYtDlpAsync(string url, string fallbackReason)
    {
        // Supports public non-DRM streams when yt-dlp.exe (+ optional ffmpeg.exe) is installed by the user.
        // For DRM browser shows (e.g. Hulu/Netflix), use PC Audio Loopback while watching in your own browser.
        string ytdlp = FindExternalTool("yt-dlp.exe");
        if (ytdlp == null)
            return (false, $"{fallbackReason}. Place yt-dlp.exe/ffmpeg.exe beside BotEngine.exe for public video links, or toggle PC Audio Loopback for browser shows.");

        string cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BananaBotEngine", ".dj_cache");
        Directory.CreateDirectory(cacheDir);
        string tag = $"yt_{DateTime.UtcNow.Ticks}";
        string outTpl = Path.Combine(cacheDir, tag + ".%(ext)s");
        string tempAudio = null;
        try
        {
            string args = $"-x --audio-format mp3 --no-playlist -o \"{outTpl}\" \"{url}\"";
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = ytdlp,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc == null) return (false, "Could not launch yt-dlp.exe.");
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(45));
            await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            if (proc.ExitCode != 0)
                return (false, "yt-dlp could not extract audio from this link (use PC Audio Loopback for DRM/browser shows).");

            tempAudio = Directory.EnumerateFiles(cacheDir, tag + ".*").FirstOrDefault();
            if (string.IsNullOrEmpty(tempAudio) || !File.Exists(tempAudio))
                return (false, "Extracted audio file missing.");

            float[] pcm = SoundboardLibrary.DecodeTo24kMono(tempAudio);
            if (pcm == null || pcm.Length == 0)
                return (false, "Extracted audio could not be decoded.");

            lock (gate)
            {
                queue.Add(new DjTrack
                {
                    Title = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Stream",
                    SourcePath = "",
                    SoundboardIndex = -1,
                    CachedPcm = pcm
                });
            }
            return (true, "Queued stream audio via yt-dlp.");
        }
        catch (Exception ex)
        {
            return (false, $"Stream extract failed: {ex.Message} (use PC Audio Loopback for browser shows).");
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempAudio))
            {
                try { File.Delete(tempAudio); } catch { }
            }
        }
    }

    public static bool Play(int startIndex = -1)
    {
        DjTrack track;
        float vol, spd;
        lock (gate)
        {
            if (queue.Count == 0) return false;
            if (startIndex >= 0 && startIndex < queue.Count)
                currentIndex = startIndex;
            else if (currentIndex < 0 || currentIndex >= queue.Count)
                currentIndex = 0;

            track = queue[currentIndex];
            isPlaying = true;
            isPaused = false;
            pausedPcm = null;
            pausedTitle = "";
            trackStartedAt = Clock.Now;
            vol = volume;
            spd = speed;
        }
        return StartTrackPlayback(track, vol, spd);
    }

    public static void Pause()
    {
        lock (gate)
        {
            if (!isPlaying || isPaused) return;
            isPaused = true;
            if (currentIndex >= 0 && currentIndex < queue.Count)
            {
                pausedPcm = queue[currentIndex].CachedPcm;
                pausedTitle = queue[currentIndex].Title;
            }
        }
        if (!SuppressAudioForTest)
            SoundboardLibrary.StopAll();
    }

    public static bool Resume()
    {
        DjTrack track = null;
        float vol, spd;
        lock (gate)
        {
            if (!isPlaying || !isPaused) return false;
            isPaused = false;
            trackStartedAt = Clock.Now;
            vol = volume;
            spd = speed;
            if (currentIndex >= 0 && currentIndex < queue.Count)
                track = queue[currentIndex];
        }
        if (track == null) return false;
        return StartTrackPlayback(track, vol, spd);
    }

    public static bool Next()
    {
        DjTrack track;
        float vol, spd;
        lock (gate)
        {
            if (queue.Count == 0) return false;
            int nextIdx = currentIndex + 1;
            if (nextIdx >= queue.Count)
            {
                if (!loopPlaylist)
                {
                    isPlaying = false;
                    isPaused = false;
                    currentIndex = -1;
                    return false;
                }
                nextIdx = 0;
            }
            currentIndex = nextIdx;
            isPlaying = true;
            isPaused = false;
            trackStartedAt = Clock.Now;
            track = queue[currentIndex];
            vol = volume;
            spd = speed;
        }
        return StartTrackPlayback(track, vol, spd);
    }

    public static bool Prev()
    {
        DjTrack track;
        float vol, spd;
        lock (gate)
        {
            if (queue.Count == 0) return false;
            int prevIdx = currentIndex - 1;
            if (prevIdx < 0) prevIdx = loopPlaylist ? queue.Count - 1 : 0;
            currentIndex = prevIdx;
            isPlaying = true;
            isPaused = false;
            trackStartedAt = Clock.Now;
            track = queue[currentIndex];
            vol = volume;
            spd = speed;
        }
        return StartTrackPlayback(track, vol, spd);
    }

    public static void Stop()
    {
        lock (gate)
        {
            isPlaying = false;
            isPaused = false;
            currentBassLevel = 0f;
            lastAutoDanceTrackIdx = -1;
            pausedPcm = null;
            pausedTitle = "";
        }
        if (!SuppressAudioForTest)
            SoundboardLibrary.StopAll();
    }

    public static void Clear()
    {
        lock (gate)
        {
            queue.Clear();
            currentIndex = -1;
            isPlaying = false;
            isPaused = false;
            currentBassLevel = 0f;
            lastAutoDanceTrackIdx = -1;
            pausedPcm = null;
            pausedTitle = "";
        }
        if (!SuppressAudioForTest)
            SoundboardLibrary.StopAll();
    }

    public static void Tick(BotState s, double now, Action<int> onAutoDanceEmote = null)
    {
        bool shouldAdvance = false;
        int danceTrackIdx = -1;
        bool wantDance = false;

        lock (gate)
        {
            float live = MicPipeline.CurrentLevel;
            if (isPlaying && !isPaused)
            {
                float beat = 0.14f + 0.12f * MathF.Abs(MathF.Sin((float)(now * 4.2)));
                float target = Math.Clamp(Math.Max(live, beat), 0f, 1.5f);
                currentBassLevel = currentBassLevel * 0.72f + target * 0.28f;

                if (!SuppressAudioForTest && MicPipeline.ActiveSoundboardTrackCount == 0 && now >= trackStartedAt + 0.45 && queue.Count > 0)
                    shouldAdvance = true;

                if (autoDance && currentIndex >= 0 && currentIndex != lastAutoDanceTrackIdx)
                {
                    lastAutoDanceTrackIdx = currentIndex;
                    danceTrackIdx = currentIndex;
                    wantDance = true;
                }
            }
            else
            {
                currentBassLevel *= 0.85f;
                if (currentBassLevel < 0.005f) currentBassLevel = 0f;
            }
        }

        if (shouldAdvance)
            Next();

        if (wantDance && s != null && onAutoDanceEmote != null && s.emote < 0)
        {
            try
            {
                int total = FortniteEmoteCatalog.All.Count;
                if (total > 0)
                {
                    int pick = Math.Abs(danceTrackIdx * 7 + rng.Next(0, total)) % total;
                    onAutoDanceEmote(pick);
                }
            }
            catch { }
        }
    }

    private static bool StartTrackPlayback(DjTrack track, float vol, float spd)
    {
        if (track == null) return false;
        if (SuppressAudioForTest) return true;
        try
        {
            float[] pcm = track.CachedPcm;
            if (pcm == null || pcm.Length == 0)
            {
                if (!string.IsNullOrWhiteSpace(track.SourcePath) && File.Exists(track.SourcePath))
                {
                    pcm = SoundboardLibrary.DecodeTo24kMono(track.SourcePath);
                    track.CachedPcm = pcm;
                }
                else if (track.SoundboardIndex >= 0)
                {
                    return SoundboardLibrary.PlayIndex(track.SoundboardIndex);
                }
            }
            if (pcm == null || pcm.Length == 0) return false;
            MicPipeline.PlaySoundboard(pcm, track.Title, loop: false, overlap: false, vol, spd);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"[dj] playback error ({track.Title}): {ex.Message}");
            return false;
        }
    }
}
