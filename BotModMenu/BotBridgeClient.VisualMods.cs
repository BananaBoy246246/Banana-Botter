using System;
using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        // Public custom Visual Mods Suite flags & settings
        public static readonly string[] VisualChamsColorLabels = { "Tag Status", "Player Fur RGB", "Violet Glow", "Rainbow" };
        public static readonly string[] VisualHandTrailColorLabels = { "Violet Glow", "Rainbow", "Player Fur RGB", "Neon Cyan" };
        public static readonly string[] VisualWorldThemeLabels = { "Default", "Midnight Neon", "Night Mode", "Sunset Neon", "Fullbright", "Rainbow Ambient" };
        public static readonly string[] VisualCrosshairLabels = { "Off", "Crisp Dot", "Crisp Cross", "Dynamic Ring" };

        public bool VisualArrayListEnabled;
        public bool VisualArrayListLowercase = true;
        public bool VisualArrayListRightSide = false;
        public bool QuickRoomJoinHudEnabled = true;
        public bool IsQuickRoomJoinTyping { get; private set; }
        public string QuickRoomJoinInput = "";
        public bool QuickRoomJoinExistingOnly = true;
        private bool quickRoomJoinCollapsed;
        private string quickRoomJoinStatus = "";
        private float quickRoomJoinStatusUntil = -10f;
        private Color quickRoomJoinStatusColor = Color.white;
        private bool quickRoomJoinHasCustomColor;
        private short quickRoomJoinLastErrCode;
        private string quickRoomJoinLastErrMsg = "";
        private bool quickRoomJoinSawFull;
        private bool quickRoomJoinSawClosed;
        private Coroutine quickRoomJoinRoutine;
        public bool VisualWatermarkEnabled;
        public bool VisualChamsEnabled;
        public int VisualChamsColorMode;
        public bool VisualCornerBoxEspEnabled;
        public bool VisualHandTrailsEnabled;
        public bool VisualHandTrailsAllPlayers;
        public int VisualHandTrailsColorMode;
        public int VisualWorldTheme;
        public bool VisualNoFog;
        public bool VisualFullbright;
        public bool VisualFootstepParticles;
        public bool VisualPcFovEnabled;
        public float VisualPcFov = 80f;
        public bool VisualThirdPersonCamEnabled;
        public float VisualThirdPersonDist = 2.6f;
        public int VisualCrosshairMode;
        public bool VisualTargetHudEnabled;
        public bool VisualMiniRadarEnabled;

        // Cached runtime objects
        private readonly Dictionary<VRRig, BananaChamsOverlay> activeChams = new Dictionary<VRRig, BananaChamsOverlay>();
        private readonly Dictionary<VRRig, TrailPairEntry> activeHandTrails = new Dictionary<VRRig, TrailPairEntry>();
        private readonly List<SparkleBurstEntry> activeSparkles = new List<SparkleBurstEntry>(24);
        private float lastVisualModsScanAt = -10f;
        private float lastPlayerColorSyncAt = -10f;
        private float lastSparkleCheckAt = -10f;

        private GameObject visualModsOverlayGo;
        private BananaVisualModsOverlay visualModsOverlay;

        // Original World/Camera restore snapshots
        private bool worldSnapshotSaved;
        private bool origFog;
        private Color origAmbientLight;
        private float origAmbientIntensity;
        private AmbientMode origAmbientMode;
        private Color origFogColor;
        private Color origCamBgColor;
        private bool worldThemeApplied;

        private bool fovSnapshotSaved;
        private float origCameraFov = 60f;
        private Camera fovTargetCam;

        private bool thirdPersonActiveLast;
        private Vector3 tpSmoothedPos;
        private bool tpHasSmoothed;

        private static Texture2D sWhiteTex;
        private static GUIStyle sHudTitleStyle;
        private static GUIStyle sHudSmallStyle;
        private static GUIStyle sHudArrayStyle;
        private static GUIStyle sQrTitleStyle;
        private static GUIStyle sQrMetaStyle;
        private static GUIStyle sQrFieldStyle;
        private static GUIStyle sQrPlaceholderStyle;
        private static GUIStyle sQrBtnStyle;
        private static GUIStyle sQrSegStyle;
        private static GUIStyle sQrKeycapStyle;
        private static GUIStyle sQrPillNameStyle;
        private static GUIStyle sQrPillMetaStyle;
        private static GUIStyle sQrFillR12;
        private static GUIStyle sQrBorderR12;
        private static GUIStyle sQrFillR8;
        private static GUIStyle sQrBorderR8;
        private static GUIStyle sQrFillR6;
        private static GUIStyle sQrBorderR6;
        private static GUIStyle sQrFillR4;
        private static GUIStyle sQrBorderR4;
        private static Texture2D sQrDotTex;
        private static readonly GUIContent sQrEmptyContent = new GUIContent("");

        // Neutral dark-graphite palette + toned semantics
        private static readonly Color QrPanelBg = new Color(0.078f, 0.078f, 0.086f, 0.94f);
        private static readonly Color QrRaisedBg = new Color(0.114f, 0.114f, 0.125f, 0.96f);
        private static readonly Color QrActiveBg = new Color(0.165f, 0.165f, 0.180f, 1.00f);
        private static readonly Color QrRecessedBg = new Color(0.055f, 0.055f, 0.063f, 0.98f);
        private static readonly Color QrHairline = new Color(0.929f, 0.929f, 0.949f, 0.08f);
        private static readonly Color QrHairlineHover = new Color(0.929f, 0.929f, 0.949f, 0.15f);
        private static readonly Color QrHairlineActive = new Color(0.929f, 0.929f, 0.949f, 0.12f);
        private static readonly Color QrTopHighlight = new Color(1.00f, 1.00f, 1.00f, 0.05f);
        private static readonly Color QrTextPrimary = new Color(0.929f, 0.929f, 0.937f, 1.00f);
        private static readonly Color QrTextSecondary = new Color(0.631f, 0.631f, 0.651f, 1.00f);
        private static readonly Color QrTextMuted = new Color(0.494f, 0.494f, 0.522f, 1.00f);
        private static readonly Color QrBrandFallback = new Color(0.949f, 0.780f, 0.180f, 1.00f);
        private static readonly Color QrGreen = new Color(0.298f, 0.765f, 0.541f, 1.00f);
        private static readonly Color QrAmber = new Color(0.898f, 0.663f, 0.235f, 1.00f);
        private static readonly Color QrRed = new Color(0.898f, 0.282f, 0.302f, 1.00f);
        private static readonly Color QrLeaveHoverBg = new Color(0.220f, 0.094f, 0.102f, 0.96f);
        private static readonly Color QrLeaveHoverBorder = new Color(0.898f, 0.282f, 0.302f, 0.38f);
        private static readonly Color QrLeaveHoverText = new Color(0.949f, 0.549f, 0.561f, 1.00f);

        private static Texture2D CreateRoundedRectTex(int size, int radius, bool borderOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            float half = size * 0.5f;
            float r = Mathf.Max(1f, radius - 0.5f);
            float innerHalf = half - r;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - innerHalf;
                    float py = Mathf.Abs(y + 0.5f - half) - innerHalf;
                    float ox = Mathf.Max(px, 0f);
                    float oy = Mathf.Max(py, 0f);
                    float dist = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(px, py), 0f) - r;
                    float alpha = borderOnly
                        ? Mathf.Clamp01(1f - Mathf.Abs(dist + 0.5f))
                        : Mathf.Clamp01(0.5f - dist);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateCircleDotTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            float half = size * 0.5f;
            float r = half - 1f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - dist));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static GUIStyle MakeNineSliceStyle(int radius, bool borderOnly)
        {
            int size = radius * 2 + 8;
            var tex = CreateRoundedRectTex(size, radius, borderOnly);
            return new GUIStyle
            {
                border = new RectOffset(radius, radius, radius, radius),
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                overflow = new RectOffset(0, 0, 0, 0),
                normal = { background = tex }
            };
        }

        private static void EnsureQuickRoomResources()
        {
            if (sQrFillR12 == null)
            {
                sQrFillR12 = MakeNineSliceStyle(12, false);
                sQrBorderR12 = MakeNineSliceStyle(12, true);
                sQrFillR8 = MakeNineSliceStyle(8, false);
                sQrBorderR8 = MakeNineSliceStyle(8, true);
                sQrFillR6 = MakeNineSliceStyle(6, false);
                sQrBorderR6 = MakeNineSliceStyle(6, true);
                sQrFillR4 = MakeNineSliceStyle(4, false);
                sQrBorderR4 = MakeNineSliceStyle(4, true);
                sQrDotTex = CreateCircleDotTex(16);
            }
            if (sQrTitleStyle == null)
            {
                sQrTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    normal = { textColor = QrTextPrimary }
                };
            }
            if (sQrMetaStyle == null)
            {
                sQrMetaStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleRight,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                    normal = { textColor = QrTextSecondary }
                };
            }
            if (sQrFieldStyle == null)
            {
                sQrFieldStyle = new GUIStyle(GUI.skin.textField)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    normal = { background = null, textColor = QrTextPrimary },
                    focused = { background = null, textColor = QrTextPrimary },
                    hover = { background = null, textColor = QrTextPrimary },
                    active = { background = null, textColor = QrTextPrimary }
                };
            }
            if (sQrPlaceholderStyle == null)
            {
                sQrPlaceholderStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    normal = { textColor = QrTextMuted }
                };
            }
            if (sQrBtnStyle == null)
            {
                sQrBtnStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false
                };
            }
            if (sQrSegStyle == null)
            {
                sQrSegStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false
                };
            }
            if (sQrKeycapStyle == null)
            {
                sQrKeycapStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = QrTextMuted }
                };
            }
            if (sQrPillNameStyle == null)
            {
                sQrPillNameStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    normal = { textColor = QrTextPrimary }
                };
            }
            if (sQrPillMetaStyle == null)
            {
                sQrPillMetaStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Normal,
                    alignment = TextAnchor.MiddleRight,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                    wordWrap = false,
                    normal = { textColor = QrTextMuted }
                };
            }
        }

        private static GUIStyle ResolveQrStyle(int radius, bool borderOnly)
        {
            if (radius >= 12) return borderOnly ? sQrBorderR12 : sQrFillR12;
            if (radius >= 8) return borderOnly ? sQrBorderR8 : sQrFillR8;
            if (radius >= 6) return borderOnly ? sQrBorderR6 : sQrFillR6;
            return borderOnly ? sQrBorderR4 : sQrFillR4;
        }

        private static void DrawQrRoundedFill(Rect r, int radius, Color c)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            GUIStyle st = ResolveQrStyle(radius, false);
            if (st == null) return;
            Color prev = GUI.color;
            GUI.color = c;
            st.Draw(r, false, false, false, false);
            GUI.color = prev;
        }

        private static void DrawQrRoundedBorder(Rect r, int radius, Color c)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            GUIStyle st = ResolveQrStyle(radius, true);
            if (st == null) return;
            Color prev = GUI.color;
            GUI.color = c;
            st.Draw(r, false, false, false, false);
            GUI.color = prev;
        }

        private static void DrawQrDot(Rect r, Color c)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || sQrDotTex == null) return;
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, sQrDotTex, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        private static Color GetContrastTextColor(Color bg)
        {
            float lum = 0.2126f * bg.r + 0.7152f * bg.g + 0.0722f * bg.b;
            return lum > 0.48f
                ? new Color(0.067f, 0.067f, 0.075f, 1f)
                : new Color(0.957f, 0.957f, 0.965f, 1f);
        }
        private static readonly Color HudBg = new Color(0.059f, 0.043f, 0.102f, 0.86f);
        private static readonly Color HudBorder = new Color(0.45f, 0.33f, 0.72f, 0.65f);
        private static readonly Color HudAccent = new Color(0.718f, 0.580f, 0.957f, 1f);

        private sealed class TrailPairEntry
        {
            public GameObject LeftGo;
            public GameObject RightGo;
            public TrailRenderer Left;
            public TrailRenderer Right;
            public Material Mat;
        }

        private sealed class SparkleBurstEntry
        {
            public GameObject Go;
            public LineRenderer Line;
            public Material Mat;
            public Vector3 Center;
            public Color Color;
            public float SpawnTime;
        }

        private sealed class BananaChamsOverlay : MonoBehaviour
        {
            public SkinnedMeshRenderer Source;
            private GameObject shellGo;
            private MeshFilter mf;
            private MeshRenderer mr;
            private Mesh baked;
            private Material mat;
            private int nextBakeFrame;

            private void Awake()
            {
                Source = GetComponent<SkinnedMeshRenderer>();
                shellGo = new GameObject("BananaChamsShell");
                shellGo.transform.SetParent(transform, false);
                mf = shellGo.AddComponent<MeshFilter>();
                mr = shellGo.AddComponent<MeshRenderer>();
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default") ?? GetEspOverlayShader();
                mat = sh != null ? new Material(sh) : new Material(Shader.Find("Unlit/Color"));
                mat.renderQueue = 3992;
                mr.material = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                baked = new Mesh();
                mf.mesh = baked;
            }

            public void SetColor(Color c)
            {
                if (mat == null) return;
                c.a = 0.34f;
                mat.color = c;
            }

            private void LateUpdate()
            {
                if (Source == null || !Source.enabled)
                {
                    if (mr != null) mr.enabled = false;
                    return;
                }
                if (mr != null && !mr.enabled) mr.enabled = true;
                if (Time.frameCount < nextBakeFrame) return;
                Camera cam = Camera.main;
                float dist = cam != null ? Vector3.Distance(transform.position, cam.transform.position) : 0f;
                nextBakeFrame = Time.frameCount + (dist < 12f ? 1 : (dist < 24f ? 2 : 3));
                Source.BakeMesh(baked);
            }

            private void OnDestroy()
            {
                if (baked != null) { Destroy(baked); baked = null; }
                if (mat != null) { Destroy(mat); mat = null; }
                if (shellGo != null) { Destroy(shellGo); shellGo = null; }
            }
        }

        private sealed class BananaVisualModsOverlay : MonoBehaviour, IMatchmakingCallbacks
        {
            public BotBridgeClient Owner;

            private void OnEnable()
            {
                try { PhotonNetwork.AddCallbackTarget(this); } catch { }
            }

            private void OnDisable()
            {
                try { PhotonNetwork.RemoveCallbackTarget(this); } catch { }
            }

            private void OnDestroy()
            {
                try { PhotonNetwork.RemoveCallbackTarget(this); } catch { }
            }

            public void OnJoinRoomFailed(short returnCode, string message)
            {
                Owner?.OnQuickRoomJoinFailed(returnCode, message);
            }

            public void OnFriendListUpdate(List<FriendInfo> friendList) { }
            public void OnCreatedRoom() { }
            public void OnCreateRoomFailed(short returnCode, string message) { }
            public void OnJoinedRoom() { }
            public void OnJoinRandomFailed(short returnCode, string message) { }
            public void OnPreLeavingRoom() { }
            public void OnLeftRoom() { }

            private void OnGUI()
            {
                if (Owner == null || Event.current == null) return;
                GUI.depth = -500;
                if (!BananaEmoteWheel.IsOpen)
                {
                    Owner.DrawQuickRoomJoinHudOnGui();
                    AiLoggingGui.DrawOnGui(Owner);
                }
                if (Event.current.type == EventType.Repaint)
                    Owner.DrawVisualModsOnGui();
            }

            private void LateUpdate()
            {
                if (Owner != null)
                    Owner.UpdateVisualCameraLate();
            }
        }

        private void ResetVisualMods()
        {
            VisualArrayListEnabled = false;
            VisualWatermarkEnabled = false;
            VisualChamsEnabled = false;
            VisualCornerBoxEspEnabled = false;
            VisualHandTrailsEnabled = false;
            VisualWorldTheme = 0;
            VisualNoFog = false;
            VisualFullbright = false;
            VisualFootstepParticles = false;
            VisualPcFovEnabled = false;
            VisualThirdPersonCamEnabled = false;
            VisualCrosshairMode = 0;
            VisualTargetHudEnabled = false;
            VisualMiniRadarEnabled = false;
            ClearAllChams();
            ClearAllHandTrails();
            ClearAllSparkles();
            RestoreWorldVisuals();
            RestorePcFov();
            tpHasSmoothed = false;
            thirdPersonActiveLast = false;
        }

        private void DisposeVisualMods()
        {
            ClearAllChams();
            ClearAllHandTrails();
            ClearAllSparkles();
            RestoreWorldVisuals();
            RestorePcFov();
            if (visualModsOverlayGo != null)
            {
                UnityEngine.Object.Destroy(visualModsOverlayGo);
                visualModsOverlayGo = null;
                visualModsOverlay = null;
            }
        }

        private static bool ColorsDiffer(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) > 0.015f || Mathf.Abs(a.g - b.g) > 0.015f || Mathf.Abs(a.b - b.b) > 0.015f;

        private static Color ReadMatColorSafe(Material m, Color fallback)
        {
            if (m == null) return fallback;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.color;
            return fallback;
        }

        private void SyncAllPlayerColorCodes(float now)
        {
            if (now - lastPlayerColorSyncAt < 0.30f) return;
            lastPlayerColorSyncAt = now;
            if (!PhotonNetwork.InRoom && VRRig.LocalRig == null) return;

            UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
            for (int i = 0; i < objs.Length; i++)
            {
                var rig = objs[i] as VRRig;
                if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                try
                {
                    if (!rig.isLocal && !rig.colorInitialized) continue;
                    Color raw = rig.playerColor;
                    if (float.IsNaN(raw.r) || float.IsNaN(raw.g) || float.IsNaN(raw.b) ||
                        float.IsInfinity(raw.r) || float.IsInfinity(raw.g) || float.IsInfinity(raw.b))
                        continue;

                    Color c = new Color(Mathf.Clamp01(raw.r), Mathf.Clamp01(raw.g), Mathf.Clamp01(raw.b), 1f);
                    var br = rig.bodyRenderer;
                    if (br == null) continue;

                    Material defInst = rig.myDefaultSkinMaterialInstance ?? br.myDefaultSkinMaterialInstance;
                    if (defInst != null && ColorsDiffer(ReadMatColorSafe(defInst, c), c))
                    {
                        br.UpdateColor(c);
                    }

                    bool wearingNormalFur = rig.setMatIndex == 0 &&
                        rig.CurrentCosmeticSkin == null &&
                        rig.CurrentModeSkin == null &&
                        rig.TemporaryEffectSkin == null;
                    if (wearingNormalFur)
                    {
                        Material curShared = rig.mainSkin != null ? rig.mainSkin.sharedMaterial : null;
                        if (defInst != null && curShared != defInst)
                        {
                            br.SetMaterialIndex(0);
                            br.UpdateColor(c);
                        }
                        else if (curShared != null && ColorsDiffer(ReadMatColorSafe(curShared, c), c))
                        {
                            br.UpdateColor(c);
                        }
                    }
                }
                catch { }
            }
        }

        private void ClearAllChams()
        {
            foreach (var kv in activeChams)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            activeChams.Clear();
        }

        private void ClearAllHandTrails()
        {
            foreach (var kv in activeHandTrails)
            {
                var t = kv.Value;
                if (t == null) continue;
                if (t.LeftGo != null) UnityEngine.Object.Destroy(t.LeftGo);
                if (t.RightGo != null) UnityEngine.Object.Destroy(t.RightGo);
                if (t.Mat != null) UnityEngine.Object.Destroy(t.Mat);
            }
            activeHandTrails.Clear();
        }

        private void ClearAllSparkles()
        {
            for (int i = 0; i < activeSparkles.Count; i++)
            {
                var s = activeSparkles[i];
                if (s?.Mat != null) UnityEngine.Object.Destroy(s.Mat);
                if (s?.Go != null) UnityEngine.Object.Destroy(s.Go);
            }
            activeSparkles.Clear();
        }

        private void EnsureVisualModsOverlay()
        {
            bool needOverlay = QuickRoomJoinHudEnabled || VisualArrayListEnabled || VisualWatermarkEnabled || VisualCornerBoxEspEnabled ||
                               VisualCrosshairMode > 0 || VisualTargetHudEnabled || VisualMiniRadarEnabled ||
                               VisualThirdPersonCamEnabled;
            if (!needOverlay)
            {
                if (visualModsOverlayGo != null) visualModsOverlayGo.SetActive(false);
                return;
            }
            if (visualModsOverlayGo == null)
            {
                visualModsOverlayGo = new GameObject("BananaVisualModsOverlay");
                UnityEngine.Object.DontDestroyOnLoad(visualModsOverlayGo);
                visualModsOverlay = visualModsOverlayGo.AddComponent<BananaVisualModsOverlay>();
                visualModsOverlay.Owner = this;
            }
            else if (!visualModsOverlayGo.activeSelf)
            {
                visualModsOverlayGo.SetActive(true);
            }
        }

        private void TickVisualMods(float now)
        {
            EnsureVisualModsOverlay();
            SyncAllPlayerColorCodes(now);
            ApplyWorldVisuals(now);
            ApplyPcFov();

            if (!VisualChamsEnabled && activeChams.Count > 0) ClearAllChams();
            if (!VisualHandTrailsEnabled && activeHandTrails.Count > 0) ClearAllHandTrails();
            if (!VisualFootstepParticles && activeSparkles.Count > 0) ClearAllSparkles();

            if (VisualChamsEnabled || VisualHandTrailsEnabled)
            {
                UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
                var seen = new HashSet<VRRig>();

                for (int i = 0; i < objs.Length; i++)
                {
                    var rig = objs[i] as VRRig;
                    if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                    seen.Add(rig);
                    bool isOwnLeg = IsOwnLegBotRig(rig);

                    if (VisualChamsEnabled)
                    {
                        if (rig.isLocal || isOwnLeg || rig.mainSkin == null)
                        {
                            if (activeChams.TryGetValue(rig, out var oldC))
                            {
                                if (oldC != null) UnityEngine.Object.Destroy(oldC);
                                activeChams.Remove(rig);
                            }
                        }
                        else
                        {
                            if (!activeChams.TryGetValue(rig, out var ch) || ch == null)
                            {
                                ch = rig.mainSkin.gameObject.GetComponent<BananaChamsOverlay>();
                                if (ch == null) ch = rig.mainSkin.gameObject.AddComponent<BananaChamsOverlay>();
                                activeChams[rig] = ch;
                            }
                            ch.SetColor(ResolveChamsColor(rig, now));
                        }
                    }

                    if (VisualHandTrailsEnabled)
                    {
                        bool wantTrail = rig.isLocal || (VisualHandTrailsAllPlayers && !isOwnLeg);
                        if (!wantTrail)
                        {
                            RemoveHandTrail(rig);
                        }
                        else
                        {
                            UpdateHandTrailForRig(rig, now);
                        }
                    }
                }

                if (now - lastVisualModsScanAt >= 1.0f)
                {
                    lastVisualModsScanAt = now;
                    PruneVisualMods(seen);
                }
            }

            if (VisualFootstepParticles)
                TickFootstepSparkles(now);
        }

        private void RemoveHandTrail(VRRig rig)
        {
            if (activeHandTrails.TryGetValue(rig, out var t))
            {
                if (t?.LeftGo != null) UnityEngine.Object.Destroy(t.LeftGo);
                if (t?.RightGo != null) UnityEngine.Object.Destroy(t.RightGo);
                if (t?.Mat != null) UnityEngine.Object.Destroy(t.Mat);
                activeHandTrails.Remove(rig);
            }
        }

        private void UpdateHandTrailForRig(VRRig rig, float now)
        {
            if (rig == null) return;
            Transform lh = rig.leftHandTransform;
            Transform rh = rig.rightHandTransform;
            if (lh == null && rh == null) return;

            if (!activeHandTrails.TryGetValue(rig, out var entry) || entry == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? GetEspOverlayShader();
                var mat = sh != null ? new Material(sh) : new Material(Shader.Find("Unlit/Color"));
                mat.renderQueue = 3996;
                entry = new TrailPairEntry { Mat = mat };
                if (lh != null) entry.Left = CreateTrailChild(lh, "BananaHandTrailL", mat, out entry.LeftGo);
                if (rh != null) entry.Right = CreateTrailChild(rh, "BananaHandTrailR", mat, out entry.RightGo);
                activeHandTrails[rig] = entry;
            }

            Color c = VisualHandTrailsColorMode switch
            {
                1 => Color.HSVToRGB((now * 0.4f) % 1f, 0.85f, 1f),
                2 => (rig.playerColor.maxColorComponent > 0.08f ? rig.playerColor : HudAccent),
                3 => new Color(0.22f, 0.92f, 1f, 1f),
                _ => HudAccent
            };
            c.a = 1f;
            if (entry.Mat != null) entry.Mat.color = c;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(c, 0f), new GradientColorKey(new Color(c.r, c.g, c.b), 1f) },
                new[] { new GradientAlphaKey(0.88f, 0f), new GradientAlphaKey(0f, 1f) });
            if (entry.Left != null) entry.Left.colorGradient = grad;
            if (entry.Right != null) entry.Right.colorGradient = grad;
        }

        private static TrailRenderer CreateTrailChild(Transform parent, string name, Material mat, out GameObject go)
        {
            go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            var tr = go.AddComponent<TrailRenderer>();
            tr.material = mat;
            tr.time = 0.42f;
            tr.minVertexDistance = 0.04f;
            tr.startWidth = 0.042f;
            tr.endWidth = 0.004f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            return tr;
        }

        private Color ResolveChamsColor(VRRig rig, float now)
        {
            switch (VisualChamsColorMode)
            {
                case 1:
                    {
                        Color c = rig.playerColor;
                        return c.maxColorComponent > 0.08f ? c : HudAccent;
                    }
                case 2:
                    return HudAccent;
                case 3:
                    return Color.HSVToRGB((now * 0.25f) % 1f, 0.8f, 1f);
                default:
                    return IsRigTaggedMaterial(rig) ? new Color(1f, 0.25f, 0.25f, 1f) : new Color(0.35f, 1f, 0.58f, 1f);
            }
        }

        private void PruneVisualMods(HashSet<VRRig> seen)
        {
            if (activeChams.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeChams)
                    if (kv.Key == null || !seen.Contains(kv.Key)) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++)
                {
                    if (activeChams[dead[i]] != null) UnityEngine.Object.Destroy(activeChams[dead[i]]);
                    activeChams.Remove(dead[i]);
                }
            }
            if (activeHandTrails.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeHandTrails)
                    if (kv.Key == null || !seen.Contains(kv.Key)) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++)
                    RemoveHandTrail(dead[i]);
            }
        }

        private void TickFootstepSparkles(float now)
        {
            // Spawn subtle star burst when WalkSim is moving on ground periodically
            if (BananaLegsWalkSim.WalkSimLegsEnabled && BananaLegsWalkSim.CurrentHorizSpeedNorm > 0.15f &&
                now - lastSparkleCheckAt >= 0.24f)
            {
                lastSparkleCheckAt = now;
                if (BananaLegsWalkSim.TryGetWalkSimGroundY(out float gy) && VRRig.LocalRig != null && activeSparkles.Count < 20)
                {
                    Vector3 p = VRRig.LocalRig.transform.position;
                    p.y = gy + 0.05f;
                    SpawnSparkleBurst(p, HudAccent, now);
                }
            }

            for (int i = activeSparkles.Count - 1; i >= 0; i--)
            {
                var s = activeSparkles[i];
                float age = now - s.SpawnTime;
                if (s == null || s.Go == null || age >= 0.55f)
                {
                    if (s?.Mat != null) UnityEngine.Object.Destroy(s.Mat);
                    if (s?.Go != null) UnityEngine.Object.Destroy(s.Go);
                    activeSparkles.RemoveAt(i);
                    continue;
                }
                float t = age / 0.55f;
                float r = Mathf.Lerp(0.06f, 0.36f, t);
                Color c = s.Color;
                c.a = (1f - t) * 0.9f;
                s.Mat.color = c;
                s.Line.widthMultiplier = Mathf.Lerp(0.018f, 0.004f, t);
                for (int k = 0; k < 8; k++)
                {
                    float a = k * (Mathf.PI * 0.25f) + t * 1.4f;
                    float rr = (k % 2 == 0) ? r : r * 0.42f;
                    s.Line.SetPosition(k, s.Center + new Vector3(Mathf.Cos(a) * rr, 0.02f + t * 0.08f, Mathf.Sin(a) * rr));
                }
            }
        }

        private void SpawnSparkleBurst(Vector3 pos, Color col, float now)
        {
            var go = new GameObject("BananaFootSparkle");
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = 8;
            Shader sh = Shader.Find("Sprites/Default") ?? GetEspOverlayShader();
            var mat = sh != null ? new Material(sh) : new Material(Shader.Find("Unlit/Color"));
            mat.color = col;
            lr.material = mat;
            lr.widthMultiplier = 0.018f;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            activeSparkles.Add(new SparkleBurstEntry { Go = go, Line = lr, Mat = mat, Center = pos, Color = col, SpawnTime = now });
        }

        private void ApplyWorldVisuals(float now)
        {
            bool wantAny = VisualWorldTheme != 0 || VisualNoFog || VisualFullbright;
            if (!wantAny)
            {
                if (worldThemeApplied) RestoreWorldVisuals();
                return;
            }
            if (!worldSnapshotSaved)
            {
                worldSnapshotSaved = true;
                origFog = RenderSettings.fog;
                origFogColor = RenderSettings.fogColor;
                origAmbientLight = RenderSettings.ambientLight;
                origAmbientIntensity = RenderSettings.ambientIntensity;
                origAmbientMode = RenderSettings.ambientMode;
                Camera mc = Camera.main;
                origCamBgColor = mc != null ? mc.backgroundColor : Color.black;
            }
            worldThemeApplied = true;
            RenderSettings.fog = !VisualNoFog && origFog;

            if (VisualFullbright || VisualWorldTheme == 4)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.95f, 0.95f, 1.0f, 1f);
                RenderSettings.ambientIntensity = 1.65f;
            }
            else if (VisualWorldTheme == 1) // custom Midnight
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.24f, 0.16f, 0.38f, 1f);
                RenderSettings.ambientIntensity = 0.9f;
                RenderSettings.fogColor = new Color(0.08f, 0.05f, 0.16f, 1f);
                if (Camera.main != null) Camera.main.backgroundColor = new Color(0.06f, 0.04f, 0.12f, 1f);
            }
            else if (VisualWorldTheme == 2) // Night Mode
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.10f, 0.12f, 0.22f, 1f);
                RenderSettings.ambientIntensity = 0.55f;
                RenderSettings.fogColor = new Color(0.03f, 0.04f, 0.08f, 1f);
                if (Camera.main != null) Camera.main.backgroundColor = new Color(0.02f, 0.03f, 0.06f, 1f);
            }
            else if (VisualWorldTheme == 3) // Sunset Neon
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.88f, 0.42f, 0.36f, 1f);
                RenderSettings.ambientIntensity = 1.15f;
                RenderSettings.fogColor = new Color(0.45f, 0.18f, 0.34f, 1f);
                if (Camera.main != null) Camera.main.backgroundColor = new Color(0.22f, 0.08f, 0.18f, 1f);
            }
            else if (VisualWorldTheme == 5) // Rainbow Ambient
            {
                Color rc = Color.HSVToRGB((now * 0.12f) % 1f, 0.55f, 0.95f);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = rc;
                RenderSettings.ambientIntensity = 1.15f;
                RenderSettings.fogColor = rc * 0.45f;
            }
            else
            {
                RenderSettings.ambientMode = origAmbientMode;
                RenderSettings.ambientLight = origAmbientLight;
                RenderSettings.ambientIntensity = origAmbientIntensity;
                RenderSettings.fogColor = origFogColor;
            }
        }

        private void RestoreWorldVisuals()
        {
            if (!worldSnapshotSaved) return;
            try
            {
                RenderSettings.fog = origFog;
                RenderSettings.fogColor = origFogColor;
                RenderSettings.ambientMode = origAmbientMode;
                RenderSettings.ambientLight = origAmbientLight;
                RenderSettings.ambientIntensity = origAmbientIntensity;
                if (Camera.main != null) Camera.main.backgroundColor = origCamBgColor;
            }
            catch { }
            worldThemeApplied = false;
        }

        private void ApplyPcFov()
        {
            if (XRSettings.isDeviceActive || !VisualPcFovEnabled || BananaLegsWalkSim.IsFirstPerson)
            {
                RestorePcFov();
                return;
            }
            Camera cam = GetActiveEspCamera();
            if (cam == null) return;
            if (!fovSnapshotSaved || fovTargetCam != cam)
            {
                RestorePcFov();
                fovTargetCam = cam;
                origCameraFov = cam.fieldOfView;
                fovSnapshotSaved = true;
            }
            cam.fieldOfView = Mathf.Clamp(VisualPcFov, 60f, 120f);
        }

        private void RestorePcFov()
        {
            if (!fovSnapshotSaved) return;
            try
            {
                if (fovTargetCam != null)
                    fovTargetCam.fieldOfView = origCameraFov;
            }
            catch { }
            fovSnapshotSaved = false;
            fovTargetCam = null;
        }

        private void UpdateVisualCameraLate()
        {
            bool active = !XRSettings.isDeviceActive && VisualThirdPersonCamEnabled && !BananaLegsWalkSim.IsFirstPerson && !BananaLegsWalkSim.IsPuppetCameraActive;
            if (!active)
            {
                thirdPersonActiveLast = false;
                tpHasSmoothed = false;
                return;
            }
            VRRig rig = VRRig.LocalRig;
            Camera cam = GetActiveEspCamera();
            if (rig == null || cam == null) return;

            Vector3 fwd = BananaLegsWalkSim.GetWalkSimForward(rig);
            Vector3 pivot = rig.transform.position + Vector3.up * (0.48f * Mathf.Max(0.4f, rig.scaleFactor));
            float dist = Mathf.Clamp(VisualThirdPersonDist, 1.4f, 5.0f);
            Vector3 desired = pivot - fwd * dist + Vector3.up * 0.55f;

            Vector3 dir = desired - pivot;
            float dLen = dir.magnitude;
            if (dLen > 0.1f && Physics.SphereCast(pivot, 0.16f, dir / dLen, out RaycastHit hit, dLen, ~0, QueryTriggerInteraction.Ignore))
            {
                desired = pivot + (dir / dLen) * Mathf.Max(0.55f, hit.distance - 0.18f);
            }

            if (!tpHasSmoothed || !thirdPersonActiveLast)
            {
                tpSmoothedPos = desired;
                tpHasSmoothed = true;
                thirdPersonActiveLast = true;
            }
            else
            {
                tpSmoothedPos = Vector3.Lerp(tpSmoothedPos, desired, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
            }
            cam.transform.position = tpSmoothedPos;
            cam.transform.LookAt(pivot + Vector3.up * 0.08f);
        }

        private static Texture2D GetWhiteTex()
        {
            if (sWhiteTex != null) return sWhiteTex;
            sWhiteTex = new Texture2D(1, 1);
            sWhiteTex.SetPixel(0, 0, Color.white);
            sWhiteTex.Apply();
            return sWhiteTex;
        }

        private static void EnsureGuiStyles()
        {
            if (sHudTitleStyle != null) return;
            sHudTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
                richText = true
            };
            sHudSmallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(0.84f, 0.80f, 0.94f, 1f) },
                richText = true
            };
            sHudArrayStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                normal = { textColor = new Color(0.86f, 0.86f, 0.90f, 1f) }
            };
        }

        private static void DrawRectSolid(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, GetWhiteTex());
            GUI.color = prev;
        }

        private static void DrawRectBorder(Rect r, float thick, Color c)
        {
            DrawRectSolid(new Rect(r.x, r.y, r.width, thick), c);
            DrawRectSolid(new Rect(r.x, r.yMax - thick, r.width, thick), c);
            DrawRectSolid(new Rect(r.x, r.y, thick, r.height), c);
            DrawRectSolid(new Rect(r.xMax - thick, r.y, thick, r.height), c);
        }

        private static string SanitizeQuickRoomCode(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder(16);
            for (int i = 0; i < raw.Length && sb.Length < 16; i++)
            {
                char c = char.ToUpperInvariant(raw[i]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                    sb.Append(c);
            }
            return sb.ToString();
        }

        private void SetQuickRoomStatus(string msg, float duration, Color? color = null)
        {
            quickRoomJoinStatus = msg ?? "";
            quickRoomJoinStatusUntil = Time.realtimeSinceStartup + duration;
            if (color.HasValue)
            {
                quickRoomJoinStatusColor = color.Value;
                quickRoomJoinHasCustomColor = true;
            }
            else
            {
                quickRoomJoinHasCustomColor = false;
            }
        }

        internal void OnQuickRoomJoinFailed(short returnCode, string message)
        {
            quickRoomJoinLastErrCode = returnCode;
            quickRoomJoinLastErrMsg = message ?? "";
            if (returnCode == ErrorCode.GameFull)
                quickRoomJoinSawFull = true;
            else if (returnCode == ErrorCode.GameClosed)
                quickRoomJoinSawClosed = true;
        }

        private (string text, Color color) FormatQuickJoinError(string code, bool existingOnly)
        {
            if (quickRoomJoinSawFull || quickRoomJoinLastErrCode == ErrorCode.GameFull)
                return ($"Room full · {code}", QrRed);
            if (quickRoomJoinSawClosed || quickRoomJoinLastErrCode == ErrorCode.GameClosed)
                return ($"Room closed · {code}", QrRed);
            if (quickRoomJoinLastErrCode == ErrorCode.GameDoesNotExist || existingOnly)
                return ($"Not found · {code}", QrAmber);
            if (quickRoomJoinLastErrCode == ErrorCode.MaxCcuReached)
                return ("Server full", QrRed);
            if (quickRoomJoinLastErrCode == ErrorCode.JoinFailedFoundActiveJoiner)
                return ("Already joining", QrAmber);
            if (quickRoomJoinLastErrCode == ErrorCode.JoinFailedFoundExcludedUserId || quickRoomJoinLastErrCode == 32748)
                return ($"Blocked · {code}", QrRed);
            if (!PhotonNetwork.IsConnected && (NetworkSystem.Instance == null || !NetworkSystem.Instance.IsOnline))
                return ("Offline", QrRed);
            if (quickRoomJoinLastErrCode != 0)
                return ($"Join error {quickRoomJoinLastErrCode}", QrRed);
            return ("Join failed", QrRed);
        }

        private void SummonBotsAfterQuickJoin()
        {
            manualDisconnectRequested = false;
            Summoned = true;
            summonSeq++;
            if (ConnectedClientCount == 0)
            {
                try { StartHost(); OpenEngineGuiNow(); } catch { }
            }
        }

        public void LeaveRoomFromQuickHud()
        {
            EnsureVisualModsOverlay();
            if (quickRoomJoinRoutine != null && visualModsOverlay != null)
            {
                try { visualModsOverlay.StopCoroutine(quickRoomJoinRoutine); } catch { }
                quickRoomJoinRoutine = null;
            }
            if (visualModsOverlay == null)
            {
                try { _ = NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
                SetQuickRoomStatus("Left room", 3f, QrTextSecondary);
                return;
            }
            quickRoomJoinRoutine = visualModsOverlay.StartCoroutine(QuickLeaveRoomCoroutine());
        }

        private System.Collections.IEnumerator QuickLeaveRoomCoroutine()
        {
            SetQuickRoomStatus("Leaving", 4f, QrAmber);
            System.Threading.Tasks.Task leaveTask = null;
            try { leaveTask = NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
            float deadline = Time.realtimeSinceStartup + 4.0f;
            while (Time.realtimeSinceStartup < deadline &&
                   ((leaveTask != null && !leaveTask.IsCompleted) || PhotonNetwork.InRoom ||
                    (NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)))
            {
                yield return new WaitForSeconds(0.10f);
            }
            SetQuickRoomStatus("Left room", 3f, QrTextSecondary);
            quickRoomJoinRoutine = null;
        }

        public void JoinRoomAndFollowBots(string rawCode)
        {
            string code = SanitizeQuickRoomCode(rawCode);
            if (string.IsNullOrEmpty(code))
            {
                SetQuickRoomStatus("Enter a room code", 2.5f, QrAmber);
                return;
            }
            QuickRoomJoinInput = code;
            EnsureVisualModsOverlay();
            if (visualModsOverlay == null)
            {
                SetQuickRoomStatus("Overlay unavailable", 3f, QrRed);
                return;
            }
            if (quickRoomJoinRoutine != null)
            {
                try { visualModsOverlay.StopCoroutine(quickRoomJoinRoutine); } catch { }
                quickRoomJoinRoutine = null;
            }
            quickRoomJoinRoutine = visualModsOverlay.StartCoroutine(QuickJoinRoomCoroutine(code));
        }

        private System.Collections.IEnumerator QuickJoinRoomCoroutine(string code)
        {
            bool existingOnly = QuickRoomJoinExistingOnly;

            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null &&
                string.Equals(PhotonNetwork.CurrentRoom.Name, code, StringComparison.OrdinalIgnoreCase))
            {
                SummonBotsAfterQuickJoin();
                int curCnt = PhotonNetwork.CurrentRoom.PlayerCount;
                int curMax = PhotonNetwork.CurrentRoom.MaxPlayers;
                SetQuickRoomStatus($"In {PhotonNetwork.CurrentRoom.Name} · {curCnt}/{curMax}", 4f, QrGreen);
                quickRoomJoinRoutine = null;
                yield break;
            }

            quickRoomJoinLastErrCode = 0;
            quickRoomJoinLastErrMsg = "";
            quickRoomJoinSawFull = false;
            quickRoomJoinSawClosed = false;
            SetQuickRoomStatus(existingOnly ? $"Finding {code}" : $"Joining {code}", 15f, QrAmber);

            // Cleanly leave any current different room via NetworkSystem (never raw PhotonNetwork.Disconnect)
            if ((NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom) || PhotonNetwork.InRoom)
            {
                System.Threading.Tasks.Task leaveTask = null;
                try { leaveTask = NetworkSystem.Instance?.ReturnToSinglePlayer(); } catch { }
                float leaveDeadline = Time.realtimeSinceStartup + 4.0f;
                while (Time.realtimeSinceStartup < leaveDeadline &&
                       ((leaveTask != null && !leaveTask.IsCompleted) || PhotonNetwork.InRoom ||
                        (NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)))
                {
                    yield return new WaitForSeconds(0.10f);
                }
                yield return new WaitForSeconds(0.25f);
            }

            if (existingOnly)
            {
                if (NetworkSystem.Instance == null)
                {
                    SetQuickRoomStatus("Offline", 5f, QrRed);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast("NetworkSystem unavailable", 3f);
                    quickRoomJoinRoutine = null;
                    yield break;
                }
                var cfg = new RoomConfig
                {
                    isPublic = false,
                    isJoinable = true,
                    MaxPlayers = 10,
                    createIfMissing = false,
                    CustomProps = new ExitGames.Client.Photon.Hashtable()
                };
                System.Threading.Tasks.Task<NetJoinResult> joinTask = null;
                try { joinTask = NetworkSystem.Instance.ConnectToRoom(code, cfg, -1); }
                catch
                {
                    SetQuickRoomStatus("Join failed", 5f, QrRed);
                    quickRoomJoinRoutine = null;
                    yield break;
                }

                float joinDeadline = Time.realtimeSinceStartup + 12.0f;
                while (Time.realtimeSinceStartup < joinDeadline && joinTask != null && !joinTask.IsCompleted)
                    yield return new WaitForSeconds(0.10f);

                NetJoinResult result = (joinTask != null && joinTask.IsCompleted && !joinTask.IsFaulted && !joinTask.IsCanceled)
                    ? joinTask.Result
                    : NetJoinResult.Failed_Other;

                if (result == NetJoinResult.Success || result == NetJoinResult.AlreadyInRoom)
                {
                    SummonBotsAfterQuickJoin();
                    string rName = PhotonNetwork.CurrentRoom?.Name ?? NetworkSystem.Instance.RoomName ?? code;
                    int cnt = PhotonNetwork.CurrentRoom?.PlayerCount ?? NetworkSystem.Instance.RoomPlayerCount;
                    int max = PhotonNetwork.CurrentRoom?.MaxPlayers ?? 10;
                    SetQuickRoomStatus($"Joined {rName} · {cnt}/{max}", 6f, QrGreen);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast($"Joined {rName} ({cnt}/{max}) · bots following", 3.5f);
                }
                else if (result == NetJoinResult.Failed_Full)
                {
                    SetQuickRoomStatus($"Room full · {code}", 6f, QrRed);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast($"Room {code} is full", 3.5f);
                }
                else
                {
                    var (errText, errCol) = FormatQuickJoinError(code, existingOnly: true);
                    SetQuickRoomStatus(errText, 6f, errCol);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast(errText, 3.5f);
                }
            }
            else
            {
                var pnc = GorillaNetworking.PhotonNetworkController.Instance;
                if (pnc == null)
                {
                    SetQuickRoomStatus("Offline", 5f, QrRed);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast("PhotonNetworkController unavailable", 3f);
                    quickRoomJoinRoutine = null;
                    yield break;
                }
                bool cbDone = false;
                NetJoinResult cbResult = NetJoinResult.Failed_Other;
                try
                {
                    pnc.AttemptToJoinSpecificRoomWithCallback(code, GorillaNetworking.JoinType.Solo, res =>
                    {
                        cbResult = res;
                        cbDone = true;
                    });
                }
                catch
                {
                    SetQuickRoomStatus("Join failed", 5f, QrRed);
                    quickRoomJoinRoutine = null;
                    yield break;
                }

                float joinDeadline = Time.realtimeSinceStartup + 12.0f;
                while (Time.realtimeSinceStartup < joinDeadline && !cbDone)
                    yield return new WaitForSeconds(0.10f);

                if (!cbDone)
                {
                    var (errText, errCol) = FormatQuickJoinError(code, existingOnly: false);
                    SetQuickRoomStatus(errText, 6f, errCol);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast(errText, 3.5f);
                }
                else if (cbResult == NetJoinResult.Success || cbResult == NetJoinResult.AlreadyInRoom)
                {
                    SummonBotsAfterQuickJoin();
                    string rName = PhotonNetwork.CurrentRoom?.Name ?? NetworkSystem.Instance?.RoomName ?? code;
                    int cnt = PhotonNetwork.CurrentRoom?.PlayerCount ?? (NetworkSystem.Instance?.RoomPlayerCount ?? 1);
                    int max = PhotonNetwork.CurrentRoom?.MaxPlayers ?? 10;
                    SetQuickRoomStatus($"Joined {rName} · {cnt}/{max}", 6f, QrGreen);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast($"Joined {rName} ({cnt}/{max}) · bots following", 3.5f);
                }
                else if (cbResult == NetJoinResult.FallbackCreated)
                {
                    SummonBotsAfterQuickJoin();
                    string rName = PhotonNetwork.CurrentRoom?.Name ?? NetworkSystem.Instance?.RoomName ?? code;
                    int max = PhotonNetwork.CurrentRoom?.MaxPlayers ?? 10;
                    Color acc = config != null ? config.GetAccentColor() : QrBrandFallback;
                    acc.a = 1f;
                    SetQuickRoomStatus($"Created {rName} · 1/{max}", 6f, acc);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast($"Created {rName} · bots following", 3.5f);
                }
                else if (cbResult == NetJoinResult.Failed_Full)
                {
                    SetQuickRoomStatus($"Room full · {code}", 6f, QrRed);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast($"Room {code} is full", 3.5f);
                }
                else
                {
                    var (errText, errCol) = FormatQuickJoinError(code, existingOnly: false);
                    SetQuickRoomStatus(errText, 6f, errCol);
                    BananaLegsWalkSim.ActiveConsole?.ShowToast(errText, 3.5f);
                }
            }
            quickRoomJoinRoutine = null;
        }

        private void DrawQuickRoomJoinHudOnGui()
        {
            if (!QuickRoomJoinHudEnabled)
            {
                IsQuickRoomJoinTyping = false;
                return;
            }
            EnsureQuickRoomResources();

            const string ctrlName = "BananaQuickRoomCodeField";
            Event ev = Event.current;
            Vector2 mousePos = ev != null ? ev.mousePosition : new Vector2(-999f, -999f);

            Color accent = config != null ? config.GetAccentColor() : QrBrandFallback;
            accent.a = 1f;
            Color accentHover = Color.Lerp(accent, Color.white, 0.12f);
            accentHover.a = 1f;

            bool inRoom = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null;
            string roomName = inRoom ? PhotonNetwork.CurrentRoom.Name : null;
            bool isBusy = quickRoomJoinRoutine != null;
            bool hasLiveStatus = Time.realtimeSinceStartup < quickRoomJoinStatusUntil && !string.IsNullOrEmpty(quickRoomJoinStatus);

            Color dotColor = QrTextMuted;
            if (isBusy)
                dotColor = QrAmber;
            else if (hasLiveStatus && quickRoomJoinHasCustomColor)
                dotColor = quickRoomJoinStatusColor;
            else if (inRoom)
                dotColor = QrGreen;

            string botRatio = $"{EngineJoinedCount}/{BotCount}";

            if (quickRoomJoinCollapsed)
            {
                string pillLabel = !string.IsNullOrEmpty(roomName) ? roomName : "Room joiner";
                float labelW = Mathf.Ceil(sQrPillNameStyle.CalcSize(new GUIContent(pillLabel)).x);
                float metaW = Mathf.Ceil(sQrPillMetaStyle.CalcSize(new GUIContent(botRatio)).x);
                float rawW = 12f + 6f + 8f + labelW + 10f + metaW + 10f + 10f + 12f;
                float pillW = Mathf.Clamp(Mathf.Ceil(rawW / 4f) * 4f, 136f, 240f);
                Rect pill = new Rect(Screen.width - pillW - 12f, 12f, pillW, 32f);
                bool pillHover = pill.Contains(mousePos);

                DrawQrRoundedFill(pill, 8, pillHover ? QrRaisedBg : QrPanelBg);
                DrawQrRoundedBorder(pill, 8, pillHover ? QrHairlineHover : QrHairline);
                DrawQrDot(new Rect(pill.x + 12f, pill.y + 13f, 6f, 6f), dotColor);

                float nameW = Mathf.Max(40f, pillW - 12f - 14f - metaW - 36f);
                GUI.Label(new Rect(pill.x + 26f, pill.y, nameW, 32f), pillLabel, sQrPillNameStyle);
                GUI.Label(new Rect(pill.xMax - 32f - metaW, pill.y, metaW, 32f), botRatio, sQrPillMetaStyle);

                // Geometric '+' expand glyph
                float px = pill.xMax - 20f;
                float py = pill.y + 16f;
                Color plusCol = pillHover ? QrTextPrimary : QrTextMuted;
                DrawRectSolid(new Rect(px - 3.5f, py - 0.75f, 7f, 1.5f), plusCol);
                DrawRectSolid(new Rect(px - 0.75f, py - 3.5f, 1.5f, 7f), plusCol);

                if (GUI.Button(pill, sQrEmptyContent, GUIStyle.none))
                    quickRoomJoinCollapsed = false;

                IsQuickRoomJoinTyping = false;
                return;
            }

            const float w = 280f;
            const float h = 116f;
            const float pad = 12f;
            Rect panel = new Rect(Screen.width - w - 12f, 12f, w, h);

            if (ev != null && ev.type == EventType.MouseDown && !panel.Contains(ev.mousePosition))
            {
                if (GUI.GetNameOfFocusedControl() == ctrlName)
                    GUI.FocusControl(null);
            }
            if (ev != null && ev.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == ctrlName)
            {
                if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)
                {
                    JoinRoomAndFollowBots(QuickRoomJoinInput);
                    GUI.FocusControl(null);
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.Escape)
                {
                    GUI.FocusControl(null);
                    ev.Use();
                }
            }

            // Panel shell: neutral graphite, 1px hairline, subtle top inset highlight
            DrawQrRoundedFill(panel, 12, QrPanelBg);
            DrawQrRoundedBorder(panel, 12, QrHairline);
            DrawRectSolid(new Rect(panel.x + 12f, panel.y + 1f, w - 24f, 1f), QrTopHighlight);

            // Row 1: status dot, title, right-aligned telemetry/status, collapse glyph
            float row1Y = panel.y + pad;
            DrawQrDot(new Rect(panel.x + pad, row1Y + 7f, 6f, 6f), dotColor);
            GUI.Label(new Rect(panel.x + 24f, row1Y, 84f, 20f), "Room joiner", sQrTitleStyle);

            string metaText;
            Color metaCol = QrTextSecondary;
            if (hasLiveStatus)
            {
                metaText = quickRoomJoinStatus;
                metaCol = quickRoomJoinHasCustomColor ? quickRoomJoinStatusColor : QrTextSecondary;
            }
            else if (inRoom)
            {
                metaText = $"{roomName} · {botRatio}";
                metaCol = QrTextSecondary;
            }
            else
            {
                metaText = $"No room · {botRatio}";
                metaCol = QrTextMuted;
            }
            sQrMetaStyle.normal.textColor = metaCol;
            GUI.Label(new Rect(panel.x + 108f, row1Y, 132f, 20f), metaText, sQrMetaStyle);

            Rect collapseRect = new Rect(panel.xMax - pad - 20f, row1Y, 20f, 20f);
            bool collapseHover = collapseRect.Contains(mousePos);
            if (collapseHover)
                DrawQrRoundedFill(collapseRect, 6, QrActiveBg);
            DrawRectSolid(new Rect(collapseRect.x + 6f, collapseRect.y + 9.25f, 8f, 1.5f), collapseHover ? QrTextPrimary : QrTextMuted);
            if (GUI.Button(collapseRect, sQrEmptyContent, GUIStyle.none))
            {
                quickRoomJoinCollapsed = true;
                GUI.FocusControl(null);
                IsQuickRoomJoinTyping = false;
                return;
            }

            // Row 2: room code input well with focus ring + return keycap + primary Join button
            float row2Y = panel.y + 40f;
            Rect inputRect = new Rect(panel.x + pad, row2Y, 184f, 32f);
            bool inputFocused = GUI.GetNameOfFocusedControl() == ctrlName;
            bool inputHover = inputRect.Contains(mousePos);
            Color inputBorder = inputFocused
                ? new Color(accent.r, accent.g, accent.b, 0.75f)
                : (inputHover ? QrHairlineHover : QrHairline);

            DrawQrRoundedFill(inputRect, 8, QrRecessedBg);
            DrawQrRoundedBorder(inputRect, 8, inputBorder);

            Color prevCursor = GUI.skin.settings.cursorColor;
            GUI.skin.settings.cursorColor = QrTextPrimary;
            GUI.SetNextControlName(ctrlName);
            Rect fieldRect = new Rect(inputRect.x + 10f, inputRect.y + 2f, inputRect.width - 44f, inputRect.height - 4f);
            string edited = GUI.TextField(fieldRect, QuickRoomJoinInput ?? "", 16, sQrFieldStyle);
            GUI.skin.settings.cursorColor = prevCursor;
            QuickRoomJoinInput = SanitizeQuickRoomCode(edited);

            if (string.IsNullOrEmpty(QuickRoomJoinInput) && !inputFocused)
                GUI.Label(fieldRect, "Room code", sQrPlaceholderStyle);

            Rect keycapRect = new Rect(inputRect.xMax - 28f, inputRect.y + 7f, 22f, 18f);
            DrawQrRoundedFill(keycapRect, 4, QrRaisedBg);
            DrawQrRoundedBorder(keycapRect, 4, QrHairline);
            GUI.Label(keycapRect, "↵", sQrKeycapStyle);

            Rect joinRect = new Rect(inputRect.xMax + 8f, row2Y, 64f, 32f);
            bool joinHover = joinRect.Contains(mousePos);
            Color joinFill = joinHover ? accentHover : accent;
            DrawQrRoundedFill(joinRect, 8, joinFill);
            sQrBtnStyle.normal.textColor = GetContrastTextColor(joinFill);
            GUI.Label(joinRect, "Join", sQrBtnStyle);
            if (GUI.Button(joinRect, sQrEmptyContent, GUIStyle.none))
            {
                JoinRoomAndFollowBots(QuickRoomJoinInput);
                GUI.FocusControl(null);
            }

            // Row 3: segmented mode switch (Existing | Create) + quiet Leave button
            float row3Y = panel.y + 80f;
            Rect segRect = new Rect(panel.x + pad, row3Y, 172f, 24f);
            DrawQrRoundedFill(segRect, 8, QrRecessedBg);
            DrawQrRoundedBorder(segRect, 8, QrHairline);

            Rect segExistRect = new Rect(segRect.x + 2f, segRect.y + 2f, 84f, 20f);
            Rect segCreateRect = new Rect(segExistRect.xMax, segRect.y + 2f, 84f, 20f);
            bool existHover = segExistRect.Contains(mousePos);
            bool createHover = segCreateRect.Contains(mousePos);

            if (QuickRoomJoinExistingOnly)
            {
                DrawQrRoundedFill(segExistRect, 6, QrActiveBg);
                DrawQrRoundedBorder(segExistRect, 6, QrHairlineActive);
                if (createHover) DrawQrRoundedFill(segCreateRect, 6, QrRaisedBg);
            }
            else
            {
                if (existHover) DrawQrRoundedFill(segExistRect, 6, QrRaisedBg);
                DrawQrRoundedFill(segCreateRect, 6, QrActiveBg);
                DrawQrRoundedBorder(segCreateRect, 6, QrHairlineActive);
            }

            sQrSegStyle.normal.textColor = QuickRoomJoinExistingOnly
                ? QrTextPrimary
                : (existHover ? QrTextSecondary : QrTextMuted);
            GUI.Label(segExistRect, "Existing", sQrSegStyle);
            if (GUI.Button(segExistRect, sQrEmptyContent, GUIStyle.none) && !QuickRoomJoinExistingOnly)
            {
                QuickRoomJoinExistingOnly = true;
                if (config != null) config.QuickRoomJoinExistingOnly = true;
                YellowBotPlugin.MarkConfigDirty();
                SetQuickRoomStatus("Existing lobbies only", 2.5f, QrTextSecondary);
            }

            sQrSegStyle.normal.textColor = !QuickRoomJoinExistingOnly
                ? QrTextPrimary
                : (createHover ? QrTextSecondary : QrTextMuted);
            GUI.Label(segCreateRect, "Create", sQrSegStyle);
            if (GUI.Button(segCreateRect, sQrEmptyContent, GUIStyle.none) && QuickRoomJoinExistingOnly)
            {
                QuickRoomJoinExistingOnly = false;
                if (config != null) config.QuickRoomJoinExistingOnly = false;
                YellowBotPlugin.MarkConfigDirty();
                SetQuickRoomStatus("Join or create room", 2.5f, QrTextSecondary);
            }

            Rect leaveRect = new Rect(segRect.xMax + 8f, row3Y, 76f, 24f);
            bool leaveHover = leaveRect.Contains(mousePos);
            DrawQrRoundedFill(leaveRect, 8, leaveHover ? QrLeaveHoverBg : QrRaisedBg);
            DrawQrRoundedBorder(leaveRect, 8, leaveHover ? QrLeaveHoverBorder : QrHairline);
            sQrSegStyle.normal.textColor = leaveHover ? QrLeaveHoverText : (inRoom ? QrTextSecondary : QrTextMuted);
            GUI.Label(leaveRect, "Leave", sQrSegStyle);
            if (GUI.Button(leaveRect, sQrEmptyContent, GUIStyle.none))
            {
                LeaveRoomFromQuickHud();
                GUI.FocusControl(null);
            }

            IsQuickRoomJoinTyping = GUI.GetNameOfFocusedControl() == ctrlName;
        }

        private void DrawVisualModsOnGui()
        {
            EnsureGuiStyles();
            float now = Time.realtimeSinceStartup;
            Color rainbow = Color.HSVToRGB((now * 0.25f) % 1f, 0.72f, 1f);
            Camera cam = GetActiveEspCamera();

            if (VisualWatermarkEnabled)
                DrawWatermarkPill();

            if (VisualArrayListEnabled)
                DrawArrayListHud(now);

            if (VisualCornerBoxEspEnabled && cam != null)
                DrawCornerBoxes(cam);

            if (VisualCrosshairMode > 0)
                DrawCrosshair(VisualCrosshairMode);

            if (VisualTargetHudEnabled && cam != null)
                DrawTargetHud(cam);

            if (VisualMiniRadarEnabled)
                DrawMiniRadar();
        }

        private void DrawWatermarkPill()
        {
            int fps = Mathf.Clamp(Mathf.RoundToInt(1f / Mathf.Max(0.001f, Time.smoothDeltaTime)), 0, 999);
            int ping = PhotonNetwork.InRoom ? PhotonNetwork.GetPing() : 0;
            string room = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.Name : "Menu";
            int pCount = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.PlayerCount : 0;
            string txt = $"<color=#FFD733><b>Banana Botter</b></color> <color=#6D6487>|</color> {fps}fps  <color=#B8B0CC>{ping}ms</color>  <color=#6D6487>|</color>  {room} ({pCount})";
            Vector2 sz = sHudSmallStyle.CalcSize(new GUIContent(txt));
            Rect r = new Rect(14f, 14f, Mathf.Max(210f, sz.x + 28f), 28f);
            DrawRectSolid(r, HudBg);
            DrawRectBorder(r, 1.2f, HudBorder);
            DrawRectSolid(new Rect(r.x, r.y, 3f, r.height), HudAccent);
            DrawRectSolid(new Rect(r.x + 10f, r.y + 11f, 6f, 6f), new Color(0.33f, 1f, 0.56f, 1f));
            GUI.Label(new Rect(r.x + 22f, r.y + 4f, r.width - 28f, 20f), txt, sHudSmallStyle);
        }

        private void DrawArrayListHud(float now)
        {
            var rawItems = new List<string>(40);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddMod(string m)
            {
                if (string.IsNullOrWhiteSpace(m)) return;
                string txt = VisualArrayListLowercase ? m.Trim().ToLowerInvariant() : m.Trim();
                if (seen.Add(txt)) rawItems.Add(txt);
            }

            // Visuals & ESP
            AddMod("advanced arraylist");
            if (MinecraftNametagsEnabled) AddMod("custom nametags");
            if (VisualWatermarkEnabled) AddMod("watermark pill");
            if (VisualChamsEnabled) AddMod("player chams");
            if (VisualCornerBoxEspEnabled) AddMod("2d corner box esp");
            if (BoxEspEnabled) AddMod("3d bounding box esp");
            if (SkeletonEspEnabled) AddMod("skeleton esp");
            if (WireframeEspEnabled) AddMod("wireframe esp");
            if (TracersEspEnabled) AddMod("hand tracers");
            if (VisualHandTrailsEnabled) AddMod("hand trails");
            if (GamesenseRingsEnabled) AddMod("hand-tap rings");
            if (GhostReactorEspEnabled) AddMod("ghost reactor esp");
            if (VisualTargetHudEnabled) AddMod("target info hud");
            if (VisualMiniRadarEnabled) AddMod("mini 2d radar");
            if (RoomSummaryHudEnabled) AddMod("room summary hud");
            if (OverheadModSymbolsEnabled) AddMod("overhead mod symbols");
            if (OfficialGtBadgesEnabled) AddMod("official gt badges");
            if (VisualPcFovEnabled) AddMod($"pc custom fov ({Mathf.RoundToInt(VisualPcFov)})");
            if (VisualThirdPersonCamEnabled) AddMod("3rd person orbit cam");
            if (VisualCrosshairMode > 0) AddMod("custom crosshair");
            if (VisualNoFog) AddMod("disable fog");
            if (VisualFullbright) AddMod("fullbright");
            if (VisualFootstepParticles) AddMod("footstep sparkles");
            if (VisualWorldTheme != 0)
                AddMod(VisualWorldThemeLabels[Mathf.Clamp(VisualWorldTheme, 0, VisualWorldThemeLabels.Length - 1)]);

            // Legs, WalkSim & Active Bot Mode
            if (BananaLegsWalkSim.BotLegsWalkSimEnabled) AddMod("bot legs walksim");
            else if (BananaLegsWalkSim.NetworkedWalkSimEnabled) AddMod("networked walksim");
            if (BananaLegsWalkSim.LegsNotArmsEnabled) AddMod("legs not arms");
            if (BananaLegsWalkSim.IsFirstPerson) AddMod("1st person cam");
            if (Mode > 0 && Mode < ModeLabels.Length && !CopyMovement && !FreezeBots)
                AddMod(ModeLabels[Mode]);

            // Bot Controls, Tag, Grab, Profile & Console
            if (CopyMovement) AddMod("copy movement");
            if (FreezeBots) AddMod("freeze bots");
            if (GrabBots) AddMod("grab bots");
            if (AllowOthersGrab) AddMod("others can grab");
            if (ThrowPhysics) AddMod("throw physics");
            if (GravityEnabled) AddMod("gravity");
            if (LocalPlayerEmote) AddMod("full-body emote");
            if (TagAll) AddMod("tag all");
            if (TagAura) AddMod("tag aura");
            if (TagTarget) AddMod("tag target");
            if (FlickTag) AddMod("flick tag");
            if (AutoInfectBots) AddMod("auto infect bots");
            if (TagNeverMe) AddMod("tag never me");
            if (CleanVanillaPropsGuard) AddMod("clean vanilla guard");
            if (AllModsShowcaseOn) AddMod("all mods showcase");
            if (CustomFpsEnabled) AddMod("custom fps");
            if (CustomPingEnabled) AddMod("custom ping");
            if (SpazStatsEnabled) AddMod("spaz stats");
            if (LocalRapidSnowball) AddMod("local rapid snowball");
            if (LocalAutoSplash) AddMod("local auto splash");
            var bc = BananaConsole.Instance;
            if (bc != null)
            {
                if (bc.MenuUserTracers) AddMod("console tracers");
                if (bc.MenuUserNametags) AddMod("console nametags");
            }

            if (rawItems.Count == 0) return;

            sHudArrayStyle.alignment = VisualArrayListRightSide ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;

            // Measure exact rendered pixel width and sort strictly descending (razor-sharp staircase taper)
            var measured = new List<KeyValuePair<string, float>>(rawItems.Count);
            for (int i = 0; i < rawItems.Count; i++)
            {
                string label = rawItems[i];
                float textW = sHudArrayStyle.CalcSize(new GUIContent(label)).x;
                measured.Add(new KeyValuePair<string, float>(label, textW));
            }
            measured.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
            });

            // Live-match active MenuTheme colors with harmonious flowing vertical gradient
            Color accentA = config != null ? config.GetAccentColor() : HudAccent;
            Color.RGBToHSV(accentA, out float h, out float s, out float v);
            Color accentB;
            if (s < 0.12f && config != null)
            {
                Color outline = config.GetWindowOutlineColor();
                accentB = Color.Lerp(accentA, outline.maxColorComponent > 0.05f ? outline : new Color(0.55f, 0.65f, 0.85f, 1f), 0.55f);
            }
            else
            {
                accentB = Color.HSVToRGB((h + 0.14f) % 1f, Mathf.Clamp(s * 0.95f, 0.35f, 1f), Mathf.Clamp(v * 1.05f, 0.55f, 1f));
            }
            accentA.a = 1f;
            accentB.a = 1f;

            Color rawBg = config != null ? config.GetRecessedBgColor() : new Color(0.08f, 0.08f, 0.10f, 0.80f);
            Color rowBg = new Color(rawBg.r * 0.68f, rawBg.g * 0.68f, rawBg.b * 0.72f, 0.82f);

            Color rawText = config != null ? config.GetPrimaryTextColor() : Color.white;
            Color textCol = Color.Lerp(rawText, new Color(0.84f, 0.84f, 0.88f, 1f), 0.25f);
            textCol.a = 1f;
            sHudArrayStyle.normal.textColor = textCol;

            const float rowH = 22f;
            const float rowPitch = 24f;
            const float barW = 4f;
            const float marginX = 12f;
            float y = VisualArrayListRightSide
                ? (QuickRoomJoinHudEnabled ? (quickRoomJoinCollapsed ? 44f : 102f) : 12f)
                : (VisualWatermarkEnabled ? 48f : 12f);

            for (int i = 0; i < measured.Count; i++)
            {
                string label = measured[i].Key;
                float textW = measured[i].Value;
                float boxW = textW + 14f;

                float wave = 0.5f + 0.5f * Mathf.Sin(now * 1.6f - i * 0.38f);
                Color barCol = Color.Lerp(accentA, accentB, wave);
                barCol.a = 1f;

                if (VisualArrayListRightSide)
                {
                    float barX = Screen.width - marginX - barW;
                    float boxX = barX - boxW;
                    DrawRectSolid(new Rect(boxX, y, boxW, rowH), rowBg);
                    DrawRectSolid(new Rect(barX, y, barW, rowH), barCol);
                    GUI.Label(new Rect(boxX + 6f, y, textW + 2f, rowH), label, sHudArrayStyle);
                }
                else
                {
                    float barX = marginX;
                    float boxX = barX + barW;
                    DrawRectSolid(new Rect(barX, y, barW, rowH), barCol);
                    DrawRectSolid(new Rect(boxX, y, boxW, rowH), rowBg);
                    GUI.Label(new Rect(boxX + 6f, y, textW + 2f, rowH), label, sHudArrayStyle);
                }

                y += rowPitch;
            }
        }

        private void DrawCornerBoxes(Camera cam)
        {
            UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
            for (int i = 0; i < objs.Length; i++)
            {
                var rig = objs[i] as VRRig;
                if (rig == null || !rig.gameObject.activeInHierarchy || rig.isLocal || IsOwnLegBotRig(rig)) continue;
                float sc = Mathf.Clamp(rig.scaleFactor, 0.25f, 4f);
                Vector3 headW = (rig.headMesh != null ? rig.headMesh.transform.position : rig.transform.position) + Vector3.up * (0.28f * sc);
                Vector3 footW = rig.transform.position - Vector3.up * (0.58f * sc);
                Vector3 sTop = cam.WorldToScreenPoint(headW);
                Vector3 sBot = cam.WorldToScreenPoint(footW);
                if (sTop.z <= 0.1f || sBot.z <= 0.1f) continue;

                float topY = Screen.height - sTop.y;
                float botY = Screen.height - sBot.y;
                float h = Mathf.Abs(botY - topY);
                if (h < 10f || h > Screen.height * 1.4f) continue;
                float w = h * 0.56f;
                float x = sTop.x - w * 0.5f;
                float y = Mathf.Min(topY, botY);
                float cLen = Mathf.Max(5f, w * 0.26f);
                Color col = GetRigEspColor(rig);

                // 4 L-shaped corners
                DrawRectSolid(new Rect(x, y, cLen, 2f), col);
                DrawRectSolid(new Rect(x, y, 2f, cLen), col);
                DrawRectSolid(new Rect(x + w - cLen, y, cLen, 2f), col);
                DrawRectSolid(new Rect(x + w - 2f, y, 2f, cLen), col);
                DrawRectSolid(new Rect(x, y + h - 2f, cLen, 2f), col);
                DrawRectSolid(new Rect(x, y + h - cLen, 2f, cLen), col);
                DrawRectSolid(new Rect(x + w - cLen, y + h - 2f, cLen, 2f), col);
                DrawRectSolid(new Rect(x + w - 2f, y + h - cLen, 2f, cLen), col);
            }
        }

        private void DrawCrosshair(int mode)
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            if (mode == 1)
            {
                DrawRectSolid(new Rect(cx - 2.5f, cy - 2.5f, 5f, 5f), new Color(0f, 0f, 0f, 0.85f));
                DrawRectSolid(new Rect(cx - 1.5f, cy - 1.5f, 3f, 3f), HudAccent);
            }
            else if (mode == 2)
            {
                DrawRectSolid(new Rect(cx - 8f, cy - 1f, 5f, 2f), HudAccent);
                DrawRectSolid(new Rect(cx + 3f, cy - 1f, 5f, 2f), HudAccent);
                DrawRectSolid(new Rect(cx - 1f, cy - 8f, 2f, 5f), HudAccent);
                DrawRectSolid(new Rect(cx - 1f, cy + 3f, 2f, 5f), HudAccent);
            }
            else if (mode == 3)
            {
                float spread = BananaLegsWalkSim.CurrentHorizSpeedNorm > 0.2f ? 10f : 6f;
                DrawRectBorder(new Rect(cx - spread, cy - spread, spread * 2f, spread * 2f), 1.5f, HudAccent);
                DrawRectSolid(new Rect(cx - 1.5f, cy - 1.5f, 3f, 3f), Color.white);
            }
        }

        private void DrawTargetHud(Camera cam)
        {
            VRRig best = null;
            float bestScore = float.MaxValue;
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
            for (int i = 0; i < objs.Length; i++)
            {
                var r = objs[i] as VRRig;
                if (r == null || !r.gameObject.activeInHierarchy || r.isLocal || IsOwnLegBotRig(r)) continue;
                Vector3 hp = r.headMesh != null ? r.headMesh.transform.position : r.transform.position;
                float dist = Vector3.Distance(cam.transform.position, hp);
                if (dist > 30f) continue;
                Vector3 sp = cam.WorldToScreenPoint(hp);
                if (sp.z <= 0.1f) continue;
                float scDist = Vector2.Distance(center, new Vector2(sp.x, Screen.height - sp.y));
                float score = scDist + dist * 4f;
                if (score < bestScore) { bestScore = score; best = r; }
            }
            if (best == null) return;

            NetPlayer creator = (sRigCreatorField?.GetValue(best) as NetPlayer) ?? best.Creator;
            int actorNr = creator != null ? creator.ActorNumber : -1;
            Player pp = (actorNr > 0 && PhotonNetwork.CurrentRoom != null) ? PhotonNetwork.CurrentRoom.GetPlayer(actorNr) : null;
            string name = SanitizeRichText(pp?.NickName ?? creator?.NickName ?? "Player");
            GetRigFpsAndPing(best, out int fps, out int ping);
            Vector3 hpBest = best.headMesh != null ? best.headMesh.transform.position : best.transform.position;
            int distM = Mathf.RoundToInt(Vector3.Distance(cam.transform.position, hpBest));
            bool tagged = IsRigTaggedMaterial(best);
            string status = tagged ? "<color=#FF5555>TAGGED</color>" : "<color=#55FF88>SAFE</color>";

            Rect card = new Rect(Screen.width * 0.5f - 125f, Screen.height - 118f, 250f, 64f);
            DrawRectSolid(card, HudBg);
            DrawRectBorder(card, 1.3f, HudBorder);
            DrawRectSolid(new Rect(card.x, card.y, 3f, card.height), tagged ? new Color(1f, 0.28f, 0.28f) : HudAccent);
            DrawRectSolid(new Rect(card.x + 12f, card.y + 12f, 38f, 38f), best.playerColor.maxColorComponent > 0.05f ? best.playerColor : HudAccent);
            DrawRectBorder(new Rect(card.x + 12f, card.y + 12f, 38f, 38f), 1f, new Color(1f, 1f, 1f, 0.35f));
            GUI.Label(new Rect(card.x + 60f, card.y + 9f, 180f, 20f), $"{name}  {status}", sHudTitleStyle);
            GUI.Label(new Rect(card.x + 60f, card.y + 29f, 180f, 20f), $"{distM}m  ·  <color=#55FF88>{fps}fps</color>  ·  {ping}ms", sHudSmallStyle);
        }

        private void DrawMiniRadar()
        {
            VRRig local = VRRig.LocalRig;
            if (local == null) return;
            const float sz = 144f;
            const float range = 22f;
            Rect r = new Rect(14f, Screen.height - sz - 14f, sz, sz);
            Vector2 ctr = new Vector2(r.x + sz * 0.5f, r.y + sz * 0.5f);

            DrawRectSolid(r, HudBg);
            DrawRectBorder(r, 1.3f, HudBorder);
            DrawRectSolid(new Rect(ctr.x - 1f, r.y + 6f, 2f, sz - 12f), new Color(1f, 1f, 1f, 0.08f));
            DrawRectSolid(new Rect(r.x + 6f, ctr.y - 1f, sz - 12f, 2f), new Color(1f, 1f, 1f, 0.08f));
            DrawRectSolid(new Rect(ctr.x - 3f, ctr.y - 3f, 6f, 6f), HudAccent);

            Vector3 fwd = BananaLegsWalkSim.GetWalkSimForward(local);
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 origin = local.transform.position;

            UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
            for (int i = 0; i < objs.Length; i++)
            {
                var rig = objs[i] as VRRig;
                if (rig == null || !rig.gameObject.activeInHierarchy || rig.isLocal || IsOwnLegBotRig(rig)) continue;
                Vector3 d = rig.transform.position - origin;
                float dx = Vector3.Dot(d, right) / range;
                float dz = Vector3.Dot(d, fwd) / range;
                float mag = Mathf.Sqrt(dx * dx + dz * dz);
                if (mag > 0.92f) { dx /= mag / 0.92f; dz /= mag / 0.92f; }
                float px = ctr.x + dx * (sz * 0.46f);
                float py = ctr.y - dz * (sz * 0.46f);
                Color bc = IsRigTaggedMaterial(rig) ? new Color(1f, 0.28f, 0.28f, 1f) : (rig.playerColor.maxColorComponent > 0.08f ? rig.playerColor : Color.white);
                DrawRectSolid(new Rect(px - 3f, py - 3f, 6f, 6f), bc);
            }
        }
    }
}
