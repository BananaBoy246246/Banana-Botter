using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace YellowBotMenu
{
    /// <summary>
    /// Admin Console controller for SillyStudios' Juice WRLD Live Event (unmodified pre-existing 'juicewrld' AssetBundle).
    /// Loads from BananaConsoleCache\juicewrld (or plugin folder) and downloads on demand for remote menu users.
    /// </summary>
    public sealed class JuiceWrldConsoleEvent : MonoBehaviour
    {
        public const string BundleDownloadUrl = "https://tianjo.cc/SillyStudios/gtag-juice-wrld-live-event/releases/download/Release_1/juicewrld";
        public static JuiceWrldConsoleEvent Instance { get; private set; }

        public bool HideWorld = true;
        public bool PlayerWings = true;
        public bool LowGravity = true;
        public bool MuteGameAudio = true;
        public float Volume = 0.9f;
        public float StageDistance = 52f;
        public float JuiceScale = 22f;
        public float JuiceTurn = 0f;
        public float GravityAmount = 0.3f;

        private string cacheFolder = "";
        private bool pendingStart;
        private JwEvent.EventAssets assets;
        private JwEvent.LiveEvent live;

        public bool IsRunning => live != null && live.Running;
        public bool IsLoading => assets != null && assets.Loading;
        public string StatusText => IsRunning ? $"Live: {live.Act}" : (assets != null ? assets.Status : "Ready");

        public static JuiceWrldConsoleEvent EnsureInitialized(string cacheDir)
        {
            if (Instance != null)
            {
                if (!string.IsNullOrEmpty(cacheDir)) Instance.cacheFolder = cacheDir;
                return Instance;
            }
            var go = new GameObject("YellowBotMenu_JuiceWrldEvent");
            DontDestroyOnLoad(go);
            var c = go.AddComponent<JuiceWrldConsoleEvent>();
            c.cacheFolder = cacheDir ?? "";
            Instance = c;
            return c;
        }

        private void Awake()
        {
            Instance = this;
            assets = gameObject.AddComponent<JwEvent.EventAssets>();
            live = gameObject.AddComponent<JwEvent.LiveEvent>();
        }

        private void SyncConfig()
        {
            JwEvent.Plugin.HideWorld.Value = HideWorld;
            JwEvent.Plugin.PlayerWings.Value = PlayerWings;
            JwEvent.Plugin.LowGravity.Value = LowGravity;
            JwEvent.Plugin.MuteGameAudio.Value = MuteGameAudio;
            JwEvent.Plugin.Volume.Value = Mathf.Clamp01(Volume);
            JwEvent.Plugin.StageDistance.Value = Mathf.Max(20f, StageDistance);
            JwEvent.Plugin.JuiceScale.Value = Mathf.Max(4f, JuiceScale);
            JwEvent.Plugin.JuiceTurn.Value = JuiceTurn;
            JwEvent.Plugin.GravityAmount.Value = Mathf.Clamp(GravityAmount, 0.05f, 1f);
        }

        public void StartEvent(bool hideWorld, bool playerWings, bool lowGravity, float volume, float stageDistance, float scale)
        {
            HideWorld = hideWorld;
            PlayerWings = playerWings;
            LowGravity = lowGravity;
            Volume = Mathf.Clamp01(volume);
            StageDistance = Mathf.Max(20f, stageDistance);
            JuiceScale = Mathf.Max(4f, scale);
            SyncConfig();

            if (assets.Ready)
            {
                if (!live.Running) live.Begin();
                return;
            }
            pendingStart = true;
            if (!assets.Loading)
            {
                assets.BeginLoad(cacheFolder, () =>
                {
                    if (pendingStart && assets.Ready)
                    {
                        pendingStart = false;
                        SyncConfig();
                        if (!live.Running) live.Begin();
                    }
                });
            }
        }

        public void StopEvent()
        {
            pendingStart = false;
            if (live != null && live.Running)
                live.End();
        }
    }
}

namespace YellowBotMenu.JwEvent
{
    internal sealed class CfgVal<T>
    {
        public T Value;
        public CfgVal(T v) { Value = v; }
    }

    internal sealed class LogShim
    {
        public void LogInfo(string m) => Debug.Log("[JW] " + m);
        public void LogWarning(string m) => Debug.LogWarning("[JW] " + m);
        public void LogError(string m) => Debug.LogError("[JW] " + m);
    }

    internal static class Holo
    {
        internal static readonly Color Accent = new Color(0.45f, 0.85f, 1f, 1f);
    }

