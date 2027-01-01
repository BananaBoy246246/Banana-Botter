using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        // Public Visual ESP & Minecraft Nametag settings
        public bool WireframeEspEnabled;
        public bool WireframeEspSelf;
        public bool MinecraftNametagsEnabled;
        public bool NametagShowMods = true;
        public bool NametagShowFpsPing = true;
        public bool NametagShowColorCode = true;
        public bool NametagShowSelf;
        public bool NametagThroughWalls = true;

        // custom Nametag Customizer
        public static readonly string[] NametagStyleLabels = { "Dark Glass", "Classic Minecraft", "Minimal Floating", "Compact Pill" };
        public static readonly string[] NametagAccentLabels = { "Violet Accent", "Player Fur RGB", "Infection Status", "Rainbow", "Neon Yellow", "Match Menu Theme" };
        public int NametagStylePreset = 0;
        public int NametagAccentMode = 0;
        public float NametagScale = 1.0f;
        public float NametagHeightOffset = 0.56f;
        public float NametagBgOpacity = 0.82f;
        public bool NametagShowPlatform = true;
        public bool NametagShowDistance = true;
        public bool NametagShowBadges = true;
        public bool NametagShowAccentBar = true;
        public bool NametagDynamicScale = true;

        private readonly Dictionary<VRRig, BananaWireframeRenderer> activeWireframes = new Dictionary<VRRig, BananaWireframeRenderer>();
        private readonly Dictionary<VRRig, MinecraftTagEntry> activeMinecraftTags = new Dictionary<VRRig, MinecraftTagEntry>();
        private float lastVisualEspScanAt = -10f;
        private float lastVisualEspTextAt = -10f;

        private static Shader sEspOverlayShader;
        private static Material sEspUiOverlayMat;
        private static Material sEspSpriteOverlayMat;
        private static Font sMcTagFont;
        private static Texture2D sIconSteam;
        private static Texture2D sIconQuest;
        private static Texture2D sIconOculus;
        private static Texture2D sIconPc;

        private static FieldInfo sRigContainerField;
        private static FieldInfo sRigFpsField;
        private static FieldInfo sRigCreatorField;
        private static PropertyInfo sRcPlayerStatsProp;
        private static FieldInfo sRcPlayerStatsField;
        private static PropertyInfo sNetSysInstanceProp;
        private static FieldInfo sNetSysInstanceField;
        private static MethodInfo sNetSysGetPlatformMethod;
        private static bool sVisualEspReflInit;

        private static void EnsureVisualEspReflection()
        {
            if (sVisualEspReflInit) return;
            sVisualEspReflInit = true;
            try
            {
                sRigContainerField = AccessTools.Field(typeof(VRRig), "rigContainer");
                sRigFpsField = AccessTools.Field(typeof(VRRig), "fps");
                sRigCreatorField = AccessTools.Field(typeof(VRRig), "creator");
                Type tRc = AccessTools.TypeByName("RigContainer");
                if (tRc != null)
                {
                    sRcPlayerStatsProp = AccessTools.Property(tRc, "PlayerStats");
                    sRcPlayerStatsField = AccessTools.Field(tRc, "m_playerStats");
                }
                Type tNetSys = AccessTools.TypeByName("NetworkSystem");
                if (tNetSys != null)
                {
                    const BindingFlags nsf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                    sNetSysInstanceProp = tNetSys.GetProperty("Instance", nsf);
                    sNetSysInstanceField = tNetSys.GetField("Instance", nsf);
                    sNetSysGetPlatformMethod = tNetSys.GetMethod("GetPlayerPlatform", nsf, null, new[] { typeof(int) }, null);
                }
            }
            catch { }
        }

        private static Shader GetEspOverlayShader()
        {
            if (sEspOverlayShader != null) return sEspOverlayShader;
            sEspOverlayShader = Shader.Find("GUI/Text Shader");
            if (sEspOverlayShader == null) sEspOverlayShader = Shader.Find("Sprites/Default");
            if (sEspOverlayShader == null) sEspOverlayShader = Shader.Find("Unlit/Color");
            return sEspOverlayShader;
        }

        private static Material GetEspUiOverlayMaterial()
        {
            if (sEspUiOverlayMat != null) return sEspUiOverlayMat;
            Shader sh = GetEspOverlayShader();
            if (sh == null) return null;
            sEspUiOverlayMat = new Material(sh);
            sEspUiOverlayMat.renderQueue = 4000;
            return sEspUiOverlayMat;
        }

        private static Material GetEspSpriteOverlayMaterial()
        {
            if (sEspSpriteOverlayMat != null) return sEspSpriteOverlayMat;
            Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default") ?? GetEspOverlayShader();
            if (sh == null) return null;
            sEspSpriteOverlayMat = new Material(sh);
            sEspSpriteOverlayMat.renderQueue = 4000;
            return sEspSpriteOverlayMat;
        }

        private static Font GetMinecraftTagFont()
        {
            if (sMcTagFont != null) return sMcTagFont;
            try { sMcTagFont = Font.CreateDynamicFontFromOSFont("Consolas", 22); } catch { }
            if (sMcTagFont == null)
            {
                try { sMcTagFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            }
            if (sMcTagFont == null)
            {
                try { sMcTagFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            }
            return sMcTagFont;
        }

        private static void EnsurePlatformIcons()
        {
            if (sIconSteam != null) return;
            sIconSteam = BuildPlatformIconTex(0);
            sIconQuest = BuildPlatformIconTex(1);
            sIconOculus = BuildPlatformIconTex(2);
            sIconPc = BuildPlatformIconTex(3);
        }

        private static Texture2D BuildPlatformIconTex(int kind)
        {
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32 bg = kind switch
            {
                0 => new Color32(28, 72, 168, 255),  // Steam blue
                1 => new Color32(34, 168, 72, 255),  // Quest green
                2 => new Color32(24, 162, 198, 255), // Oculus/Rift cyan
                _ => new Color32(92, 102, 122, 255)  // PC slate
            };
            Color32 fg = new Color32(255, 255, 255, 255);
            Color32 clear = new Color32(0, 0, 0, 0);

            var pixels = new Color32[sz * sz];
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float nx = x - 15.5f;
                    float ny = y - 15.5f;
                    bool inRounded = (Mathf.Abs(nx) <= 13.5f && Mathf.Abs(ny) <= 13.5f) &&
                                     !(Mathf.Abs(nx) > 10.5f && Mathf.Abs(ny) > 10.5f &&
                                       ((Mathf.Abs(nx) - 10.5f) * (Mathf.Abs(nx) - 10.5f) + (Mathf.Abs(ny) - 10.5f) * (Mathf.Abs(ny) - 10.5f) > 9f));
                    pixels[y * sz + x] = inRounded ? bg : clear;
                }
            }

            if (kind == 0) // Steam crank circle
            {
                DrawDisc(pixels, sz, 21f, 20f, 4.5f, fg);
                DrawDisc(pixels, sz, 21f, 20f, 2.2f, bg);
                DrawDisc(pixels, sz, 11f, 11f, 3.8f, fg);
                DrawDisc(pixels, sz, 11f, 11f, 1.8f, bg);
                DrawThickLine(pixels, sz, 11f, 11f, 21f, 20f, 2.0f, fg);
                DrawThickLine(pixels, sz, 4f, 14f, 11f, 11f, 1.8f, fg);
            }
            else if (kind == 1) // Quest / Meta infinity loop
            {
                DrawRing(pixels, sz, 10.5f, 16f, 5.2f, 2.0f, fg);
                DrawRing(pixels, sz, 21.5f, 16f, 5.2f, 2.0f, fg);
            }
            else if (kind == 2) // Oculus / Rift stadium oval
            {
                DrawRing(pixels, sz, 12f, 16f, 5.0f, 2.2f, fg);
                DrawRing(pixels, sz, 20f, 16f, 5.0f, 2.2f, fg);
                DrawThickLine(pixels, sz, 12f, 21f, 20f, 21f, 1.3f, fg);
                DrawThickLine(pixels, sz, 12f, 11f, 20f, 11f, 1.3f, fg);
            }
            else // PC monitor icon
            {
                DrawRect(pixels, sz, 7, 11, 24, 24, fg);
                DrawRect(pixels, sz, 9, 13, 22, 22, bg);
                DrawRect(pixels, sz, 14, 7, 17, 11, fg);
                DrawRect(pixels, sz, 11, 6, 20, 7, fg);
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static void DrawDisc(Color32[] px, int sz, float cx, float cy, float r, Color32 c)
        {
            float r2 = r * r;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r2)
                        px[y * sz + x] = c;
        }

        private static void DrawRing(Color32[] px, int sz, float cx, float cy, float r, float thick, Color32 c)
        {
            float rIn = Mathf.Max(0f, r - thick * 0.5f);
            float rOut = r + thick * 0.5f;
            float rIn2 = rIn * rIn;
            float rOut2 = rOut * rOut;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                {
                    float d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (d2 >= rIn2 && d2 <= rOut2)
                        px[y * sz + x] = c;
                }
        }

        private static void DrawThickLine(Color32[] px, int sz, float x0, float y0, float x1, float y1, float halfW, Color32 c)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            float len2 = Mathf.Max(0.001f, dx * dx + dy * dy);
            float hw2 = halfW * halfW;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                {
                    float t = Mathf.Clamp01(((x - x0) * dx + (y - y0) * dy) / len2);
                    float pxX = x0 + dx * t;
                    float pxY = y0 + dy * t;
                    if ((x - pxX) * (x - pxX) + (y - pxY) * (y - pxY) <= hw2)
                        px[y * sz + x] = c;
                }
        }

        private static void DrawRect(Color32[] px, int sz, int x0, int y0, int x1, int y1, Color32 c)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(sz - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(sz - 1, x1); x++)
                    px[y * sz + x] = c;
        }

        private sealed class BananaWireframeRenderer : MonoBehaviour
        {
            public SkinnedMeshRenderer skinnedMeshRenderer;
            public GameObject wireframeObj;
            public MeshFilter meshFilter;
            public MeshRenderer meshRenderer;
            public Mesh lineMesh;
            private Mesh bakedMesh;
            private Material lineMat;
            private readonly List<Vector3> vertexBuffer = new List<Vector3>();
            private bool edgesBuilt;
            private int nextBakeFrame;

            private void Awake()
            {
                skinnedMeshRenderer = GetComponent<SkinnedMeshRenderer>();
                wireframeObj = new GameObject("BananaWireframe");
                wireframeObj.transform.SetParent(transform, false);

                meshFilter = wireframeObj.AddComponent<MeshFilter>();
                meshRenderer = wireframeObj.AddComponent<MeshRenderer>();
                Shader sh = GetEspOverlayShader();
                lineMat = sh != null ? new Material(sh) : new Material(Shader.Find("Unlit/Color"));
                lineMat.color = Color.yellow;
                lineMat.renderQueue = 3995;
                meshRenderer.material = lineMat;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;

                lineMesh = new Mesh();
                meshFilter.mesh = lineMesh;
            }

            public void SetWireColor(Color c)
            {
                if (lineMat == null) return;
                if (c.maxColorComponent < 0.05f) c = new Color(1f, 0.9f, 0.1f, 1f);
                c.a = 1f;
                lineMat.color = c;
            }

            private void BuildEdges()
            {
                int[] triangles = bakedMesh.triangles;
                var seen = new HashSet<long>();
                var edges = new List<int>(triangles.Length * 2);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        int a = triangles[i + j];
                        int b = triangles[i + (j + 1) % 3];
                        if (a > b) { int tmp = a; a = b; b = tmp; }
                        long edgeKey = ((long)a << 32) | (uint)b;
                        if (seen.Add(edgeKey))
                        {
                            edges.Add(a);
                            edges.Add(b);
                        }
                    }
                }
                lineMesh.Clear();
                lineMesh.indexFormat = bakedMesh.vertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                lineMesh.SetVertices(vertexBuffer);
                lineMesh.SetIndices(edges, MeshTopology.Lines, 0);
                edgesBuilt = true;
            }

            private void LateUpdate()
            {
                if (skinnedMeshRenderer == null || !skinnedMeshRenderer.enabled)
                {
                    if (meshRenderer != null) meshRenderer.enabled = false;
                    return;
                }
                if (meshRenderer != null && !meshRenderer.enabled) meshRenderer.enabled = true;
                if (Time.frameCount < nextBakeFrame) return;

                Camera cam = Camera.main;
                float dist = cam != null ? Vector3.Distance(transform.position, cam.transform.position) : 0f;
                nextBakeFrame = Time.frameCount + (dist < 12f ? 1 : (dist < 25f ? 2 : 3));

                if (bakedMesh == null) bakedMesh = new Mesh();
                skinnedMeshRenderer.BakeMesh(bakedMesh);
                bakedMesh.GetVertices(vertexBuffer);
                if (vertexBuffer.Count == 0) return;

                if (!edgesBuilt) BuildEdges();
                else lineMesh.SetVertices(vertexBuffer);
            }

            private void OnDestroy()
            {
                if (bakedMesh != null) { Destroy(bakedMesh); bakedMesh = null; }
                if (lineMesh != null) { Destroy(lineMesh); lineMesh = null; }
                if (lineMat != null) { Destroy(lineMat); lineMat = null; }
                if (wireframeObj != null) { Destroy(wireframeObj); wireframeObj = null; }
            }
        }

        private sealed class MinecraftTagEntry
        {
            public GameObject Root;
            public RectTransform PlateRect;
            public Image PlateBg;
            public Outline PlateOutline;
            public Image AccentBar;
            public RawImage PlatformIcon;
            public RectTransform TextRect;
            public Text Label;
            public Shadow DropShadow;
            public int LastPlatformKind = -1;
            public int LastStylePreset = -1;
            public string LastText = "";
        }

        private void ResetVisualEsp()
        {
            WireframeEspEnabled = false;
            MinecraftNametagsEnabled = false;
            ClearAllWireframes();
            ClearAllMinecraftTags();
            ResetVisualEspEx();
            ResetVisualMods();
        }

        private void ClearAllWireframes()
        {
            foreach (var kv in activeWireframes)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            activeWireframes.Clear();
        }

        private void ClearAllMinecraftTags()
        {
            foreach (var kv in activeMinecraftTags)
            {
                if (kv.Value?.Root != null) UnityEngine.Object.Destroy(kv.Value.Root);
            }
            activeMinecraftTags.Clear();
        }

        private void TickVisualEsp(float now)
        {
            EnsureVisualEspReflection();
            TickVisualEspEx(now);
            TickVisualMods(now);

            if (!WireframeEspEnabled && !MinecraftNametagsEnabled)
            {
                if (activeWireframes.Count > 0) ClearAllWireframes();
                if (activeMinecraftTags.Count > 0) ClearAllMinecraftTags();
                return;
            }

            if (!WireframeEspEnabled && activeWireframes.Count > 0) ClearAllWireframes();
            if (!MinecraftNametagsEnabled && activeMinecraftTags.Count > 0) ClearAllMinecraftTags();

            bool refreshText = (now - lastVisualEspTextAt) >= 0.25f;
            if (refreshText) lastVisualEspTextAt = now;

            // Refresh active VRRig list periodically using FindObjectsByType (no deprecation warnings)
            UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
            var seenRigs = new HashSet<VRRig>();

            Camera cam = GetActiveEspCamera();
            Material overlayMat = NametagThroughWalls ? GetEspUiOverlayMaterial() : null;

            for (int i = 0; i < objs.Length; i++)
            {
                var rig = objs[i] as VRRig;
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                seenRigs.Add(rig);

                bool isOwnLegBot = IsOwnLegBotRig(rig);

                if (WireframeEspEnabled)
                {
                    bool skipSelf = (rig.isLocal || isOwnLegBot) && !WireframeEspSelf;
                    if (skipSelf)
                    {
                        if (activeWireframes.TryGetValue(rig, out var oldWf))
                        {
                            if (oldWf != null) UnityEngine.Object.Destroy(oldWf);
                            activeWireframes.Remove(rig);
                        }
                    }
                    else if (rig.mainSkin != null)
                    {
                        if (!activeWireframes.TryGetValue(rig, out var wf) || wf == null)
                        {
                            wf = rig.mainSkin.gameObject.GetComponent<BananaWireframeRenderer>();
                            if (wf == null) wf = rig.mainSkin.gameObject.AddComponent<BananaWireframeRenderer>();
                            activeWireframes[rig] = wf;
                        }
                        wf.SetWireColor(rig.playerColor);
                    }
                }

                if (MinecraftNametagsEnabled)
                {
                    bool skipSelf = (rig.isLocal || isOwnLegBot) && !NametagShowSelf;
                    if (skipSelf)
                    {
                        if (activeMinecraftTags.TryGetValue(rig, out var oldTag))
                        {
                            if (oldTag?.Root != null) UnityEngine.Object.Destroy(oldTag.Root);
                            activeMinecraftTags.Remove(rig);
                        }
                    }
                    else
                    {
                        if (!activeMinecraftTags.TryGetValue(rig, out var entry) || entry?.Root == null)
                        {
                            entry = CreateMinecraftTagEntry();
                            activeMinecraftTags[rig] = entry;
                        }

                        if (refreshText || string.IsNullOrEmpty(entry.LastText))
                            UpdateMinecraftTagContent(entry, rig, overlayMat);

                        float rScale = Mathf.Clamp(rig.scaleFactor, 0.15f, 6.0f);
                        Vector3 headPos = rig.headMesh != null ? rig.headMesh.transform.position : rig.transform.position;
                        float distScale = 1.0f;
                        if (NametagDynamicScale && cam != null)
                        {
                            float camDist = Vector3.Distance(cam.transform.position, headPos);
                            distScale = Mathf.Clamp(0.78f + camDist * 0.055f, 0.78f, 2.65f);
                        }
                        entry.Root.transform.position = headPos + Vector3.up * (Mathf.Clamp(NametagHeightOffset, 0.30f, 1.40f) * rScale);
                        entry.Root.transform.localScale = Vector3.one * (0.0028f * Mathf.Clamp(NametagScale, 0.5f, 2.0f) * distScale * rScale);
                        if (cam != null)
                        {
                            entry.Root.transform.rotation = cam.transform.rotation;
                        }
                    }
                }
            }

            // Prune despawned rigs cleanly
            if (now - lastVisualEspScanAt >= 1.0f)
            {
                lastVisualEspScanAt = now;
                if (activeWireframes.Count > 0)
                {
                    var dead = new List<VRRig>();
                    foreach (var kv in activeWireframes)
                        if (kv.Key == null || !seenRigs.Contains(kv.Key)) dead.Add(kv.Key);
                    for (int i = 0; i < dead.Count; i++)
                    {
                        if (activeWireframes[dead[i]] != null) UnityEngine.Object.Destroy(activeWireframes[dead[i]]);
                        activeWireframes.Remove(dead[i]);
                    }
                }
                if (activeMinecraftTags.Count > 0)
                {
                    var dead = new List<VRRig>();
                    foreach (var kv in activeMinecraftTags)
                        if (kv.Key == null || !seenRigs.Contains(kv.Key)) dead.Add(kv.Key);
                    for (int i = 0; i < dead.Count; i++)
                    {
                        if (activeMinecraftTags[dead[i]]?.Root != null) UnityEngine.Object.Destroy(activeMinecraftTags[dead[i]].Root);
                        activeMinecraftTags.Remove(dead[i]);
                    }
                }
            }
        }

        internal static bool IsOwnLegBotRig(VRRig rig)
        {
            if (rig == null || rig.isLocal) return false;
            try
            {
                NetPlayer creator = rig.Creator;
                if (creator == null)
                    creator = sRigCreatorField?.GetValue(rig) as NetPlayer;
                int actorNr = creator != null ? creator.ActorNumber : -1;
                if (actorNr <= 0) return false;
                return (BananaLegsWalkSim.ActiveLegBotActorNr > 0 && actorNr == BananaLegsWalkSim.ActiveLegBotActorNr)
                    || (InProcessPhotonBot.ActorNumber > 0 && actorNr == InProcessPhotonBot.ActorNumber);
            }
            catch { return false; }
        }

        internal static Camera GetActiveEspCamera()
        {
            try
            {
                Camera best = null;
                float bestDepth = float.NegativeInfinity;
                Camera[] cams = Camera.allCameras;
                for (int i = 0; i < cams.Length; i++)
                {
                    Camera c = cams[i];
                    if (c == null || !c.isActiveAndEnabled || c.targetTexture != null) continue;
                    string nm = c.name ?? "";
                    if (nm.IndexOf("Pip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        nm.IndexOf("Radar", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    if (c.depth >= bestDepth)
                    {
                        bestDepth = c.depth;
                        best = c;
                    }
                }
                if (best != null) return best;
            }
            catch { }
            return Camera.main;
        }

        private static MinecraftTagEntry CreateMinecraftTagEntry()
        {
            EnsurePlatformIcons();
            var root = new GameObject("BananaMinecraftTag");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 500;
            var rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(460f, 90f);

            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plateRt = plateGo.AddComponent<RectTransform>();
            plateRt.anchorMin = new Vector2(0.5f, 0.5f);
            plateRt.anchorMax = new Vector2(0.5f, 0.5f);
            plateRt.pivot = new Vector2(0.5f, 0.5f);
            plateRt.sizeDelta = new Vector2(220f, 44f);
            var plateBg = plateGo.AddComponent<Image>();
            plateBg.color = new Color(0.059f, 0.043f, 0.102f, 0.82f);
            plateBg.raycastTarget = false;

            var plateOutline = plateGo.AddComponent<Outline>();
            plateOutline.effectColor = new Color(0.45f, 0.33f, 0.72f, 0.65f);
            plateOutline.effectDistance = new Vector2(1.4f, -1.4f);

            var accentGo = new GameObject("AccentBar");
            accentGo.transform.SetParent(plateGo.transform, false);
            var accentRt = accentGo.AddComponent<RectTransform>();
            accentRt.anchorMin = new Vector2(0f, 0f);
            accentRt.anchorMax = new Vector2(0f, 1f);
            accentRt.pivot = new Vector2(0f, 0.5f);
            accentRt.anchoredPosition = Vector2.zero;
            accentRt.sizeDelta = new Vector2(4f, 0f);
            var accentImg = accentGo.AddComponent<Image>();
            accentImg.color = new Color(0.718f, 0.580f, 0.957f, 1f);
            accentImg.raycastTarget = false;

            var iconGo = new GameObject("PlatformIcon");
            iconGo.transform.SetParent(plateGo.transform, false);
            var iconRt = iconGo.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(10f, 0f);
            iconRt.sizeDelta = new Vector2(24f, 24f);
            var iconImg = iconGo.AddComponent<RawImage>();
            iconImg.texture = sIconPc;
            iconImg.raycastTarget = false;

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(plateGo.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0f, 0f);
            textRt.anchorMax = new Vector2(1f, 1f);
            textRt.offsetMin = new Vector2(40f, 4f);
            textRt.offsetMax = new Vector2(-10f, -4f);

            var lbl = textGo.AddComponent<Text>();
            lbl.font = GetMinecraftTagFont();
            lbl.fontSize = 19;
            lbl.alignment = TextAnchor.MiddleLeft;
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            lbl.verticalOverflow = VerticalWrapMode.Overflow;
            lbl.supportRichText = true;
            lbl.color = Color.white;
            lbl.raycastTarget = false;

            var shadow = textGo.AddComponent<Shadow>();
            shadow.effectColor = new Color32(0, 0, 0, 230);
            shadow.effectDistance = new Vector2(1.4f, -1.4f);

            return new MinecraftTagEntry
            {
                Root = root,
                PlateRect = plateRt,
                PlateBg = plateBg,
                PlateOutline = plateOutline,
                AccentBar = accentImg,
                PlatformIcon = iconImg,
                TextRect = textRt,
                Label = lbl,
                DropShadow = shadow
            };
        }

        private Color ResolveNametagAccentColor(VRRig rig, bool isTagged)
        {
            switch (NametagAccentMode)
            {
                case 1:
                    {
                        Color c = rig != null ? rig.playerColor : Color.white;
                        if (c.maxColorComponent < 0.08f) c = Color.white;
                        c.a = 1f;
                        return c;
                    }
                case 2:
                    return isTagged ? new Color(1f, 0.28f, 0.28f, 1f) : new Color(0.33f, 1f, 0.56f, 1f);
                case 3:
                    return Color.HSVToRGB((Time.realtimeSinceStartup * 0.25f) % 1f, 0.72f, 1f);
                case 4:
                    return MenuConfig.NeonYellow;
                case 5:
                    return config != null ? config.GetAccentColor() : new Color(0.718f, 0.580f, 0.957f, 1f);
                default:
                    return new Color(0.718f, 0.580f, 0.957f, 1f); // custom Lavender #B794F4
            }
        }

        private static bool IsRigTaggedMaterial(VRRig rig)
        {
            if (rig == null) return false;
            try
            {
                if (rig.setMatIndex > 0) return true;
                string matName = rig.mainSkin != null && rig.mainSkin.sharedMaterial != null ? rig.mainSkin.sharedMaterial.name : "";
                if (string.IsNullOrEmpty(matName)) return false;
                string low = matName.ToLowerInvariant();
                return low.Contains("infected") || low.Contains("lava") || low.Contains("tagger") || low.Contains("ice");
            }
            catch { return false; }
        }

        private void UpdateMinecraftTagContent(MinecraftTagEntry entry, VRRig rig, Material overlayMat)
        {
            if (entry == null || rig == null) return;

            NetPlayer creator = (sRigCreatorField?.GetValue(rig) as NetPlayer) ?? rig.Creator;
            int actorNr = creator != null ? creator.ActorNumber : -1;
            Player photonPlayer = null;
            if (actorNr > 0 && PhotonNetwork.CurrentRoom != null)
                photonPlayer = PhotonNetwork.CurrentRoom.GetPlayer(actorNr);

            string pName = photonPlayer?.NickName;
            if (string.IsNullOrEmpty(pName)) pName = creator?.NickName;
            if (string.IsNullOrEmpty(pName)) pName = rig.isLocal ? PhotonNetwork.NickName : "Monke";
            string rawName = pName;
            pName = SanitizeRichText(pName);

            bool isTagged = IsRigTaggedMaterial(rig);
            Color accentCol = ResolveNametagAccentColor(rig, isTagged);
            int style = Mathf.Clamp(NametagStylePreset, 0, NametagStyleLabels.Length - 1);
            float op = Mathf.Clamp01(NametagBgOpacity);

            if (entry.PlateBg != null)
            {
                entry.PlateBg.color = style switch
                {
                    0 => new Color(0.059f, 0.043f, 0.102f, op),            // custom Dark Glass
                    1 => new Color(0f, 0f, 0f, 0.58f * op),                 // Classic Minecraft
                    2 => new Color(0f, 0f, 0f, 0f),                         // Minimal Floating
                    _ => new Color(0.045f, 0.035f, 0.085f, op * 0.94f)      // Compact Pill
                };
            }
            if (entry.PlateOutline != null)
            {
                bool showOut = (style == 0 || style == 3) && op > 0.05f;
                entry.PlateOutline.enabled = showOut;
                entry.PlateOutline.effectColor = new Color(accentCol.r * 0.72f, accentCol.g * 0.65f, accentCol.b * 0.95f, 0.68f * op);
            }
            if (entry.AccentBar != null)
            {
                bool showBar = NametagShowAccentBar && (style == 0 || style == 3 || style == 1 && NametagAccentMode != 0);
                entry.AccentBar.gameObject.SetActive(showBar);
                entry.AccentBar.color = accentCol;
            }
            entry.LastStylePreset = style;

            if (entry.PlatformIcon != null)
            {
                entry.PlatformIcon.gameObject.SetActive(NametagShowPlatform);
                if (NametagShowPlatform)
                {
                    int platKind = DetectRigPlatformKind(rig, actorNr, photonPlayer);
                    if (entry.LastPlatformKind != platKind)
                    {
                        entry.LastPlatformKind = platKind;
                        entry.PlatformIcon.texture = platKind switch
                        {
                            0 => sIconSteam,
                            1 => sIconQuest,
                            2 => sIconOculus,
                            _ => sIconPc
                        };
                    }
                }
            }
            float leftPad = NametagShowPlatform ? 40f : 12f;
            if (entry.TextRect != null)
                entry.TextRect.offsetMin = new Vector2(leftPad, 4f);

            string uid = photonPlayer?.UserId ?? creator?.UserId ?? "";
            bool isMenuUser = !string.IsNullOrEmpty(uid) && BananaConsole.MenuUsers.ContainsKey(uid);
            bool isBot = rawName.StartsWith("bot", StringComparison.OrdinalIgnoreCase) ||
                         rawName.StartsWith("BananaBot", StringComparison.OrdinalIgnoreCase) ||
                         IsOwnLegBotRig(rig);

            var sb = new StringBuilder(160);
            if (NametagShowBadges)
            {
                if (isTagged) sb.Append("<color=#FF5555>[TAG]</color> ");
                if (isBot) sb.Append("<color=#C4B5FD>[BOT]</color> ");
                if (isMenuUser) sb.Append("<color=#FFD755>[MENU]</color> ");
            }
            sb.Append("<color=#FFFFFF>").Append(pName).Append("</color>");

            if (NametagShowFpsPing)
            {
                GetRigFpsAndPing(rig, out int fps, out int ping);
                string fpsCol = fps < 30 ? "#FF5555" : (fps < 60 ? "#FFFF55" : "#55FF88");
                string pingCol = ping < 120 ? "#55FF88" : (ping < 300 ? "#FFFF55" : "#FF5555");
                sb.Append("  <color=").Append(fpsCol).Append(">").Append(fps).Append("fps</color>");
                sb.Append(" <color=").Append(pingCol).Append(">").Append(ping).Append("ms</color>");
            }

            if (NametagShowDistance && !rig.isLocal)
            {
                Camera cam = GetActiveEspCamera();
                if (cam != null)
                {
                    Vector3 hp = rig.headMesh != null ? rig.headMesh.transform.position : rig.transform.position;
                    int distM = Mathf.RoundToInt(Vector3.Distance(cam.transform.position, hp));
                    sb.Append(" <color=#B8B0CC>").Append(distM).Append("m</color>");
                }
            }

            var line2 = new StringBuilder(128);
            bool compactSingleLine = style == 3;
            if (!compactSingleLine)
            {
                if (NametagShowColorCode)
                {
                    Color c = rig.playerColor;
                    int r9 = Mathf.Clamp(Mathf.RoundToInt(c.r * 9f), 0, 9);
                    int g9 = Mathf.Clamp(Mathf.RoundToInt(c.g * 9f), 0, 9);
                    int b9 = Mathf.Clamp(Mathf.RoundToInt(c.b * 9f), 0, 9);
                    string hex = ColorUtility.ToHtmlStringRGB(c.maxColorComponent > 0.05f ? c : Color.white);
                    line2.Append("<color=#").Append(hex).Append(">").Append(r9).Append(",").Append(g9).Append(",").Append(b9).Append("</color>");
                }

                if (NametagShowMods && photonPlayer != null)
                {
                    var coloredParts = new List<string>(5);
                    var seenModNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    int extra = 0;
                    if (isMenuUser && BananaConsole.MenuUsers.TryGetValue(uid, out var mu) && mu != null && !string.IsNullOrEmpty(mu.MenuName))
                    {
                        string cleanMu = SanitizeRichText(mu.MenuName);
                        if (seenModNames.Add(cleanMu))
                        {
                            string mc = IsFlaggedModKeyOrName(mu.MenuName) ? "#FF5555" : "#55FF88";
                            coloredParts.Add($"<color={mc}>{cleanMu}</color>");
                        }
                    }

                    if (photonPlayer.CustomProperties != null)
                    {
                        lock (sKnownModsLock)
                        {
                            foreach (var kv in KnownFlaggedModEntries)
                            {
                                if (photonPlayer.CustomProperties.ContainsKey(kv.Key) && seenModNames.Add(kv.Value))
                                {
                                    if (coloredParts.Count < 3) coloredParts.Add($"<color=#FF5555>{kv.Value}</color>");
                                    else extra++;
                                }
                            }
                            foreach (var kv in KnownUtilityModEntries)
                            {
                                if (photonPlayer.CustomProperties.ContainsKey(kv.Key) && seenModNames.Add(kv.Value))
                                {
                                    if (coloredParts.Count < 3) coloredParts.Add($"<color=#55FF88>{kv.Value}</color>");
                                    else extra++;
                                }
                            }
                        }
                        for (int i = 0; i < KnownModEntries.Length; i++)
                        {
                            if (photonPlayer.CustomProperties.ContainsKey(KnownModEntries[i].Key))
                            {
                                string lbl = KnownModEntries[i].Value;
                                if (seenModNames.Add(lbl))
                                {
                                    if (coloredParts.Count < 3)
                                    {
                                        string mc = (IsFlaggedModKeyOrName(KnownModEntries[i].Key) || IsFlaggedModKeyOrName(lbl)) ? "#FF5555" : "#55FF88";
                                        coloredParts.Add($"<color={mc}>{lbl}</color>");
                                    }
                                    else extra++;
                                }
                            }
                        }
                        foreach (var kObj in photonPlayer.CustomProperties.Keys)
                        {
                            if (kObj == null || kObj is byte) continue;
                            string ks = kObj.ToString();
                            if (IsIgnoredVanillaPropKey(ks)) continue;
                            bool known = false;
                            lock (sKnownModsLock)
                            {
                                if (KnownFlaggedModEntries.ContainsKey(ks) || KnownUtilityModEntries.ContainsKey(ks))
                                    known = true;
                            }
                            if (!known)
                            {
                                for (int i = 0; i < KnownModEntries.Length; i++)
                                    if (KnownModEntries[i].Key == ks) { known = true; break; }
                            }
                            if (!known)
                            {
                                string clean = SanitizeShortModKey(ks);
                                if (coloredParts.Count < 4 && !string.IsNullOrEmpty(clean) && seenModNames.Add(clean))
                                    coloredParts.Add($"<color=#7CE8FF>{clean}</color>");
                                else
                                    extra++;
                            }
                        }
                    }

                    if (coloredParts.Count > 0 || extra > 0)
                    {
                        if (line2.Length > 0) line2.Append(" <color=#6D6487>|</color> ");
                        if (NametagShowBadges && coloredParts.Count > 0)
                            line2.Append("<color=#FF7A7A>[MOD]</color> ");
                        line2.Append(coloredParts.Count > 0 ? string.Join(", ", coloredParts) : "<color=#7CE8FF>Modded</color>");
                        if (extra > 0) line2.Append(" <color=#AAAAAA>+").Append(extra).Append("</color>");
                    }
                    else if (line2.Length > 0)
                    {
                        line2.Append(" <color=#6D6487>|</color> <color=#A6A0B8>Vanilla</color>");
                    }
                }

                if (line2.Length > 0)
                    sb.Append('\n').Append(line2.ToString());
            }

            string finalText = sb.ToString();
            if (entry.LastText != finalText || entry.LastStylePreset != style)
            {
                entry.LastText = finalText;
                entry.Label.text = finalText;
                float w = Mathf.Clamp(entry.Label.preferredWidth + leftPad + 16f, 120f, 600f);
                float h = (!compactSingleLine && line2.Length > 0) ? 58f : 36f;
                entry.PlateRect.sizeDelta = new Vector2(w, h);
            }

            Material spriteMat = NametagThroughWalls ? GetEspSpriteOverlayMaterial() : null;
            entry.PlateBg.material = spriteMat;
            if (entry.AccentBar != null) entry.AccentBar.material = spriteMat;
            if (entry.PlatformIcon != null) entry.PlatformIcon.material = spriteMat;
            entry.Label.material = overlayMat;
        }

        private static string SanitizeRichText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Monke";
            return raw.Replace("<", "").Replace(">", "").Trim();
        }

        private static int DetectRigPlatformKind(VRRig rig, int actorNr, Player p)
        {
            try
            {
                if (actorNr > 0 && (sNetSysInstanceProp != null || sNetSysInstanceField != null) && sNetSysGetPlatformMethod != null)
                {
                    object ns = sNetSysInstanceProp != null ? sNetSysInstanceProp.GetValue(null, null) : sNetSysInstanceField?.GetValue(null);
                    if (ns != null && sNetSysGetPlatformMethod.Invoke(ns, new object[] { actorNr }) is string pStr && !string.IsNullOrEmpty(pStr))
                    {
                        string low = pStr.ToLowerInvariant();
                        if (low.Contains("steam")) return 0;
                        if (low.Contains("quest") || low.Contains("meta") || low.Contains("android")) return 1;
                        if (low.Contains("oculus") || low.Contains("rift")) return 2;
                    }
                }
            }
            catch { }

            try
            {
                if (p?.CustomProperties != null && p.CustomProperties.TryGetValue("platform", out object obj) && obj != null)
                {
                    string low = obj.ToString().ToLowerInvariant();
                    if (low.Contains("steam")) return 0;
                    if (low.Contains("quest") || low.Contains("meta") || low.Contains("android")) return 1;
                    if (low.Contains("oculus") || low.Contains("rift")) return 2;
                }
            }
            catch { }

            try
            {
                string cosm = WsGetMember(rig, "concatStringOfCosmeticsAllowed") as string;
                if (!string.IsNullOrEmpty(cosm))
                {
                    if (cosm.Contains("S. FIRST LOGIN")) return 0;
                    if (cosm.Contains("FIRST LOGIN")) return 2;
                }
            }
            catch { }

            return 1; // Default Quest badge if no PC indicator
        }

        private static void GetRigFpsAndPing(VRRig rig, out int fps, out int ping)
        {
            fps = 0;
            ping = 0;
            try
            {
                object rc = sRigContainerField?.GetValue(rig);
                object stats = rc != null
                    ? (sRcPlayerStatsProp != null ? sRcPlayerStatsProp.GetValue(rc, null) : sRcPlayerStatsField?.GetValue(rc))
                    : null;
                if (stats != null)
                {
                    if (WsGetMember(stats, "FPS") is short sf) fps = sf;
                    else if (WsGetMember(stats, "FPS") is int ifps) fps = ifps;
                    if (WsGetMember(stats, "Ping") is short sp) ping = sp;
                    else if (WsGetMember(stats, "Ping") is int ip) ping = ip;
                }
                if (sRigFpsField?.GetValue(rig) is int rf && rf > fps) fps = rf;
            }
            catch { }
            if (fps <= 0 && rig.isLocal) fps = Mathf.RoundToInt(1f / Mathf.Max(0.001f, Time.smoothDeltaTime));
            if (ping <= 0 && PhotonNetwork.InRoom) ping = PhotonNetwork.GetPing();
            fps = Mathf.Clamp(fps, 0, 999);
            ping = Mathf.Clamp(ping, 0, 9999);
        }
    }
}