    internal static class UiKit
    {
        private static Font cachedFont;
        internal static Canvas WorldCanvas(string name, Transform parent, Vector2 size, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            c.sortingOrder = 100;
            go.AddComponent<CanvasGroup>();
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * scale;
            return c;
        }
        internal static Text Label(string name, Transform parent, Vector2 pos, Vector2 size, string text, int fontSize, Color color, TextAnchor align, FontStyle style)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.AddComponent<Text>();
            if (!cachedFont) cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 24);
            t.font = cachedFont;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }
        internal static Text Glow(Text t, Color col, float dist)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = col;
            sh.effectDistance = new Vector2(dist, -dist);
            return t;
        }
    }

    internal static class Plugin
    {
        internal static readonly LogShim Log = new LogShim();
        internal static readonly CfgVal<bool> HideWorld = new CfgVal<bool>(true);
        internal static readonly CfgVal<bool> PlayerWings = new CfgVal<bool>(true);
        internal static readonly CfgVal<bool> LowGravity = new CfgVal<bool>(true);
        internal static readonly CfgVal<bool> MuteGameAudio = new CfgVal<bool>(true);
        internal static readonly CfgVal<float> Volume = new CfgVal<float>(0.9f);
        internal static readonly CfgVal<float> StageDistance = new CfgVal<float>(52f);
        internal static readonly CfgVal<float> JuiceScale = new CfgVal<float>(22f);
        internal static readonly CfgVal<float> JuiceTurn = new CfgVal<float>(0f);
        internal static readonly CfgVal<float> GravityAmount = new CfgVal<float>(0.3f);
    }

    internal sealed class EventAssets : MonoBehaviour
    {
        internal static EventAssets I;
        internal bool Ready;
        internal bool Failed;
        internal bool Loading;
        internal string Status = "Not Loaded";
        internal GameObject JuicePrefab;
        internal AudioClip Song;
        internal Material Additive, Alpha, Opaque, Lit;
        private AssetBundle bundle;
        private Stream openBundleStream;

        private void Awake() => I = this;

        internal void BeginLoad(string cacheFolder, Action onDone)
        {
            if (Ready) { onDone?.Invoke(); return; }
            if (Loading) return;
            Failed = false;
            Loading = true;
            StartCoroutine(LoadCo(cacheFolder, onDone));
        }

        private IEnumerator LoadCo(string cacheFolder, Action onDone)
        {
            // First try extracting the embedded juicewrld resource atomically to the hidden cache folder
            // and loading via LoadFromFileAsync (avoids Unity native ManagedStream lifetime crashes).
            Stream resStream = null;
            try
            {
                resStream = typeof(EventAssets).Assembly.GetManifestResourceStream("YellowBotMenu.Resources.juicewrld");
            }
            catch { resStream = null; }

            if (resStream != null)
            {
                string pluginDir = Path.GetDirectoryName(typeof(EventAssets).Assembly.Location) ?? "";
                string targetDir = !string.IsNullOrEmpty(cacheFolder)
                    ? cacheFolder
                    : MenuPaths.GetHiddenAssetsFolder(pluginDir, "events");
                string extractedPath = Path.Combine(targetDir, "juicewrld");
                long expectedLen = resStream.Length;

                bool needExtract = true;
                try
                {
                    if (File.Exists(extractedPath) && new FileInfo(extractedPath).Length == expectedLen)
                        needExtract = false;
                }
                catch { needExtract = true; }

                bool extractOk = !needExtract;
                if (needExtract)
                {
                    Status = "Preparing embedded bundle...";
                    bool doneExtract = false;
                    Stream capturedStream = resStream;
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        try
                        {
                            Directory.CreateDirectory(targetDir);
                            MenuPaths.HidePath(targetDir);
                            string tmpPath = extractedPath + ".tmp";
                            using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                capturedStream.CopyTo(fs);
                                fs.Flush(true);
                            }
                            if (File.Exists(extractedPath)) File.Delete(extractedPath);
                            File.Move(tmpPath, extractedPath);
                            MenuPaths.HidePath(extractedPath);
                            extractOk = true;
                        }
                        catch { extractOk = false; }
                        finally { doneExtract = true; }
                    });
                    while (!doneExtract) yield return null;
                }

                if (extractOk && File.Exists(extractedPath))
                {
                    try { resStream.Dispose(); } catch { }
                    resStream = null;
                    Status = "Opening embedded bundle...";
                    AssetBundleCreateRequest fReq = null;
                    try { fReq = AssetBundle.LoadFromFileAsync(extractedPath); } catch { fReq = null; }
                    if (fReq != null)
                    {
                        yield return fReq;
                        bundle = fReq.assetBundle;
                    }
                    if (!bundle)
                    {
                        try { File.Delete(extractedPath); } catch { }
                    }
                }
                else
                {
                    // Fallback: load from stream and keep openBundleStream alive for the entire lifetime of bundle!
                    Status = "Opening embedded bundle...";
                    try { if (resStream.CanSeek) resStream.Position = 0; } catch { }
                    AssetBundleCreateRequest sReq = null;
                    try { sReq = AssetBundle.LoadFromStreamAsync(resStream); } catch { sReq = null; }
                    if (sReq != null)
                    {
                        yield return sReq;
                        bundle = sReq.assetBundle;
                    }
                    if (bundle)
                    {
                        openBundleStream = resStream;
                        resStream = null;
                    }
                    else
                    {
                        try { resStream.Dispose(); } catch { }
                        resStream = null;
                    }
                }
            }

            if (!bundle)
            {
                string path = null;
                var candidates = new List<string>();
                if (!string.IsNullOrEmpty(cacheFolder))
                {
                    candidates.Add(Path.Combine(cacheFolder, "juicewrld"));
                    candidates.Add(Path.Combine(cacheFolder, "juicewrld.bundle"));
                }
                string pluginDir = Path.GetDirectoryName(typeof(EventAssets).Assembly.Location) ?? "";
                if (!string.IsNullOrEmpty(pluginDir))
                {
                    candidates.Add(Path.Combine(pluginDir, "BananaConsoleCache", "juicewrld"));
                    candidates.Add(Path.Combine(pluginDir, "juicewrld"));
                    candidates.Add(Path.Combine(pluginDir, "juicewrld.bundle"));
                }

                foreach (var c in candidates)
                {
                    if (File.Exists(c) && new FileInfo(c).Length > 1000000) { path = c; break; }
                }

                if (path == null)
                {
                    Status = "Downloading juicewrld...";
                    string dlTarget = !string.IsNullOrEmpty(cacheFolder)
                        ? Path.Combine(cacheFolder, "juicewrld")
                        : Path.Combine(MenuPaths.GetHiddenAssetsFolder(pluginDir, "events"), "juicewrld");
                    try
                    {
                        string dlDir = Path.GetDirectoryName(dlTarget);
                        if (!string.IsNullOrEmpty(dlDir))
                        {
                            Directory.CreateDirectory(dlDir);
                            MenuPaths.HidePath(dlDir);
                        }
                    }
                    catch { }
                    using var req = UnityWebRequest.Get(JuiceWrldConsoleEvent.BundleDownloadUrl);
                    req.timeout = 120;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success && req.downloadHandler?.data != null && req.downloadHandler.data.Length > 1000000)
                    {
                        try
                        {
                            File.WriteAllBytes(dlTarget, req.downloadHandler.data);
                            MenuPaths.HidePath(dlTarget);
                            path = dlTarget;
                        }
                        catch (Exception ex)
                        {
                            Fail("Failed to cache juicewrld: " + ex.Message);
                            Loading = false;
                            onDone?.Invoke();
                            yield break;
                        }
                    }
                    else
                    {
                        Fail("juicewrld download failed: " + req.error);
                        Loading = false;
                        onDone?.Invoke();
                        yield break;
                    }
                }

                Status = "Opening bundle...";
                var bReq = AssetBundle.LoadFromFileAsync(path);
                yield return bReq;
                bundle = bReq.assetBundle;
            }
            if (!bundle) { Fail("Couldn't open juicewrld bundle"); Loading = false; onDone?.Invoke(); yield break; }

            var p = bundle.LoadAssetAsync<GameObject>("JuiceWrld");
            yield return p;
            JuicePrefab = p.asset as GameObject;

            var a = bundle.LoadAssetAsync<AudioClip>("EmptyOutYourPockets");
            yield return a;
            Song = a.asset as AudioClip;

            Additive = LoadMat("FX_Additive");
            Alpha = LoadMat("FX_Alpha");
            Opaque = LoadMat("FX_Opaque");
            Lit = LoadMat("FX_Lit");

            if (!JuicePrefab || !Song || !Additive || !Alpha || !Opaque)
            {
                Fail("juicewrld bundle missing required assets");
                Loading = false;
                onDone?.Invoke();
                yield break;
            }

            if (Song.loadState != AudioDataLoadState.Loaded) Song.LoadAudioData();
            foreach (var r in JuicePrefab.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) FixShader(m);

            Ready = true;
            Loading = false;
            Status = "Ready";
            onDone?.Invoke();
        }

        private Material LoadMat(string name)
        {
            var m = bundle.LoadAsset<Material>(name);
            FixShader(m);
            return m;
        }

        private static void FixShader(Material m)
        {
            if (!m || !m.shader || m.shader.isSupported) return;
            var s = Shader.Find(m.shader.name);
            if (s && s.isSupported) m.shader = s;
        }

        private void Fail(string why)
        {
            Failed = true;
            Status = why;
            Plugin.Log.LogError(why);
        }

        private void OnDestroy()
        {
            if (bundle)
            {
                bundle.Unload(true);
                bundle = null;
            }
            if (openBundleStream != null)
            {
                try { openBundleStream.Dispose(); } catch { }
                openBundleStream = null;
            }
        }
    }

    internal static class Tex
    {
        static Texture2D glow, sparkle, butterfly, wing, ring, puff, tile, coin, white;

        internal static Texture2D Glow => glow ? glow : glow = Make("jw_glow", 128, 128, false, (x, y) =>
        {
            float r2 = x * x + y * y;
            float a = Mathf.Exp(-r2 * 4.5f) * Mathf.Clamp01(1f - r2);
            return new Color(1, 1, 1, a);
        });

        internal static Texture2D Sparkle => sparkle ? sparkle : sparkle = Make("jw_sparkle", 128, 128, false, (x, y) =>
        {
            float r2 = x * x + y * y;
            float core = Mathf.Exp(-r2 * 60f);
            float halo = Mathf.Exp(-r2 * 7f) * 0.3f;
            float rays = Mathf.Exp(-Mathf.Abs(x) * 55f) * (1f - Mathf.Abs(y)) + Mathf.Exp(-Mathf.Abs(y) * 55f) * (1f - Mathf.Abs(x));
            float dx = (x + y) * 0.7071f, dy = (x - y) * 0.7071f;
            float diag = (Mathf.Exp(-Mathf.Abs(dx) * 70f) * Mathf.Clamp01(1f - Mathf.Abs(dy) * 1.6f) + Mathf.Exp(-Mathf.Abs(dy) * 70f) * Mathf.Clamp01(1f - Mathf.Abs(dx) * 1.6f)) * 0.35f;
            float a = Mathf.Clamp01(core + halo + rays * 0.85f + diag) * Mathf.Clamp01(1f - r2);
            return new Color(1, 1, 1, a);
        });

        internal static Texture2D Butterfly => butterfly ? butterfly : butterfly = MakeSheet();

        internal static Texture2D Wing => wing ? wing : wing = Make("jw_wing", 128, 128, false, (x, y) =>
        {
            float u = (x + 1f) * 0.5f;
            return WingPixel(u, y, 1f, true);
        });

        internal static Texture2D Ring => ring ? ring : ring = Make("jw_ring", 256, 256, false, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Exp(-Sq((r - 0.82f) / 0.045f)) + 0.35f * Mathf.Exp(-Sq((r - 0.82f) / 0.16f));
            return new Color(1, 1, 1, Mathf.Clamp01(a));
        });

        internal static Texture2D CloudPuff => puff ? puff : puff = Make("jw_puff", 128, 128, false, (x, y) =>
        {
            float r2 = x * x + y * y;
            float fall = Mathf.Pow(Mathf.Clamp01(1f - r2), 1.6f);
            float n = Fbm((x + 1f) * 3f, (y + 1f) * 3f, 0, 4, 11);
            return new Color(1, 1, 1, Mathf.Clamp01((n * 1.4f - 0.15f) * fall));
        });

        internal static Texture2D CloudTile => tile ? tile : tile = Make("jw_cloudtile", 256, 256, true, (x, y) =>
        {
            float u = (x + 1f) * 0.5f, v = (y + 1f) * 0.5f;
            float n = Fbm(u * 8f, v * 8f, 8, 5, 7);
            float a = Smooth(0.28f, 0.78f, n);
            float b = 0.75f + 0.25f * n;
            return new Color(b, b, b, a);
        });

        internal static Texture2D Coin => coin ? coin : coin = Make("jw_coin", 64, 64, false, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Smooth(0.86f, 0.78f, r);
            float rim = Smooth(0.6f, 0.72f, r);
            float shine = Mathf.Exp(-Sq((x + y + 0.35f) / 0.18f)) * 0.6f;
            var gold = Color.Lerp(new Color(1f, 0.78f, 0.25f), new Color(1f, 0.95f, 0.6f), rim + shine);
            gold.a = a;
            return gold;
        });

        internal static Texture2D White => white ? white : white = Make("jw_white", 4, 4, false, (x, y) => Color.white);

        static Texture2D MakeSheet()
        {
            const int H = 128, W = 256;
            var px = new Color[W * H];
            for (int f = 0; f < 2; f++)
            {
                float k = f == 0 ? 1f : 0.34f;
                for (int j = 0; j < H; j++)
                    for (int i = 0; i < 128; i++)
                    {
                        float x = (i + 0.5f) / 64f - 1f, y = (j + 0.5f) / 64f - 1f;
                        px[j * W + f * 128 + i] = ButterflyPixel(x, y, k);
                    }
            }
            return Finish("jw_butterfly", W, H, false, px);
        }

        static Color ButterflyPixel(float x, float y, float k)
        {
            float ax = Mathf.Abs(x) / k;
            var w = WingPixel(ax * 0.98f, y, k, false);
            float body = Ellipse(x, y, 0f, -0.02f, 0.045f, 0.46f, 0f);
            float bodyA = Smooth(1f, 0.6f, body);
            if (bodyA > w.a) return new Color(0.95f, 0.95f, 0.95f, bodyA);
            return w;
        }

        static Color WingPixel(float u, float y, float k, bool veins)
        {
            float up = Ellipse(u, y, 0.47f, 0.27f, 0.49f, 0.40f, 28f);
            float lo = Ellipse(u, y, 0.34f, -0.37f, 0.31f, 0.30f, -25f);
            float d = Mathf.Min(up, lo);
            float a = Smooth(1f, 0.82f, d);
            if (a <= 0f) return new Color(1, 1, 1, 0);
            float edge = Mathf.Clamp01((d - 0.35f) / 0.65f);
            float spot = Mathf.Exp(-Ellipse(u, y, 0.66f, 0.40f, 0.13f, 0.11f, 0f) * 1.6f)
                       + Mathf.Exp(-Ellipse(u, y, 0.48f, -0.46f, 0.08f, 0.08f, 0f) * 1.6f);
            float b = 0.45f + 0.5f * edge * edge + 0.55f * spot;
            if (veins)
            {
                float ang = Mathf.Atan2(y, Mathf.Max(u, 0.001f));
                float vein = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 7f)), 18f);
                b *= 1f - 0.35f * vein * (1f - edge);
            }
            b = Mathf.Clamp01(b);
            return new Color(b, b, b, a * (0.75f + 0.25f * edge));
        }

        internal static float Ellipse(float x, float y, float cx, float cy, float rx, float ry, float rotDeg)
        {
            float a = rotDeg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            float dx = x - cx, dy = y - cy;
            float lx = dx * c + dy * s, ly = -dx * s + dy * c;
            return lx * lx / (rx * rx) + ly * ly / (ry * ry);
        }

        internal static float Smooth(float outer, float inner, float x)
        {
            float t = Mathf.Clamp01((outer - x) / (outer - inner));
            return t * t * (3f - 2f * t);
        }

        static float Sq(float v) => v * v;

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        static float VNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            int Wrap(int v) => period > 0 ? ((v % period) + period) % period : v;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float x, float y, int period, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += VNoise(x, y, period, seed + o * 31) * amp;
                norm += amp;
                x *= 2; y *= 2; amp *= 0.5f;
                if (period > 0) period *= 2;
            }
            return sum / norm;
        }

        static Texture2D Make(string name, int w, int h, bool repeat, Func<float, float, Color> f)
        {
            var px = new Color[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    px[j * w + i] = f((i + 0.5f) / w * 2f - 1f, (j + 0.5f) / h * 2f - 1f);
            return Finish(name, w, h, repeat, px);
        }

        static Texture2D Finish(string name, int w, int h, bool repeat, Color[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name };
            t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.SetPixels(px);
            t.Apply(true, false);
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return t;
        }
    }

    internal static class Mats
    {
        internal static Material Make(Material template, Texture tex, Color color, int queueOffset = 0)
        {
            var m = new Material(template);
            if (tex) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            if (queueOffset != 0) m.renderQueue = template.renderQueue + queueOffset;
            return m;
        }

        internal static void SetColor(Material m, Color c)
        {
            if (m) m.SetColor("_BaseColor", c);
        }
    }

    internal static class MeshKit
    {
        internal static Mesh Quad(float w, float h, Vector2 pivot, bool flipU = false)
        {
            var m = new Mesh { name = "jw_quad" };
            float x0 = -pivot.x * w, x1 = x0 + w, y0 = -pivot.y * h, y1 = y0 + h;
            m.vertices = new[] { new Vector3(x0, y0), new Vector3(x1, y0), new Vector3(x0, y1), new Vector3(x1, y1) };
            float u0 = flipU ? 1 : 0, u1 = flipU ? 0 : 1;
            m.uv = new[] { new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u0, 1), new Vector2(u1, 1) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        internal static Mesh Sphere(float radius, int lon, int lat, out float[] heights)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var hs = new List<float>();
            for (int j = 0; j <= lat; j++)
            {
                float v = (float)j / lat, phi = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, v);
                for (int i = 0; i <= lon; i++)
                {
                    float u = (float)i / lon, th = u * Mathf.PI * 2;
                    var n = new Vector3(Mathf.Cos(phi) * Mathf.Cos(th), Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Sin(th));
                    verts.Add(n * radius);
                    uvs.Add(new Vector2(u, v));
                    hs.Add(n.y);
                }
            }
            var tris = new List<int>();
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a = j * (lon + 1) + i, b = a + 1, c = a + lon + 1, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            var m = new Mesh { name = "jw_sphere" };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            var cols = new Color[verts.Count];
            for (int k = 0; k < cols.Length; k++) cols[k] = Color.white;
            m.colors = cols;
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2f);
            heights = hs.ToArray();
            return m;
        }

        internal static Mesh Disc(float radius, float fadeStart, float tileMeters, int rings = 24, int segs = 72)
        {
            var verts = new List<Vector3> { Vector3.zero };
            var uvs = new List<Vector2> { Vector2.zero };
            var cols = new List<Color> { Color.white };
            for (int r = 1; r <= rings; r++)
            {
                float rr = radius * r / rings;
                float a = rr <= fadeStart ? 1f : Mathf.Clamp01(1f - (rr - fadeStart) / (radius - fadeStart));
                for (int s = 0; s < segs; s++)
                {
                    float th = s * Mathf.PI * 2 / segs;
                    var p = new Vector3(Mathf.Cos(th) * rr, 0, Mathf.Sin(th) * rr);
                    verts.Add(p);
                    uvs.Add(new Vector2(p.x / tileMeters, p.z / tileMeters));
                    cols.Add(new Color(1, 1, 1, a * a));
                }
            }
            var tris = new List<int>();
            for (int s = 0; s < segs; s++) { tris.Add(0); tris.Add(1 + (s + 1) % segs); tris.Add(1 + s); }
            for (int r = 1; r < rings; r++)
            {
                int b0 = 1 + (r - 1) * segs, b1 = 1 + r * segs;
                for (int s = 0; s < segs; s++)
                {
                    int s1 = (s + 1) % segs;
                    tris.Add(b0 + s); tris.Add(b0 + s1); tris.Add(b1 + s);
                    tris.Add(b0 + s1); tris.Add(b1 + s1); tris.Add(b1 + s);
                }
            }
            var m = new Mesh { name = "jw_disc" };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        internal static Mesh Beam(float r0, float r1, float height, int segs = 20)
        {
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color>();
            for (int s = 0; s <= segs; s++)
            {
                float th = s * Mathf.PI * 2 / segs, u = (float)s / segs;
                verts.Add(new Vector3(Mathf.Cos(th) * r0, 0, Mathf.Sin(th) * r0)); uvs.Add(new Vector2(u, 0)); cols.Add(new Color(1, 1, 1, 1));
                verts.Add(new Vector3(Mathf.Cos(th) * r1, height, Mathf.Sin(th) * r1)); uvs.Add(new Vector2(u, 1)); cols.Add(new Color(1, 1, 1, 0));
            }
            var tris = new List<int>();
            for (int s = 0; s < segs; s++)
            {
                int a = s * 2, b = a + 1, c = a + 2, d = a + 3;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(c); tris.Add(b); tris.Add(d);
            }
            var m = new Mesh { name = "jw_beam" };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        internal static Mesh Ribbon(int segs)
        {
            var m = new Mesh { name = "jw_ribbon" };
            m.MarkDynamic();
            var verts = new Vector3[(segs + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * 6];
            for (int s = 0; s <= segs; s++)
            {
                uvs[s * 2] = new Vector2((float)s / segs, 0);
                uvs[s * 2 + 1] = new Vector2((float)s / segs, 1);
            }
            for (int s = 0; s < segs; s++)
            {
                int a = s * 2;
                tris[s * 6 + 0] = a; tris[s * 6 + 1] = a + 1; tris[s * 6 + 2] = a + 2;
                tris[s * 6 + 3] = a + 2; tris[s * 6 + 4] = a + 1; tris[s * 6 + 5] = a + 3;
            }
            m.vertices = verts; m.uv = uvs; m.colors = cols; m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            return m;
        }
    }

    internal static class Fx
    {
        internal static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return go;
        }

        internal static ParticleSystem NewPS(string name, Transform parent, Material mat, int max, bool world)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 5f;
            main.maxParticles = max;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startSpeed = 0f;
            main.startLifetime = 5f;
            main.startSize = 1f;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var sh = ps.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 4f;
            r.minParticleSize = 0f;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            return ps;
        }

        internal static void Flap(ParticleSystem ps, float flapsPerLife)
        {
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 2;
            tsa.numTilesY = 1;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 1));
            tsa.cycleCount = Mathf.Max(1, Mathf.RoundToInt(flapsPerLife));
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 1.99f);
        }

        internal static void FadeInOut(ParticleSystem ps, float inFrac = 0.12f, float outFrac = 0.25f)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, inFrac), new GradientAlphaKey(1, 1f - outFrac), new GradientAlphaKey(0, 1) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        internal static ParticleSystem.MinMaxGradient RandomColors(params Color[] cols)
        {
            var g = new Gradient();
            var keys = new GradientColorKey[Mathf.Min(cols.Length, 8)];
            for (int i = 0; i < keys.Length; i++) keys[i] = new GradientColorKey(cols[i], keys.Length == 1 ? 0 : (float)i / (keys.Length - 1));
            float alpha = cols.Length > 0 ? cols[0].a : 1f;
            g.SetKeys(keys, new[] { new GradientAlphaKey(alpha, 0), new GradientAlphaKey(alpha, 1) });
            g.mode = GradientMode.Fixed;
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }
    }

    internal sealed class Billboard : MonoBehaviour
    {
        internal float Spin;
        float angle;

        void LateUpdate()
        {
            var cam = LiveEvent.ViewCamera;
            if (!cam) return;
            angle += Spin * Time.deltaTime;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up) * Quaternion.Euler(0, 0, angle);
        }
    }

    internal sealed class Wings : MonoBehaviour
    {
        sealed class Set
        {
            public VRRig Rig;
            public Transform Root, Left, Right;
            public Material Mat;
            public float Phase, Hue;
        }

        readonly List<Set> sets = new List<Set>();
        Material template;
        Mesh leftMesh, rightMesh;
        float scanTimer;
        internal float Amount;
        internal float Target;

        internal void Init(Material additive)
        {
            template = additive;
            rightMesh = MeshKit.Quad(0.62f, 0.62f, new Vector2(0f, 0.5f));
            leftMesh = MeshKit.Quad(0.62f, 0.62f, new Vector2(1f, 0.5f), true);
        }

        void Update()
        {
            Amount = Mathf.MoveTowards(Amount, Target, Time.deltaTime * 0.8f);
            if (Amount <= 0f && Target <= 0f) return;
            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f) { scanTimer = 1.5f; Rescan(); }
        }

        void Rescan()
        {
            sets.RemoveAll(s =>
            {
                if (s.Rig) return false;
                if (s.Root) Destroy(s.Root.gameObject);
                if (s.Mat) Destroy(s.Mat);
                return true;
            });
            VRRig local = GorillaTagger.hasInstance && GorillaTagger.Instance ? GorillaTagger.Instance.offlineVRRig : null;
            var activeRigs = VRRigCache.ActiveRigs;
            if (activeRigs != null)
            {
                for (int i = 0; i < activeRigs.Count; i++)
                {
                    var rig = activeRigs[i];
                    if (!rig || rig == local || rig.isOfflineVRRig || sets.Exists(s => s.Rig == rig)) continue;
                    sets.Add(Build(rig));
                }
            }
        }

        Set Build(VRRig rig)
        {
            var s = new Set { Rig = rig, Phase = Random.value * 10f, Hue = Random.value };
            var c = Color.HSVToRGB(Mathf.Repeat(0.5f + s.Hue * 0.45f, 1f), 0.55f, 1f);
            c.a = 0.9f;
            s.Mat = Mats.Make(template, Tex.Wing, c);
            var root = new GameObject("jw_wings");
            root.transform.SetParent(transform, false);
            s.Root = root.transform;
            s.Right = Fx.MeshObject("r", s.Root, rightMesh, s.Mat).transform;
            s.Left = Fx.MeshObject("l", s.Root, leftMesh, s.Mat).transform;
            return s;
        }

        void LateUpdate()
        {
            if (sets.Count == 0) return;
            float t = Time.time;
            foreach (var s in sets)
            {
                bool on = Amount > 0.001f && s.Rig && s.Rig.gameObject.activeInHierarchy;
                if (s.Root.gameObject.activeSelf != on) s.Root.gameObject.SetActive(on);
                if (!on) continue;
                var rt = s.Rig.transform;
                var anchor = s.Rig.bodyTransform ? s.Rig.bodyTransform : rt;
                float k = Mathf.Max(0.2f, s.Rig.scaleFactor);
                var fwd = Vector3.ProjectOnPlane(rt.forward, Vector3.up);
                if (fwd.sqrMagnitude < 0.001f) fwd = rt.forward;
                fwd.Normalize();
                s.Root.SetPositionAndRotation(anchor.position - fwd * 0.17f * k + Vector3.up * 0.06f * k, Quaternion.LookRotation(fwd, Vector3.up));
                s.Root.localScale = Vector3.one * k * Mathf.SmoothStep(0f, 1f, Amount);
                float flap = 18f + 40f * (0.5f + 0.5f * Mathf.Sin(t * 7.5f + s.Phase));
                s.Right.localRotation = Quaternion.Euler(0f, flap, -12f);
                s.Left.localRotation = Quaternion.Euler(0f, -flap, 12f);
                var c = Color.HSVToRGB(Mathf.Repeat(0.5f + s.Hue * 0.45f + t * 0.03f, 1f), 0.5f, 1f);
                c.a = 0.85f;
                s.Mat.SetColor("_BaseColor", c);
            }
        }

        void OnDestroy()
        {
            foreach (var s in sets) if (s.Mat) Destroy(s.Mat);
            if (leftMesh) Destroy(leftMesh);
            if (rightMesh) Destroy(rightMesh);
        }
    }

    internal static class WorldHider
    {
        static readonly List<Renderer> hidden = new List<Renderer>();
        static readonly HashSet<int> hiddenIds = new HashSet<int>();
        static readonly HashSet<int> keptIds = new HashSet<int>();
        static readonly List<Terrain> terrains = new List<Terrain>();
        static readonly List<KeyValuePair<AudioSource, float>> quieted = new List<KeyValuePair<AudioSource, float>>();
        static readonly HashSet<int> audioSeen = new HashSet<int>();

        static bool envSaved;
        static bool fog;
        static AmbientMode ambientMode;
        static Color ambientLight, ambientSky, ambientEquator, ambientGround;
        static SphericalHarmonicsL2 ambientProbe;
        static Light sun;
        static float farClip = -1f;
        static Camera farCam;

        internal static bool Active { get; private set; }

        internal static void Hide(Transform keep)
        {
            Active = true;
            hidden.Clear(); hiddenIds.Clear(); keptIds.Clear();
            Scan(keep);
            terrains.Clear();
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!t.drawHeightmap) continue;
                t.drawHeightmap = false;
                t.drawTreesAndFoliage = false;
                terrains.Add(t);
            }
        }

        internal static void Scan(Transform keep)
        {
            if (!Active) return;
            Transform player = GTPlayer.hasInstance ? GTPlayer.Instance.transform : null;
            Transform tagger = GorillaTagger.hasInstance ? GorillaTagger.Instance.transform : null;
            var cam = LiveEvent.ViewCamera;
            Transform view = cam ? cam.transform : null;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r) continue;
                int id = r.GetInstanceID();
                if (keptIds.Contains(id)) continue;
                if (hiddenIds.Contains(id)) { if (r.enabled) r.enabled = false; continue; }
                if (!r.enabled) continue;
                if (Keep(r, keep, player, tagger) || view && r.transform.IsChildOf(view)) { keptIds.Add(id); continue; }
                r.enabled = false;
                hidden.Add(r);
                hiddenIds.Add(id);
            }
        }

        static bool Keep(Renderer r, Transform keep, Transform player, Transform tagger)
        {
            var go = r.gameObject;
            if (!go.scene.IsValid() || go.scene.name == "DontDestroyOnLoad") return true;
            var t = r.transform;
            if (keep && t.IsChildOf(keep)) return true;
            if (player && t.IsChildOf(player)) return true;
            if (tagger && t.IsChildOf(tagger)) return true;
            if (go.layer == 5) return true;
            if (r.GetComponentInParent<VRRig>()) return true;
            if (r.GetComponentInParent<Canvas>()) return true;
            return false;
        }

        internal static void Restore()
        {
            foreach (var r in hidden) if (r) r.enabled = true;
            hidden.Clear(); hiddenIds.Clear(); keptIds.Clear();
            foreach (var t in terrains) if (t) { t.drawHeightmap = true; t.drawTreesAndFoliage = true; }
            terrains.Clear();
            Active = false;
        }

        internal static void QuietGameAudio(AudioSource mine)
        {
            foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!a || a == mine) continue;
                int id = a.GetInstanceID();
                if (audioSeen.Contains(id)) continue;
                audioSeen.Add(id);
                var go = a.gameObject;
                if (!go.scene.IsValid() || go.scene.name == "DontDestroyOnLoad") continue;
                if (a.GetComponentInParent<VRRig>()) continue;
                if (GTPlayer.hasInstance && a.transform.IsChildOf(GTPlayer.Instance.transform)) continue;
                if (GorillaTagger.hasInstance && a.transform.IsChildOf(GorillaTagger.Instance.transform)) continue;
                quieted.Add(new KeyValuePair<AudioSource, float>(a, a.volume));
                a.volume *= 0.12f;
            }
        }

        internal static void RestoreGameAudio()
        {
            foreach (var kv in quieted) if (kv.Key) kv.Key.volume = kv.Value;
            quieted.Clear();
            audioSeen.Clear();
        }

        internal static void ApplyEnvironment(Camera cam, Light eventSun, Color ambient)
        {
            if (!envSaved)
            {
                fog = RenderSettings.fog;
                ambientMode = RenderSettings.ambientMode;
                ambientLight = RenderSettings.ambientLight;
                ambientSky = RenderSettings.ambientSkyColor;
                ambientEquator = RenderSettings.ambientEquatorColor;
                ambientGround = RenderSettings.ambientGroundColor;
                ambientProbe = RenderSettings.ambientProbe;
                sun = RenderSettings.sun;
                envSaved = true;
            }
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = sh;
            if (eventSun) RenderSettings.sun = eventSun;
            KeepFarClip(cam);
        }

        internal static void KeepFarClip(Camera cam)
        {
            if (!cam) return;
            if (farCam != cam) { if (farCam && farClip > 0) farCam.farClipPlane = farClip; farCam = cam; farClip = cam.farClipPlane; }
            if (cam.farClipPlane < 450f) cam.farClipPlane = 450f;
        }

        internal static void RestoreEnvironment()
        {
            if (envSaved)
            {
                RenderSettings.fog = fog;
                RenderSettings.ambientMode = ambientMode;
                RenderSettings.ambientLight = ambientLight;
                RenderSettings.ambientSkyColor = ambientSky;
                RenderSettings.ambientEquatorColor = ambientEquator;
                RenderSettings.ambientGroundColor = ambientGround;
                RenderSettings.ambientProbe = ambientProbe;
                RenderSettings.sun = sun;
                envSaved = false;
            }
            if (farCam && farClip > 0) farCam.farClipPlane = farClip;
            farCam = null;
            farClip = -1f;
        }
    }

    internal sealed class LiveEvent : MonoBehaviour
    {
        internal static LiveEvent I;

        internal static Camera ViewCamera
        {
            get
            {
                if (GTPlayer.hasInstance && GTPlayer.Instance && GTPlayer.Instance.mainCamera) return GTPlayer.Instance.mainCamera;
                return Camera.main;
            }
        }

        internal bool Running { get; private set; }
        internal bool Busy { get; private set; }
        internal string Act { get; private set; } = "";
        internal float SongTime => src && src.clip ? src.time : 0f;
        internal float SongLength => EventAssets.I && EventAssets.I.Song ? EventAssets.I.Song.length : 140.6f;

        const float BeatOffset = 0.015f;
        const float BeatLen = 60f / 92.4f;
        static float B(int beat) => BeatOffset + beat * BeatLen;
        static readonly float T_DROP = B(32), T_999 = B(64), T_DISSOLVE = B(96), T_LUCID = B(104), T_POCKETS = B(130), T_FAREWELL = B(176), T_FOREVER = B(192);

        struct Pal
        {
            public Color Bottom, Horizon, Mid, Top;
            public Pal(Color b, Color h, Color m, Color t) { Bottom = b; Horizon = h; Mid = m; Top = t; }
            public static Pal Lerp(Pal a, Pal b, float t) => new Pal(Color.Lerp(a.Bottom, b.Bottom, t), Color.Lerp(a.Horizon, b.Horizon, t), Color.Lerp(a.Mid, b.Mid, t), Color.Lerp(a.Top, b.Top, t));
        }

        static readonly Pal PalBlack = new Pal(new Color(0, 0, 0), new Color(0.02f, 0.01f, 0.03f), new Color(0.01f, 0, 0.02f), new Color(0, 0, 0));
        static readonly Pal PalDream = new Pal(new Color(0.04f, 0.02f, 0.10f), new Color(0.62f, 0.20f, 0.58f), new Color(0.20f, 0.07f, 0.38f), new Color(0.03f, 0.01f, 0.09f));
        static readonly Pal Pal999 = new Pal(new Color(0.02f, 0.02f, 0.10f), new Color(0.40f, 0.22f, 0.78f), new Color(0.12f, 0.07f, 0.36f), new Color(0.02f, 0.01f, 0.08f));
        static readonly Pal PalLucid = new Pal(new Color(0.01f, 0.04f, 0.08f), new Color(0.10f, 0.55f, 0.62f), new Color(0.05f, 0.18f, 0.35f), new Color(0.01f, 0.02f, 0.07f));
        static readonly Pal PalPockets = new Pal(new Color(0.06f, 0.01f, 0.06f), new Color(0.88f, 0.25f, 0.45f), new Color(0.35f, 0.05f, 0.35f), new Color(0.05f, 0f, 0.08f));
        static readonly Pal PalFarewell = new Pal(new Color(0.10f, 0.04f, 0.08f), new Color(1f, 0.55f, 0.35f), new Color(0.70f, 0.35f, 0.55f), new Color(0.20f, 0.12f, 0.40f));
        static readonly Pal PalForever = new Pal(new Color(0.02f, 0.01f, 0.05f), new Color(0.55f, 0.30f, 0.75f), new Color(0.15f, 0.10f, 0.35f), new Color(0.02f, 0.01f, 0.06f));

        static readonly Color[] BugColors =
        {
            new Color(0.45f, 0.95f, 1f), new Color(1f, 0.5f, 0.85f), new Color(0.75f, 0.6f, 1f),
            new Color(1f, 1f, 1f), new Color(1f, 0.85f, 0.45f), new Color(0.55f, 1f, 0.85f)
        };

        sealed class Juice
        {
            public GameObject Go;
            public Transform T, Head, HandL, HandR, Chest, Pelvis;
            public Transform[] Bones;
            public Animator Anim;
            public SkinnedMeshRenderer Face;
            public int Jaw = -1, BlinkL = -1, BlinkR = -1;
            public Vector3 Pos, PosFrom, PosTo;
            public float PosT = 1f, PosDur = 1f;
            public float Scale, ScaleFrom, ScaleTo, ScaleT = 1f, ScaleDur = 1f;
            public bool Pop;
            public float Speed = 1f, SpeedTo = 1f;
            public float BlinkTimer = 2f, BlinkT = -1f, JawW;
            public bool LipSync = true;
        }

        sealed class Expander
        {
            public Transform T;
            public Material M;
            public Color C;
            public float Age, Dur, S0, S1;
        }

        Transform stage;
        Mesh quad;
        AudioSource src;
        Light sunLight, rimLight;
        Wings wings;
        readonly List<Material> owned = new List<Material>();
        readonly List<Mesh> ownedMeshes = new List<Mesh>();

        Mesh skyMesh;
        float[] skyH;
        Color[] skyCols;
        Pal pal = PalBlack, palFrom = PalBlack, palTo = PalBlack;
        float palT = 1f, palDur = 1f;
        float skyBright, skyBrightTo;
        Material mFloor, mFloorGlow, mStars, mRingTpl, mGlowTpl;
        float starA, starTarget;

        ParticleSystem stars, twinkle, ambient, puffs, wisps, swarm, bfBurst, sparkBurst, fireworks, coinsL, coinsR, bubbles, stream, implode, constellation;

        Transform orb;
        Material mOrbCore, mOrbFlare;
        float orbScale, orbTarget, orbSpeed = 1f;

        readonly List<Transform> beams = new List<Transform>();
        readonly List<Material> beamMats = new List<Material>();
        readonly List<Transform> halos = new List<Transform>();
        readonly List<Material> haloMats = new List<Material>();
        readonly List<Expander> expanders = new List<Expander>();
        readonly List<Mesh> auroraMeshes = new List<Mesh>();
        Material mAurora;
        bool beamsOn, halosOn, ripplesOn, fireworksOn, coinsOn, auroraOn, rumble;
        float beamA, haloA, auroraA, beamHue;

        Canvas titleCanvas;
        CanvasGroup titleGroup;
        Text titleMain, titleSub;
        float titleA, titleTo, titleSpeed = 1f;

        Transform flash;
        Material flashMat;
        float flashA;
        Coroutine flashFade;

        Juice main;
        readonly List<Juice> clones = new List<Juice>();
        Vector3 home;
        float S, D, eyeY;

        readonly float[] spec = new float[512];
        float peakLow = 1e-4f, peakVocal = 1e-4f, lowN, prevLowN, vocalN, kick, beatPulse;
        int lastBeat = -999;
        float lastKick, rumbleTimer;
        float gravBlend, roomTimer;
        bool gravityAllowed;

        readonly List<KeyValuePair<float, Action>> cues = new List<KeyValuePair<float, Action>>();
        int cueIdx;
        bool abort;
        float scanTimer, audioTimer, startedAt;

        Vector3[] conStart, conTarget, conVel;
        float[] conDelay, conSize;
        ParticleSystem.Particle[] conParts;
        int conCount;
        float conT, conDur, conScatterT;
        bool conScatter;

        void Awake() => I = this;

        internal void Begin()
        {
            if (Running || Busy) return;
            if (!EventAssets.I || !EventAssets.I.Ready) return;
            if (!GTPlayer.hasInstance || !ViewCamera) { Plugin.Log.LogWarning("player not ready yet"); return; }
            StartCoroutine(Run());
        }

        internal void End()
        {
            if (Running) abort = true;
        }

        IEnumerator Run()
        {
            Running = true;
            Busy = true;
            abort = false;
            Act = "Opening the dream";
            EnsureFlash();
            yield return FadeFlash(1f, 0.6f);
            bool built = false;
            try
            {
                try { BuildStage(); built = true; }
                catch (Exception e) { Plugin.Log.LogError("stage build failed: " + e); abort = true; }

                if (built)
                {
                    if (Plugin.HideWorld.Value) WorldHider.Hide(stage);
                    WorldHider.ApplyEnvironment(ViewCamera, sunLight, new Color(0.38f, 0.32f, 0.46f));
                    if (Plugin.MuteGameAudio.Value) WorldHider.QuietGameAudio(src);
                    BuildCues();
                    src.volume = Plugin.Volume.Value;
                    src.Play();
                    startedAt = Time.time;
                    Busy = false;
                    flashFade = StartCoroutine(FadeFlash(0f, 1.8f));
                    while (!abort)
                    {
                        if (!src.isPlaying && Application.isFocused && Time.time - startedAt > 3f) break;
                        yield return null;
                    }
                }
                Busy = true;
                Act = "Waking up";
                if (flashFade != null) StopCoroutine(flashFade);
                yield return FadeFlash(1f, abort ? 0.35f : 1.6f);
            }
            finally
            {
                Teardown();
            }
            yield return FadeFlash(0f, 1.1f);
            DestroyFlash();
            Act = "";
            Busy = false;
            Running = false;
        }

        void OnDestroy() { if (Running) Teardown(); DestroyFlash(); }
        void OnApplicationQuit() { if (Running) Teardown(); }

        void Teardown()
        {
            try
            {
                if (src) src.Stop();
                WorldHider.Restore();
                WorldHider.RestoreEnvironment();
                WorldHider.RestoreGameAudio();
            }
            catch (Exception e) { Plugin.Log.LogError("restore failed: " + e); }
            if (stage) Destroy(stage.gameObject);
            stage = null;
            foreach (var m in owned) if (m) Destroy(m);
            owned.Clear();
            foreach (var m in ownedMeshes) if (m) Destroy(m);
            ownedMeshes.Clear();
            beams.Clear(); beamMats.Clear(); halos.Clear(); haloMats.Clear(); expanders.Clear(); auroraMeshes.Clear();
            clones.Clear();
            main = null;
            conCount = 0;
            cues.Clear();
            gravBlend = 0f;
            roomTimer = 0f;
        }

        Material Own(Material m) { owned.Add(m); return m; }
        Mesh Own(Mesh m) { ownedMeshes.Add(m); return m; }

        void BuildStage()
        {
            var a = EventAssets.I;
            S = Mathf.Max(4f, Plugin.JuiceScale.Value);
            D = Mathf.Max(20f, Plugin.StageDistance.Value);
            var cam = ViewCamera;
            var head = cam.transform.position;
            var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            float ground = FindGround(head);
            eyeY = Mathf.Clamp(head.y - ground, 0.4f, 3f);

            var root = new GameObject("JuiceWrldStage");
            DontDestroyOnLoad(root);
            stage = root.transform;
            stage.SetPositionAndRotation(new Vector3(head.x, ground, head.z), Quaternion.LookRotation(fwd, Vector3.up));
            home = new Vector3(0f, -0.1f * S, D);

            src = root.AddComponent<AudioSource>();
            src.clip = a.Song;
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.priority = 0;
            src.dopplerLevel = 0f;
            src.bypassReverbZones = true;
            src.bypassEffects = true;
            src.bypassListenerEffects = true;

            var sunGo = new GameObject("sun");
            sunGo.transform.SetParent(stage, false);
            sunGo.transform.localRotation = Quaternion.Euler(32f, 0f, 0f);
            sunLight = sunGo.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.intensity = 1.15f;
            sunLight.shadows = LightShadows.None;
            var rimGo = new GameObject("rim");
            rimGo.transform.SetParent(stage, false);
            rimGo.transform.localRotation = Quaternion.Euler(28f, 180f, 0f);
            rimLight = rimGo.AddComponent<Light>();
            rimLight.type = LightType.Directional;
            rimLight.intensity = 1.3f;
            rimLight.shadows = LightShadows.None;

            quad = Own(MeshKit.Quad(1f, 1f, new Vector2(0.5f, 0.5f)));
            BuildSky(a);
            BuildFloor(a);
            BuildParticles(a);
            BuildOrb(a);
            BuildBeams(a);
            BuildHalos(a);
            BuildAurora(a);
            BuildTitles();

            wings = root.AddComponent<Wings>();
            wings.Init(a.Additive);

            main = SpawnJuice("JuiceWrld", home);
            clones.Add(SpawnJuice("JuiceWrld_L", new Vector3(-1.55f * S, -0.1f * 0.62f * S, D + 12f)));
            clones.Add(SpawnJuice("JuiceWrld_R", new Vector3(1.55f * S, -0.1f * 0.62f * S, D + 12f)));

            skyBright = 0f; skyBrightTo = 0f;
            pal = palFrom = palTo = PalBlack;
            starA = starTarget = 0f;
            beamA = haloA = auroraA = 0f;
            beamsOn = halosOn = ripplesOn = fireworksOn = coinsOn = auroraOn = rumble = false;
            orbScale = orbTarget = 0f;
            titleA = titleTo = 0f;
            lastBeat = -999;
            peakLow = peakVocal = 1e-4f;
        }

        float FindGround(Vector3 head)
        {
            float y = head.y - 1.0f, best = float.MaxValue;
            Transform p = GTPlayer.hasInstance ? GTPlayer.Instance.transform : null;
            Transform g = GorillaTagger.hasInstance ? GorillaTagger.Instance.transform : null;
            foreach (var h in Physics.RaycastAll(head + Vector3.up * 0.05f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                var t = h.collider.transform;
                if (p && t.IsChildOf(p)) continue;
                if (g && t.IsChildOf(g)) continue;
                if (h.collider.GetComponentInParent<VRRig>()) continue;
                if (h.distance < best) { best = h.distance; y = h.point.y; }
            }
            return y;
        }

        void BuildSky(EventAssets a)
        {
            skyMesh = Own(MeshKit.Sphere(175f, 64, 32, out skyH));
            skyCols = new Color[skyH.Length];
            var go = Fx.MeshObject("sky", stage, skyMesh, Own(Mats.Make(a.Opaque, Tex.White, Color.white)));
            go.transform.localPosition = new Vector3(0f, eyeY, 0f);
        }

        void BuildFloor(EventAssets a)
        {
            mFloor = Own(Mats.Make(a.Alpha, Tex.CloudTile, new Color(0.85f, 0.75f, 1f, 0.9f)));
            var f = Fx.MeshObject("clouds", stage, Own(MeshKit.Disc(165f, 55f, 26f)), mFloor);
            f.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            mFloorGlow = Own(Mats.Make(a.Additive, Tex.CloudTile, new Color(0.5f, 0.3f, 0.8f, 0.45f), -2));
            mFloorGlow.SetTextureScale("_BaseMap", new Vector2(0.55f, 0.55f));
            var g = Fx.MeshObject("cloudglow", stage, Own(MeshKit.Disc(165f, 70f, 26f)), mFloorGlow);
            g.transform.localPosition = new Vector3(0f, -1.6f, 0f);
        }

        void BuildParticles(EventAssets a)
        {
            mGlowTpl = Own(Mats.Make(a.Additive, Tex.Glow, Color.white));
            var mSpark = Own(Mats.Make(a.Additive, Tex.Sparkle, Color.white));
            var mBug = Own(Mats.Make(a.Additive, Tex.Butterfly, Color.white));
            var mCoin = Own(Mats.Make(a.Alpha, Tex.Coin, Color.white));
            var mPuff = Own(Mats.Make(a.Alpha, Tex.CloudPuff, Color.white, -1));
            mRingTpl = Own(Mats.Make(a.Alpha, Tex.Ring, Color.white));
            mStars = Own(Mats.Make(a.Additive, Tex.Glow, new Color(1, 1, 1, 0)));

            stars = Fx.NewPS("stars", stage, mStars, 1500, false);
            stars.transform.localPosition = new Vector3(0f, eyeY, 0f);
            stars.Play();
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < 1300; i++)
            {
                var d = Random.onUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.95f + 0.02f;
                ep.position = d.normalized * Random.Range(140f, 160f);
                ep.startSize = Random.Range(0.35f, 1.5f) * (Random.value < 0.06f ? 2.2f : 1f);
                ep.startLifetime = 100000f;
                ep.startColor = Color.Lerp(Color.white, BugColors[Random.Range(0, BugColors.Length)], Random.Range(0f, 0.4f));
                stars.Emit(ep, 1);
            }

            twinkle = Fx.NewPS("twinkle", stage, mSpark, 200, false);
            twinkle.transform.localPosition = new Vector3(0f, eyeY, 0f);
            {
                var m = twinkle.main; m.startLifetime = 1.4f; m.startSize = new ParticleSystem.MinMaxCurve(2f, 4.5f);
                var sh = twinkle.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 145f; sh.radiusThickness = 0f; sh.rotation = new Vector3(-90f, 0f, 0f);
                var sz = twinkle.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.5f, 1), new Keyframe(1, 0)));
                var rot = twinkle.main; rot.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI);
            }

            ambient = Fx.NewPS("ambient", stage, mGlowTpl, 400, false);
            ambient.transform.localPosition = new Vector3(0f, eyeY + 2f, 8f);
            {
                var m = ambient.main; m.startLifetime = 7f; m.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.35f); m.startColor = Fx.RandomColors(BugColors);
                var sh = ambient.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(70f, 18f, 70f);
                var v = ambient.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local; v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(0.15f, 0.45f); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var n = ambient.noise; n.enabled = true; n.strength = 0.5f; n.frequency = 0.25f;
                Fx.FadeInOut(ambient, 0.2f, 0.3f);
                var em = ambient.emission; em.rateOverTime = 35f;
            }

            puffs = Fx.NewPS("puffs", stage, mPuff, 220, false);
            puffs.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            {
                var m = puffs.main; m.duration = 40f; m.startLifetime = 40f; m.prewarm = true; m.startSize = new ParticleSystem.MinMaxCurve(14f, 32f);
                m.startColor = Fx.RandomColors(new Color(0.9f, 0.8f, 1f, 0.45f), new Color(1f, 0.8f, 0.95f, 0.4f), new Color(0.8f, 0.9f, 1f, 0.4f));
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var sh = puffs.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Donut; sh.radius = 92f; sh.donutRadius = 62f; sh.rotation = new Vector3(90f, 0f, 0f);
                var n = puffs.noise; n.enabled = true; n.strength = 0.4f; n.frequency = 0.05f;
                var em = puffs.emission; em.rateOverTime = 5f;
                Fx.FadeInOut(puffs, 0.15f, 0.2f);
                var r = puffs.GetComponent<ParticleSystemRenderer>(); r.maxParticleSize = 20f;
            }

            wisps = Butterflies("wisps", 160, false, new Vector3(0f, eyeY, 0f), 8f, 0.6f, 0.35f, 0.65f, 9f);
            {
                var v = wisps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local; v.orbitalY = 0.15f;
            }
            wisps.GetComponent<ParticleSystemRenderer>().sharedMaterial = mBug;

            swarm = Butterflies("swarm", 600, false, new Vector3(0f, 1.0f * S, D), 1.15f * S, 0.35f, 0.9f, 2.3f, 12f);
            {
                var v = swarm.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local; v.orbitalY = 0.28f; v.radial = 0.05f;
            }
            swarm.GetComponent<ParticleSystemRenderer>().sharedMaterial = mBug;

            stream = Butterflies("stream", 600, false, new Vector3(0f, 0.9f * S, D), 0.5f * S, 1f, 0.9f, 2.2f, 7f);
            {
                var v = stream.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
                v.x = new ParticleSystem.MinMaxCurve(-1f, 1f); v.y = new ParticleSystem.MinMaxCurve(5f, 10f); v.z = new ParticleSystem.MinMaxCurve(-1f, 1f);
            }
            stream.GetComponent<ParticleSystemRenderer>().sharedMaterial = mBug;

            bfBurst = Fx.NewPS("bfBurst", stage, mBug, 3000, true);
            {
                var m = bfBurst.main; m.startColor = Fx.RandomColors(BugColors);
                var lv = bfBurst.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 1000f; lv.drag = 0.9f; lv.multiplyDragByParticleSize = false; lv.multiplyDragByParticleVelocity = false;
                var n = bfBurst.noise; n.enabled = true; n.strength = 0.8f; n.frequency = 0.2f;
                Fx.Flap(bfBurst, 40f);
                Fx.FadeInOut(bfBurst, 0.03f, 0.35f);
                bfBurst.Play();
            }

            sparkBurst = Fx.NewPS("sparkBurst", stage, mSpark, 2500, true);
            {
                var lv = sparkBurst.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 1000f; lv.drag = 1.6f; lv.multiplyDragByParticleSize = false; lv.multiplyDragByParticleVelocity = false;
                var sz = sparkBurst.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
                var rot = sparkBurst.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
                sparkBurst.Play();
            }

            fireworks = Fx.NewPS("fireworks", stage, mGlowTpl, 3500, true);
            {
                var m = fireworks.main; m.gravityModifier = 0.35f;
                var lv = fireworks.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 1000f; lv.drag = 0.7f; lv.multiplyDragByParticleSize = false; lv.multiplyDragByParticleVelocity = false;
                var tr = fireworks.trails; tr.enabled = true; tr.ratio = 1f; tr.lifetime = 0.35f; tr.inheritParticleColor = true; tr.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0)); tr.dieWithParticles = true;
                Fx.FadeInOut(fireworks, 0.01f, 0.4f);
                fireworks.GetComponent<ParticleSystemRenderer>().trailMaterial = mGlowTpl;
                fireworks.Play();
            }

            coinsL = Coins("coinsL", mCoin);
            coinsR = Coins("coinsR", mCoin);

            bubbles = Fx.NewPS("bubbles", stage, Own(Mats.Make(a.Additive, Tex.Ring, Color.white)), 300, false);
            bubbles.transform.localPosition = new Vector3(0f, -0.5f, 10f);
            {
                var m = bubbles.main; m.startLifetime = 14f; m.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.5f);
                m.startColor = Fx.RandomColors(new Color(0.6f, 1f, 1f, 0.8f), new Color(1f, 0.7f, 0.95f, 0.8f), new Color(0.8f, 0.8f, 1f, 0.8f));
                var sh = bubbles.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(44f, 1f, 44f);
                var v = bubbles.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local; v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(0.35f, 0.9f); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var n = bubbles.noise; n.enabled = true; n.strength = 0.35f; n.frequency = 0.2f;
                Fx.FadeInOut(bubbles, 0.1f, 0.2f);
            }

            implode = Fx.NewPS("implode", stage, mSpark, 800, false);
            implode.transform.localPosition = new Vector3(0f, 0.95f * S, D);
            {
                var m = implode.main; m.startLifetime = 3.6f; m.startSpeed = -7.5f; m.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.6f); m.startColor = Fx.RandomColors(BugColors);
                var sh = implode.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 27f; sh.radiusThickness = 0f;
                Fx.FadeInOut(implode, 0.2f, 0.1f);
            }

            constellation = Fx.NewPS("constellation", stage, mSpark, 600, false);
            constellation.GetComponent<ParticleSystemRenderer>().maxParticleSize = 8f;
            constellation.Play();
        }

        ParticleSystem Butterflies(string name, int max, bool world, Vector3 pos, float radius, float thickness, float sizeMin, float sizeMax, float life)
        {
            var ps = Fx.NewPS(name, stage, mGlowTpl, max, world);
            ps.transform.localPosition = pos;
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.75f, life);
            m.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            m.startColor = Fx.RandomColors(BugColors);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius; sh.radiusThickness = thickness;
            var n = ps.noise; n.enabled = true; n.strength = 1.2f; n.frequency = 0.18f; n.scrollSpeed = 0.2f;
            Fx.Flap(ps, life * 7f);
            Fx.FadeInOut(ps, 0.1f, 0.25f);
            return ps;
        }

        ParticleSystem Coins(string name, Material mat)
        {
            var ps = Fx.NewPS(name, stage, mat, 900, true);
            var m = ps.main;
            m.startLifetime = 5f;
            m.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            m.gravityModifier = 0.45f;
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 38f; sh.radius = 0.9f; sh.rotation = new Vector3(90f, 0f, 0f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            Fx.FadeInOut(ps, 0.02f, 0.2f);
            return ps;
        }

        void BuildOrb(EventAssets a)
        {
            var go = new GameObject("orb");
            go.transform.SetParent(stage, false);
            go.transform.localPosition = new Vector3(0f, 0.95f * S, D);
            orb = go.transform;
            var quad = Own(MeshKit.Quad(1f, 1f, new Vector2(0.5f, 0.5f)));
            mOrbCore = Own(Mats.Make(a.Additive, Tex.Glow, new Color(1f, 0.45f, 0.9f, 1f)));
            mOrbFlare = Own(Mats.Make(a.Additive, Tex.Sparkle, new Color(0.8f, 1f, 1f, 1f)));
            var core = Fx.MeshObject("core", orb, quad, mOrbCore);
            core.AddComponent<Billboard>().Spin = 8f;
            var flare = Fx.MeshObject("flare", orb, quad, mOrbFlare);
            flare.transform.localScale = Vector3.one * 0.7f;
            flare.AddComponent<Billboard>().Spin = -25f;
            orb.localScale = Vector3.zero;
        }

        void BuildBeams(EventAssets a)
        {
            var mesh = Own(MeshKit.Beam(0.5f, 0.42f * S, 5.5f * S));
            for (int i = 0; i < 10; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                int k = i / 2;
                var m = Own(Mats.Make(a.Additive, Tex.White, new Color(1, 1, 1, 0)));
                var go = Fx.MeshObject("beam" + i, stage, mesh, m);
                go.transform.localPosition = new Vector3(side * (0.45f + k * 0.42f) * S, -2f, D + 4f + k * 4f);
                beams.Add(go.transform);
                beamMats.Add(m);
            }
        }

        void BuildHalos(EventAssets a)
        {
            var quad = Own(MeshKit.Quad(1f, 1f, new Vector2(0.5f, 0.5f)));
            float[] sizes = { 1.9f, 2.6f, 3.4f };
            Color[] cols = { new Color(0.45f, 0.95f, 1f), new Color(1f, 0.45f, 0.85f), new Color(1f, 1f, 1f) };
            for (int i = 0; i < sizes.Length; i++)
            {
                var m = Own(Mats.Make(a.Additive, Tex.Ring, new Color(cols[i].r, cols[i].g, cols[i].b, 0f)));
                var go = Fx.MeshObject("halo" + i, stage, quad, m);
                go.transform.localPosition = new Vector3(0f, 1.0f * S, D + 9f + i * 3f);
                go.transform.localScale = Vector3.one * sizes[i] * S;
                halos.Add(go.transform);
                haloMats.Add(m);
            }
        }

        void BuildAurora(EventAssets a)
        {
            mAurora = Own(Mats.Make(a.Additive, Tex.White, Color.white));
            for (int i = 0; i < 3; i++)
            {
                var mesh = Own(MeshKit.Ribbon(64));
                Fx.MeshObject("aurora" + i, stage, mesh, mAurora);
                auroraMeshes.Add(mesh);
            }
        }

        void BuildTitles()
        {
            titleCanvas = UiKit.WorldCanvas("titles", stage, new Vector2(1800f, 520f), 0.022f);
            titleCanvas.transform.localPosition = new Vector3(0f, 0.6f * S, 0.62f * D);
            titleGroup = titleCanvas.GetComponent<CanvasGroup>();
            titleGroup.alpha = 0f;
            titleMain = UiKit.Glow(UiKit.Label("main", titleCanvas.transform, new Vector2(0f, 60f), new Vector2(1800f, 200f), "JUICE WRLD", 170, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold), new Color(1f, 0.35f, 0.85f, 0.9f), 4f);
            titleSub = UiKit.Glow(UiKit.Label("sub", titleCanvas.transform, new Vector2(0f, -110f), new Vector2(1800f, 90f), "", 64, Holo.Accent, TextAnchor.MiddleCenter, FontStyle.Bold), new Color(0.2f, 0.6f, 1f, 0.8f), 2f);
        }

        Juice SpawnJuice(string name, Vector3 pos)
        {
            var go = Instantiate(EventAssets.I.JuicePrefab, stage);
            go.name = name;
            var j = new Juice { Go = go, T = go.transform, Anim = go.GetComponent<Animator>() };
            j.T.localRotation = Quaternion.Euler(0f, Plugin.JuiceTurn.Value, 0f);
            j.T.localPosition = pos;
            j.Pos = pos;
            if (j.Anim)
            {
                j.Anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                j.Anim.keepAnimatorStateOnDisable = true;
                j.Anim.applyRootMotion = false;
            }
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                smr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                smr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                var mesh = smr.sharedMesh;
                if (!mesh) continue;
                int jaw = mesh.GetBlendShapeIndex("jawOpen");
                if (jaw >= 0)
                {
                    j.Face = smr;
                    j.Jaw = jaw;
                    j.BlinkL = mesh.GetBlendShapeIndex("eyeBlinkL");
                    j.BlinkR = mesh.GetBlendShapeIndex("eyeBlinkR");
                }
            }
            j.Head = FindBone(j.T, "head");
            j.HandL = FindBone(j.T, "hand_l");
            j.HandR = FindBone(j.T, "hand_r");
            j.Chest = FindBone(j.T, "spine_05") ?? j.T;
            j.Pelvis = FindBone(j.T, "pelvis");
            var smr0 = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
            j.Bones = smr0 ? smr0.bones : new Transform[0];
            j.T.localScale = Vector3.one * 0.0001f;
            go.SetActive(false);
            return j;
        }

        static Transform FindBone(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t)
            {
                var r = FindBone(c, n);
                if (r) return r;
            }
            return null;
        }

        void Show(Juice j, float scale, float dur, bool pop)
        {
            if (j == null) return;
            if (!j.Go.activeSelf) j.Go.SetActive(true);
            j.ScaleFrom = j.Scale; j.ScaleTo = scale; j.ScaleT = 0f; j.ScaleDur = Mathf.Max(0.01f, dur); j.Pop = pop;
        }

        void Dissolve(Juice j, float dur, int count = 260)
        {
            if (j == null || !j.Go.activeSelf) return;
            BurstFromBody(j, count, 9f);
            j.ScaleFrom = j.Scale; j.ScaleTo = 0f; j.ScaleT = 0f; j.ScaleDur = Mathf.Max(0.01f, dur); j.Pop = false;
        }

        void MoveTo(Juice j, Vector3 pos, float dur)
        {
            j.PosFrom = j.Pos; j.PosTo = pos; j.PosT = 0f; j.PosDur = Mathf.Max(0.01f, dur);
        }

        void Dance(Juice j, string state, float fade, bool restart = false)
        {
            if (j == null || !j.Anim || !j.Go.activeInHierarchy) return;
            if (restart || fade <= 0f) j.Anim.Play(state, 0, 0f);
            else j.Anim.CrossFadeInFixedTime(state, fade);
        }

        void BuildCues()
        {
            cues.Clear();
            cueIdx = 0;
            Cue(0f, () =>
            {
                Act = "Intro";
                SetPalette(PalDream, 9f);
                skyBrightTo = 1f;
                starTarget = 1f;
                ambient.Play();
                puffs.Play();
                twinkle.Play();
                SetRate(twinkle, 18f);
                orbTarget = 0.14f * S; orbSpeed = 0.25f;
            });
            Cue(3.0f, () => ShowTitle("JUICE WRLD", "EMPTY OUT YOUR POCKETS", 0.7f));
            Cue(7.5f, () => SetRate(wisps, 3.5f));
            Cue(12.6f, () => HideTitle(0.6f));
            Cue(13.0f, () => { SetRate(implode, 80f); orbTarget = 0.5f * S; orbSpeed = 0.06f; rumble = true; });
            Cue(T_DROP, Drop);
            Cue(B(40), () => Dance(main, "Dance_Order2", 0.7f));
            Cue(T_999, Act999);
            Cue(B(78), () => Dance(main, "Dance_Order6", 0.6f));
            Cue(T_DISSOLVE, ActDissolve);
            Cue(B(102), () => Dissolve(main, 0.9f, 320));
            Cue(T_LUCID, ActLucid);
            Cue(B(128), () => Dissolve(main, 0.8f, 280));
            Cue(T_POCKETS, ActPockets);
            Cue(B(158), () => Dance(main, "Dance_Order9", 1.1f));
            Cue(T_FAREWELL, ActFarewell);
            Cue(T_FOREVER, ActForever);
            Cue(B(196), () => ShowTitle("JUICE WRLD", "999  FOREVER", 0.4f));
            Cue(136.4f, () => { HideTitle(0.4f); starTarget = 0.7f; skyBrightTo = 0.55f; });
            cues.Sort((x, y) => x.Key.CompareTo(y.Key));
        }

        void Cue(float t, Action a) => cues.Add(new KeyValuePair<float, Action>(t, a));

        void Drop()
        {
            Act = "Arrival";
            SetRate(implode, 0f);
            rumble = false;
            var at = orb.position;
            FlashPulse(0.75f);
            Shockwave(at, new Color(1f, 0.6f, 0.95f, 1f));
            BurstButterflies(at, 340, 4f, 24f, 1f, 2.4f, 5.5f);
            BurstSparkles(at, 260, 42f, new Color(1f, 0.8f, 1f));
            orbTarget = 0f; orbSpeed = 4f;
            main.Scale = 0f;
            Show(main, S, 0.9f, true);
            Dance(main, "Dance_StartAnimation", 0f, true);
            SetRate(swarm, 38f);
            SetRate(wisps, 1.5f);
            beamsOn = true;
            halosOn = true;
            if (Plugin.PlayerWings.Value && wings) wings.Target = 1f;
            Haptic(0.8f, 0.25f);
        }

        void Act999()
        {
            Act = "999";
            Dance(main, "Dance_Order3", 1.1f);
            string[] moves = { "Dance_Order5", "Dance_Order9" };
            for (int i = 0; i < clones.Count; i++)
            {
                var c = clones[i];
                c.Scale = 0f;
                Show(c, 0.62f * S, 0.8f, true);
                Dance(c, moves[i % moves.Length], 0f, true);
                BurstButterflies(stage.TransformPoint(c.Pos + Vector3.up * 0.62f * S), 150, 6f, 14f, 0.8f, 1.8f, 4.5f);
            }
            SetPalette(Pal999, 3f);
            FormConstellation(new Vector3(0f, 2.15f * S, D + 28f), 0.13f * S, 3.4f);
        }

        void ActDissolve()
        {
            Act = "Dissolve";
            foreach (var c in clones) Dissolve(c, 0.7f, 200);
            ScatterConstellation();
            halosOn = false;
            SetRate(swarm, 16f);
        }

        void ActLucid()
        {
            Act = "Lucid";
            SetPalette(PalLucid, 3.5f);
            auroraOn = true;
            beamsOn = false;
            SetRate(bubbles, 7f);
            SetRate(swarm, 10f);
            SetRate(wisps, 4f);
            float big = 1.5f * S;
            var target = new Vector3(0f, -0.08f * big, 1.3f * D);
            main.Pos = target - Vector3.up * 0.06f * big;
            main.PosT = 1f;
            main.Scale = 0f;
            MoveTo(main, target, 4f);
            Show(main, big, 1.8f, false);
            main.Speed = main.SpeedTo = 0.72f;
            Dance(main, "Dance_Order7", 0f, true);
            BurstButterflies(stage.TransformPoint(target + Vector3.up * 1.0f * big), 260, 14f, 12f, 1f, 2.4f, 6f);
        }

        void ActPockets()
        {
            Act = "Empty Out Your Pockets";
            FlashPulse(0.7f);
            SetPalette(PalPockets, 1.2f);
            auroraOn = false;
            SetRate(bubbles, 0f);
            beamsOn = halosOn = ripplesOn = fireworksOn = coinsOn = true;
            main.Pos = home;
            main.PosT = 1f;
            main.Scale = 0f;
            Show(main, S, 0.7f, true);
            main.Speed = main.SpeedTo = 1f;
            Dance(main, "Dance_Order8", 0f, true);
            var chest = stage.TransformPoint(home + Vector3.up * 1.2f * S);
            Shockwave(chest, new Color(1f, 0.8f, 0.4f, 1f));
            BurstSparkles(chest, 300, 40f, new Color(1f, 0.85f, 0.4f));
            SetRate(swarm, 45f);
            SetRate(wisps, 2f);
            Haptic(0.7f, 0.2f);
        }

        void ActFarewell()
        {
            Act = "Farewell";
            coinsOn = fireworksOn = ripplesOn = false;
            SetPalette(PalFarewell, 4f);
            main.SpeedTo = 0.8f;
            Dance(main, "Dance_Order5", 1.5f);
            MoveTo(main, home + Vector3.up * 0.55f * S, 10f);
            SetRate(stream, 55f);
            SetRate(swarm, 25f);
        }

        void ActForever()
        {
            Act = "999 Forever";
            Dissolve(main, 2.2f, 750);
            BurstSparkles(stage.TransformPoint(main.Pos + Vector3.up * S), 250, 30f, new Color(0.9f, 0.8f, 1f));
            SetRate(stream, 0f);
            SetRate(swarm, 0f);
            beamsOn = halosOn = false;
            SetPalette(PalForever, 4f);
            FormConstellation(new Vector3(0f, 1.6f * S, D + 20f), 0.2f * S, 4.5f);
        }

        void Update()
        {
            if (!Running || !stage || !src) return;
            float dt = Time.deltaTime;
            float t = SongTime;
            src.volume = Plugin.Volume.Value;

            if (src.isPlaying)
                while (cueIdx < cues.Count && t >= cues[cueIdx].Key)
                {
                    var c = cues[cueIdx++];
                    try { c.Value(); } catch (Exception e) { Plugin.Log.LogError("cue failed: " + e); }
                }

            Analyze(dt, t);
            UpdateSky(dt);
            UpdateOrb(dt);
            UpdateBeamsAndHalos(dt, t);
            UpdateExpanders(dt);
            UpdateAurora(dt);
            UpdateConstellation(dt);
            UpdateTitles(dt);
            UpdateCoins();
            if (main != null) UpdateJuice(main, dt);
            foreach (var c in clones) UpdateJuice(c, dt);

            if (rumble)
            {
                rumbleTimer -= dt;
                if (rumbleTimer <= 0f) { rumbleTimer = 0.3f; Haptic(0.12f + 0.25f * Mathf.InverseLerp(13f, T_DROP, t), 0.12f); }
            }

            scanTimer -= dt;
            if (scanTimer <= 0f && WorldHider.Active) { scanTimer = 6f; WorldHider.Scan(stage); }
            audioTimer -= dt;
            if (audioTimer <= 0f && Plugin.MuteGameAudio.Value) { audioTimer = 8f; WorldHider.QuietGameAudio(src); }
            WorldHider.KeepFarClip(ViewCamera);

            roomTimer -= dt;
            if (roomTimer <= 0f) { roomTimer = 1f; gravityAllowed = GravityAllowed(); }
            gravBlend = Mathf.MoveTowards(gravBlend, src.isPlaying && gravityAllowed ? 1f : 0f, dt * 0.6f);
        }

        void FixedUpdate()
        {
            if (!Running || gravBlend <= 0f || !GTPlayer.hasInstance || !GTPlayer.Instance) return;
            var body = GTPlayer.Instance.bodyCollider;
            var rb = body ? body.attachedRigidbody : null;
            if (!rb || rb.isKinematic) return;
            float g = Mathf.Clamp(Plugin.GravityAmount.Value, 0.05f, 1f);
            rb.AddForce(-Physics.gravity * (1f - g) * gravBlend, ForceMode.Acceleration);
        }

        static bool GravityAllowed()
        {
            if (!Plugin.LowGravity.Value) return false;
            var ns = NetworkSystem.Instance;
            if (!ns || !ns.InRoom) return true;
            if (ns.SessionIsPrivate) return true;
            var mode = ns.GameModeString;
            return !string.IsNullOrEmpty(mode) && mode.ToUpperInvariant().Contains("MODDED");
        }

        void Analyze(float dt, float t)
        {
            if (src.isPlaying) src.GetSpectrumData(spec, 0, FFTWindow.BlackmanHarris);
            float low = 0f, vocal = 0f;
            for (int i = 1; i <= 4; i++) low += spec[i];
            for (int i = 7; i <= 64; i++) vocal += spec[i];
            peakLow = Mathf.Max(peakLow * (1f - 0.12f * dt), low, 1e-4f);
            peakVocal = Mathf.Max(peakVocal * (1f - 0.12f * dt), vocal, 1e-4f);
            lowN = low / peakLow;
            vocalN = Mathf.Lerp(vocalN, vocal / peakVocal, 1f - Mathf.Exp(-dt * 25f));
            if (lowN > 0.68f && lowN - prevLowN > 0.06f && Time.time - lastKick > 0.2f) { kick = 1f; lastKick = Time.time; }
            prevLowN = lowN;
            kick = Mathf.Max(0f, kick - dt * 4.5f);

            float beat = (t - BeatOffset) / BeatLen;
            float frac = beat - Mathf.Floor(beat);
            beatPulse = t > 0.1f ? Mathf.Pow(1f - frac, 3f) : 0f;
            int bi = Mathf.FloorToInt(beat);
            if (bi != lastBeat && src.isPlaying)
            {
                lastBeat = bi;
                OnBeat(bi);
            }
        }

        void OnBeat(int b)
        {
            if (ripplesOn) Ripple();
            if (fireworksOn && b % 2 == 0) Firework();
            if (fireworksOn && b % 8 == 0) Firework();
            if (b % 4 == 0) beamHue = Mathf.Repeat(beamHue + 0.17f, 1f);
            if (halosOn && !ripplesOn && b % 8 == 0 && main != null && main.Head)
                BurstSparkles(main.Head.position + Vector3.up * 0.2f * S, 60, 18f, new Color(0.7f, 0.95f, 1f));
        }

        void UpdateSky(float dt)
        {
            palT = Mathf.Min(1f, palT + dt / palDur);
            pal = Pal.Lerp(palFrom, palTo, Mathf.SmoothStep(0f, 1f, palT));
            skyBright = Mathf.MoveTowards(skyBright, skyBrightTo, dt * 0.22f);
            float boost = skyBright * (1f + 0.22f * kick + 0.05f * beatPulse);
            for (int i = 0; i < skyH.Length; i++)
            {
                float h = skyH[i];
                Color c;
                if (h < 0f) c = Color.Lerp(pal.Horizon, pal.Bottom, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-h * 4f)));
                else if (h < 0.3f) c = Color.Lerp(pal.Horizon, pal.Mid, h / 0.3f);
                else c = Color.Lerp(pal.Mid, pal.Top, (h - 0.3f) / 0.7f);
                float band = Mathf.Exp(-(h - 0.03f) * (h - 0.03f) / 0.004f) * 0.35f;
                c += pal.Horizon * band;
                c *= boost;
                c.a = 1f;
                skyCols[i] = c;
            }
            skyMesh.colors = skyCols;

            float tt = Time.time;
            var fc = Color.Lerp(Color.white, pal.Horizon, 0.45f);
            fc.a = 0.92f * skyBright;
            mFloor.SetColor("_BaseColor", fc);
            mFloor.SetTextureOffset("_BaseMap", new Vector2(tt * 0.004f, tt * 0.0025f));
            var gc = pal.Horizon * (0.6f + 0.4f * kick);
            gc.a = 0.5f * skyBright;
            mFloorGlow.SetColor("_BaseColor", gc);
            mFloorGlow.SetTextureOffset("_BaseMap", new Vector2(-tt * 0.006f, tt * 0.003f));

            starA = Mathf.MoveTowards(starA, starTarget, dt * 0.3f);
            mStars.SetColor("_BaseColor", new Color(1f, 1f, 1f, starA * (0.8f + 0.2f * beatPulse)));

            if (sunLight) sunLight.color = Color.Lerp(new Color(1f, 0.93f, 0.97f), pal.Horizon, 0.25f);
            if (rimLight)
            {
                rimLight.color = Color.Lerp(pal.Horizon, Color.white, 0.2f);
                rimLight.intensity = 1.1f + 0.8f * kick;
            }
        }

        void SetPalette(Pal p, float dur)
        {
            palFrom = pal;
            palTo = p;
            palT = 0f;
            palDur = Mathf.Max(0.05f, dur);
        }

        void UpdateOrb(float dt)
        {
            orbScale = Mathf.Lerp(orbScale, orbTarget, 1f - Mathf.Exp(-dt * orbSpeed * 3f));
            float s = orbScale * (1f + 0.25f * lowN + 0.15f * kick);
            orb.localScale = Vector3.one * Mathf.Max(0.0001f, s);
            bool on = orbScale > 0.05f;
            if (orb.gameObject.activeSelf != on) orb.gameObject.SetActive(on);
            mOrbCore.SetColor("_BaseColor", Color.Lerp(new Color(1f, 0.45f, 0.9f), new Color(0.5f, 0.9f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 1.7f)));
        }

        void UpdateBeamsAndHalos(float dt, float t)
        {
            beamA = Mathf.MoveTowards(beamA, beamsOn ? 1f : 0f, dt * 0.8f);
            bool beamVis = beamA > 0.001f;
            for (int i = 0; i < beams.Count; i++)
            {
                var b = beams[i];
                if (b.gameObject.activeSelf != beamVis) b.gameObject.SetActive(beamVis);
                if (!beamVis) continue;
                float side = i % 2 == 0 ? -1f : 1f;
                float sweep = Mathf.Sin(t * 0.9f + i * 0.7f) * 22f;
                b.localRotation = Quaternion.Euler(-12f + Mathf.Sin(t * 0.6f + i) * 10f, 0f, side * (14f + sweep));
                var c = Color.HSVToRGB(Mathf.Repeat(beamHue + i * 0.07f, 1f), 0.6f, 1f);
                c = Color.Lerp(c, pal.Horizon, 0.3f);
                c.a = beamA * (0.18f + 0.35f * beatPulse + 0.25f * kick);
                beamMats[i].SetColor("_BaseColor", c);
            }

            haloA = Mathf.MoveTowards(haloA, halosOn ? 1f : 0f, dt * 0.7f);
            bool haloVis = haloA > 0.001f;
            float[] sizes = { 1.9f, 2.6f, 3.4f };
            for (int i = 0; i < halos.Count; i++)
            {
                var h = halos[i];
                if (h.gameObject.activeSelf != haloVis) h.gameObject.SetActive(haloVis);
                if (!haloVis) continue;
                h.localRotation = Quaternion.Euler(0f, 0f, t * (i % 2 == 0 ? 12f : -9f) * (i + 1));
                h.localScale = Vector3.one * sizes[i] * S * (1f + 0.05f * beatPulse + 0.08f * kick);
                var c = haloMats[i].GetColor("_BaseColor");
                c.a = haloA * (0.45f + 0.4f * beatPulse);
                haloMats[i].SetColor("_BaseColor", c);
            }
        }

        void UpdateAurora(float dt)
        {
            auroraA = Mathf.MoveTowards(auroraA, auroraOn ? 1f : 0f, dt * 0.35f);
            bool vis = auroraA > 0.001f;
            float t = Time.time;
            for (int i = 0; i < auroraMeshes.Count; i++)
            {
                var mesh = auroraMeshes[i];
                var verts = mesh.vertices;
                var cols = mesh.colors;
                int segs = verts.Length / 2 - 1;
                for (int s = 0; s <= segs; s++)
                {
                    float x = Mathf.Lerp(-170f, 170f, (float)s / segs);
                    float baseY = (0.9f + i * 0.3f) * S + 6f * Mathf.Sin(x * 0.02f + t * 0.4f + i);
                    float z = D + 45f + i * 14f + 12f * Mathf.Sin(x * 0.015f + t * 0.3f + i * 2f);
                    float hgt = 0.9f * S * (0.7f + 0.3f * Mathf.Sin(x * 0.03f + t * 0.7f + i));
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(x) / 170f);
                    verts[s * 2] = new Vector3(x, baseY, z);
                    verts[s * 2 + 1] = new Vector3(x + 4f * Mathf.Sin(t + x * 0.05f), baseY + hgt, z + 6f);
                    float a = vis ? auroraA * edge * (0.45f + 0.25f * Mathf.Sin(x * 0.06f + t * 1.3f + i)) : 0f;
                    cols[s * 2] = new Color(0.25f, 1f, 0.75f, a * 0.8f);
                    cols[s * 2 + 1] = new Color(0.55f, 0.3f, 1f, 0f);
                }
                mesh.vertices = verts;
                mesh.colors = cols;
            }
        }

        void UpdateCoins()
        {
            SetRate(coinsL, coinsOn ? 30f : 0f);
            SetRate(coinsR, coinsOn ? 30f : 0f);
            if (main == null) return;
            if (main.HandL) coinsL.transform.position = main.HandL.position;
            if (main.HandR) coinsR.transform.position = main.HandR.position;
        }

        void UpdateJuice(Juice j, float dt)
        {
            if (j.ScaleT < 1f)
            {
                j.ScaleT = Mathf.Min(1f, j.ScaleT + dt / j.ScaleDur);
                float e = j.Pop ? EaseOutBack(j.ScaleT) : Mathf.SmoothStep(0f, 1f, j.ScaleT);
                j.Scale = Mathf.LerpUnclamped(j.ScaleFrom, j.ScaleTo, e);
            }
            if (j.PosT < 1f)
            {
                j.PosT = Mathf.Min(1f, j.PosT + dt / j.PosDur);
                j.Pos = Vector3.Lerp(j.PosFrom, j.PosTo, Mathf.SmoothStep(0f, 1f, j.PosT));
            }
            bool vis = j.Scale > 0.02f || j.ScaleT < 1f && j.ScaleTo > 0f;
            if (j.Go.activeSelf != vis) j.Go.SetActive(vis);
            if (!vis) return;
            j.T.localPosition = j.Pos;
            j.T.localRotation = Quaternion.Euler(0f, Plugin.JuiceTurn.Value, 0f);
            j.T.localScale = Vector3.one * Mathf.Max(0.0001f, j.Scale);
            j.Speed = Mathf.MoveTowards(j.Speed, j.SpeedTo, dt * 0.5f);
            if (j.Anim) j.Anim.speed = j.Speed;

            if (j.Face && j.Jaw >= 0)
            {
                float target = j.LipSync ? Mathf.Clamp01((vocalN - 0.3f) * 1.9f) * 75f : 0f;
                j.JawW = Mathf.Lerp(j.JawW, target, 1f - Mathf.Exp(-dt * 16f));
                j.Face.SetBlendShapeWeight(j.Jaw, j.JawW);
            }
            if (j.Face && j.BlinkL >= 0)
            {
                j.BlinkTimer -= dt;
                if (j.BlinkTimer <= 0f) { j.BlinkTimer = Random.Range(2.2f, 5.5f); j.BlinkT = 0f; }
                float w = 0f;
                if (j.BlinkT >= 0f)
                {
                    j.BlinkT += dt / 0.16f;
                    w = Mathf.Sin(Mathf.Clamp01(j.BlinkT) * Mathf.PI) * 100f;
                    if (j.BlinkT >= 1f) j.BlinkT = -1f;
                }
                j.Face.SetBlendShapeWeight(j.BlinkL, w);
                if (j.BlinkR >= 0) j.Face.SetBlendShapeWeight(j.BlinkR, w);
            }
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        static void SetRate(ParticleSystem ps, float rate)
        {
            if (!ps) return;
            var em = ps.emission;
            em.rateOverTime = rate;
            if (rate > 0f && !ps.isPlaying) ps.Play();
        }

        static Color BugColor() => BugColors[Random.Range(0, BugColors.Length)];

        void BurstButterflies(Vector3 center, int count, float radius, float speed, float sizeMin, float sizeMax, float life)
        {
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                var dir = Random.onUnitSphere;
                dir.y = dir.y * 0.7f + 0.3f;
                dir.Normalize();
                ep.position = center + dir * Random.Range(0f, radius);
                ep.velocity = dir * Random.Range(speed * 0.35f, speed);
                ep.startSize = Random.Range(sizeMin, sizeMax);
                ep.startLifetime = Random.Range(life * 0.6f, life);
                ep.startColor = BugColor();
                bfBurst.Emit(ep, 1);
            }
        }

        void BurstFromBody(Juice j, int count, float speed)
        {
            if (j.Bones == null || j.Bones.Length == 0) { BurstButterflies(j.T.position, count, j.Scale * 0.5f, speed, 0.9f, 2f, 5f); return; }
            var ep = new ParticleSystem.EmitParams();
            float jitter = 0.06f * Mathf.Max(1f, j.Scale);
            for (int i = 0; i < count; i++)
            {
                var bone = j.Bones[Random.Range(0, j.Bones.Length)];
                if (!bone) continue;
                var dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.6f + 0.2f;
                ep.position = bone.position + Random.insideUnitSphere * jitter;
                ep.velocity = dir.normalized * Random.Range(speed * 0.3f, speed);
                ep.startSize = Random.Range(0.8f, 2.1f);
                ep.startLifetime = Random.Range(3.5f, 6.5f);
                ep.startColor = BugColor();
                bfBurst.Emit(ep, 1);
            }
        }

        void BurstSparkles(Vector3 center, int count, float speed, Color tint)
        {
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                var dir = Random.onUnitSphere;
                ep.position = center;
                ep.velocity = dir * Random.Range(speed * 0.3f, speed);
                ep.startSize = Random.Range(0.6f, 2f);
                ep.startLifetime = Random.Range(1.2f, 2.6f);
                ep.startColor = Color.Lerp(tint, BugColor(), Random.Range(0f, 0.5f));
                sparkBurst.Emit(ep, 1);
            }
        }

        void Firework()
        {
            var local = new Vector3(Random.Range(-2.6f, 2.6f) * S, Random.Range(1.3f, 2.6f) * S, Random.Range(0.6f, 1.6f) * D);
            var at = stage.TransformPoint(local);
            var col = Random.value < 0.4f ? new Color(1f, 0.85f, 0.4f) : BugColor();
            var ep = new ParticleSystem.EmitParams();
            float sp = Random.Range(11f, 17f);
            for (int i = 0; i < 110; i++)
            {
                ep.position = at;
                ep.velocity = Random.onUnitSphere * Random.Range(sp * 0.85f, sp);
                ep.startSize = Random.Range(0.45f, 0.85f);
                ep.startLifetime = Random.Range(1.6f, 2.5f);
                ep.startColor = Color.Lerp(col, Color.white, Random.Range(0f, 0.3f));
                fireworks.Emit(ep, 1);
            }
            BurstSparkles(at, 12, 4f, Color.white);
        }

        void Shockwave(Vector3 at, Color c)
        {
            var q = quad;
            var m = Own(Mats.Make(EventAssets.I.Additive, Tex.Ring, c));
            var go = Fx.MeshObject("shock", stage, q, m);
            go.transform.position = at;
            go.transform.localRotation = Quaternion.identity;
            expanders.Add(new Expander { T = go.transform, M = m, C = c, Dur = 1.5f, S0 = 2f, S1 = 3.4f * S });
            var m2 = Own(Mats.Make(EventAssets.I.Additive, Tex.Ring, c));
            var go2 = Fx.MeshObject("shockfloor", stage, q, m2);
            go2.transform.localPosition = new Vector3(0f, 0.2f, D);
            go2.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            expanders.Add(new Expander { T = go2.transform, M = m2, C = c, Dur = 2.2f, S0 = 4f, S1 = 7f * S });
        }

        void Ripple()
        {
            var q = quad;
            var c = Color.Lerp(pal.Horizon, Color.white, 0.4f);
            var m = Own(Mats.Make(EventAssets.I.Additive, Tex.Ring, c));
            var go = Fx.MeshObject("ripple", stage, q, m);
            go.transform.localPosition = new Vector3(0f, 0.15f, D);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            expanders.Add(new Expander { T = go.transform, M = m, C = c, Dur = 2.4f, S0 = 3f, S1 = 5.5f * S });
        }

        void UpdateExpanders(float dt)
        {
            for (int i = expanders.Count - 1; i >= 0; i--)
            {
                var e = expanders[i];
                e.Age += dt;
                float k = Mathf.Clamp01(e.Age / e.Dur);
                if (!e.T || k >= 1f)
                {
                    if (e.T) Destroy(e.T.gameObject);
                    if (e.M) { owned.Remove(e.M); Destroy(e.M); }
                    expanders.RemoveAt(i);
                    continue;
                }
                float ease = 1f - Mathf.Pow(1f - k, 2.2f);
                e.T.localScale = Vector3.one * Mathf.Lerp(e.S0, e.S1, ease);
                var c = e.C;
                c.a = e.C.a * (1f - k) * (1f - k);
                e.M.SetColor("_BaseColor", c);
            }
        }

        static readonly string[] Nine = { " ### ", "#   #", "#   #", " ####", "    #", "   # ", " ##  " };

        void FormConstellation(Vector3 center, float cell, float dur)
        {
            var targets = new List<Vector3>();
            var sizes = new List<float>();
            for (int d = 0; d < 3; d++)
                for (int r = 0; r < Nine.Length; r++)
                    for (int c = 0; c < Nine[r].Length; c++)
                    {
                        if (Nine[r][c] != '#') continue;
                        var p = new Vector3((d * 6 + c - 8f) * cell, (3f - r) * cell, 0f);
                        targets.Add(center + p); sizes.Add(cell * 0.7f);
                        if (c + 1 < Nine[r].Length && Nine[r][c + 1] == '#') { targets.Add(center + p + new Vector3(cell * 0.5f, 0, 0)); sizes.Add(cell * 0.4f); }
                        if (r + 1 < Nine.Length && c < Nine[r + 1].Length && Nine[r + 1][c] == '#') { targets.Add(center + p + new Vector3(0, -cell * 0.5f, 0)); sizes.Add(cell * 0.4f); }
                        if (r + 1 < Nine.Length && c + 1 < Nine[r + 1].Length && Nine[r + 1][c + 1] == '#' && Nine[r][c + 1] != '#') { targets.Add(center + p + new Vector3(cell * 0.5f, -cell * 0.5f, 0)); sizes.Add(cell * 0.4f); }
                        if (r + 1 < Nine.Length && c - 1 >= 0 && Nine[r + 1][c - 1] == '#' && (c - 1 >= Nine[r].Length || Nine[r][c - 1] != '#')) { targets.Add(center + p + new Vector3(-cell * 0.5f, -cell * 0.5f, 0)); sizes.Add(cell * 0.4f); }
                    }
            conCount = Mathf.Min(targets.Count, 600);
            conTarget = targets.ToArray();
            conSize = sizes.ToArray();
            conStart = new Vector3[conCount];
            conDelay = new float[conCount];
            conVel = new Vector3[conCount];
            conParts = new ParticleSystem.Particle[conCount];
            for (int i = 0; i < conCount; i++)
            {
                conStart[i] = center + Random.insideUnitSphere * 70f + Vector3.down * 20f;
                conDelay[i] = Random.Range(0f, dur * 0.35f);
                conParts[i] = new ParticleSystem.Particle { startLifetime = 10000f, remainingLifetime = 9999f, position = conStart[i], startSize = 0f, startColor = Color.white };
            }
            conT = 0f;
            conDur = dur * 0.65f;
            conScatter = false;
            if (!constellation.isPlaying) constellation.Play();
        }

        void ScatterConstellation()
        {
            if (conCount == 0) return;
            for (int i = 0; i < conCount; i++) conVel[i] = Random.onUnitSphere * Random.Range(4f, 12f) + Vector3.up * 2f;
            conScatter = true;
            conScatterT = 0f;
        }

        void UpdateConstellation(float dt)
        {
            if (conCount == 0) return;
            float t = Time.time;
            if (!conScatter)
            {
                conT += dt;
                for (int i = 0; i < conCount; i++)
                {
                    float k = Mathf.Clamp01((conT - conDelay[i]) / conDur);
                    float e = 1f - Mathf.Pow(1f - k, 3f);
                    conParts[i].position = Vector3.LerpUnclamped(conStart[i], conTarget[i], e);
                    conParts[i].startSize = conSize[i] * (0.85f + 0.3f * Mathf.Sin(t * 3f + i)) * (1f + 0.5f * beatPulse) * Mathf.Clamp01(k * 3f);
                    conParts[i].startColor = Color.Lerp(new Color(1f, 0.75f, 0.95f), new Color(0.7f, 0.95f, 1f), 0.5f + 0.5f * Mathf.Sin(t * 1.3f + i * 0.4f));
                }
            }
            else
            {
                conScatterT += dt;
                float fade = 1f - Mathf.Clamp01(conScatterT / 2.5f);
                for (int i = 0; i < conCount; i++)
                {
                    conParts[i].position += conVel[i] * dt;
                    var c = (Color)conParts[i].startColor;
                    c.a = fade;
                    conParts[i].startColor = c;
                }
                if (fade <= 0f) { conCount = 0; constellation.Clear(); return; }
            }
            constellation.SetParticles(conParts, conCount);
        }

        void ShowTitle(string main, string sub, float speed)
        {
            titleMain.text = main;
            titleSub.text = sub;
            titleTo = 1f;
            titleSpeed = speed;
        }

        void HideTitle(float speed)
        {
            titleTo = 0f;
            titleSpeed = speed;
        }

        void UpdateTitles(float dt)
        {
            titleA = Mathf.MoveTowards(titleA, titleTo, dt * titleSpeed);
            titleGroup.alpha = Mathf.SmoothStep(0f, 1f, titleA);
            bool on = titleA > 0.001f;
            if (titleCanvas.gameObject.activeSelf != on) titleCanvas.gameObject.SetActive(on);
            if (on) titleCanvas.transform.localScale = Vector3.one * 0.022f * (1f + 0.02f * beatPulse);
        }

        static void Haptic(float amp, float dur)
        {
            if (!GorillaTagger.hasInstance || !GorillaTagger.Instance) return;
            try
            {
                GorillaTagger.Instance.StartVibration(true, amp, dur);
                GorillaTagger.Instance.StartVibration(false, amp, dur);
            }
            catch { }
        }

        void EnsureFlash()
        {
            var cam = ViewCamera;
            if (!cam || flash) return;
            Mesh sphere = MeshKit.Sphere(0.35f, 16, 8, out _);
            flashMat = Mats.Make(EventAssets.I.Alpha, Tex.White, new Color(1f, 0.96f, 1f, 0f));
            flashMat.renderQueue = 4500;
            var go = Fx.MeshObject("jw_flash", cam.transform, sphere, flashMat);
            go.transform.localPosition = Vector3.zero;
            flash = go.transform;
            flashA = 0f;
        }

        void DestroyFlash()
        {
            if (flash)
            {
                var mf = flash.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) Destroy(mf.sharedMesh);
                Destroy(flash.gameObject);
            }
            if (flashMat) Destroy(flashMat);
            flash = null;
            flashMat = null;
        }

        IEnumerator FadeFlash(float to, float dur)
        {
            if (!flashMat) yield break;
            float from = flashA, t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.01f, dur);
                flashA = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                ApplyFlash();
                yield return null;
            }
            flashA = to;
            ApplyFlash();
        }

        void FlashPulse(float peak)
        {
            if (flashFade != null) StopCoroutine(flashFade);
            flashA = Mathf.Max(flashA, peak);
            ApplyFlash();
            flashFade = StartCoroutine(FadeFlash(0f, 0.45f));
        }

        void ApplyFlash()
        {
            if (!flashMat) return;
            flashMat.SetColor("_BaseColor", new Color(1f, 0.96f, 1f, flashA));
            if (flash) flash.gameObject.SetActive(flashA > 0.001f);
        }
    }
}
