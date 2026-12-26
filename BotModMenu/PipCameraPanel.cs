using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace YellowBotMenu
{
    /// <summary>
    /// Toggleable mini Picture-in-Picture (PiP) camera docked beside YellowBotMenu
    /// in both VR WorldSpace and PC ScreenSpaceOverlay. Renders at 30 Hz manually to preserve VR framerate.
    /// </summary>
    public sealed class PipCameraPanel : IDisposable
    {
        public static readonly string[] ModeLabels =
        {
            "Off", "Target Player POV", "Lead Bot (#0) POV", "Aerial Orbit Cam"
        };

        private const int TexW = 320;
        private const int TexH = 200;
        private const float PanelW = 320f;
        private const float PanelH = 232f;
        private const float RenderInterval = 1f / 30f;

        private readonly MenuConfig config;
        private readonly BotBridgeClient bridge;
        private readonly Font uiFont;

        private GameObject camObj;
        private Camera pipCam;
        private RenderTexture rt;
        private RenderTexture discordRt;
        private float nextDiscordSyncAt = 4f;
        private volatile bool discordUploadInFlight;
        private static readonly System.Net.Http.HttpClient discordHttp = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        public int SelectedBotSlot = -1;
        private GameObject canvasObj;
        private Canvas canvas;
        private RectTransform canvasRect;
        private RawImage viewImg;
        private Image bgImg;
        private Image borderImg;
        private Text titleText;
        private float nextRenderAt;
        private bool currentIsWorldSpace;

        public PipCameraPanel(MenuConfig config, BotBridgeClient bridge)
        {
            this.config = config;
            this.bridge = bridge;
            uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 13);
        }

        private void EnsureCreated()
        {
            if (canvasObj != null) return;

            rt = new RenderTexture(TexW, TexH, 16, RenderTextureFormat.ARGB32)
            {
                name = "YBM_PipRT",
                filterMode = FilterMode.Bilinear
            };
            rt.Create();

            camObj = new GameObject("YellowBotMenu_PipCam");
            UnityEngine.Object.DontDestroyOnLoad(camObj);
            pipCam = camObj.AddComponent<Camera>();
            pipCam.enabled = false; // Manual 30 Hz Render
            pipCam.targetTexture = rt;
            pipCam.stereoTargetEye = StereoTargetEyeMask.None;
            pipCam.fieldOfView = 68f;
            pipCam.nearClipPlane = 0.08f;
            pipCam.farClipPlane = 180f;
            pipCam.clearFlags = CameraClearFlags.Skybox;

            canvasObj = new GameObject("YellowBotMenu_PipCanvas");
            UnityEngine.Object.DontDestroyOnLoad(canvasObj);
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 960;
            canvasRect = canvasObj.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(PanelW, PanelH);

            var bgObj = CreateUi("Bg", canvasRect, Vector2.zero, new Vector2(PanelW, PanelH));
            bgImg = bgObj.AddComponent<Image>();
            bgImg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, 16);
            bgImg.type = Image.Type.Sliced;
            bgImg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.88f);
            bgImg.raycastTarget = false;

            var bObj = CreateUi("Border", canvasRect, Vector2.zero, new Vector2(PanelW, PanelH));
            borderImg = bObj.AddComponent<Image>();
            borderImg.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            borderImg.type = Image.Type.Sliced;
            borderImg.raycastTarget = false;
            borderImg.enabled = false;

            var imgObj = CreateUi("Feed", canvasRect, new Vector2(0f, -12f), new Vector2(304f, 192f));
            viewImg = imgObj.AddComponent<RawImage>();
            viewImg.texture = rt;
            viewImg.raycastTarget = false;

            var tObj = CreateUi("Title", canvasRect, new Vector2(0f, 100f), new Vector2(PanelW - 24f, 20f));
            titleText = tObj.AddComponent<Text>();
            titleText.font = uiFont;
            titleText.fontSize = 12;
            titleText.fontStyle = FontStyle.Normal;
            titleText.alignment = TextAnchor.MiddleLeft;
            titleText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
            titleText.raycastTarget = false;
            titleText.text = "PiP Camera";
        }

        public void Tick(bool menuOpen, bool pcOverlayMode, Transform menuTransform, float menuVrScale)
        {
            int mode = config != null ? Mathf.Clamp(config.PipCameraMode, 0, ModeLabels.Length - 1) : 0;
            if (mode == 0 || !menuOpen)
            {
                if (canvasObj != null && canvasObj.activeSelf) canvasObj.SetActive(false);
                return;
            }

            EnsureCreated();
            if (!canvasObj.activeSelf) canvasObj.SetActive(true);
            if (config != null && config.IsOutlineRainbowAnimated && borderImg != null && borderImg.enabled)
                borderImg.color = config.GetWindowOutlineColor();

            // Dock beside menu panel
            if (!pcOverlayMode && menuTransform != null)
            {
                if (!currentIsWorldSpace)
                {
                    currentIsWorldSpace = true;
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.sortingOrder = 515;
                    canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                    canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                    canvasRect.pivot = new Vector2(0.5f, 0.5f);
                    canvasRect.sizeDelta = new Vector2(PanelW, PanelH);
                }
                float s = Math.Max(0.0002f, menuVrScale);
                canvasObj.transform.localScale = Vector3.one * s;
                canvasObj.transform.position = menuTransform.position + menuTransform.right * (560f * s) + menuTransform.up * (90f * s);
                canvasObj.transform.rotation = menuTransform.rotation;
            }
            else if (currentIsWorldSpace || canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                currentIsWorldSpace = false;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 960;
                canvasRect.anchorMin = new Vector2(0f, 1f);
                canvasRect.anchorMax = new Vector2(0f, 1f);
                canvasRect.pivot = new Vector2(0.5f, 0.5f);
                canvasRect.sizeDelta = new Vector2(PanelW, PanelH);
                canvasRect.anchoredPosition = new Vector2(180f, -138f);
                canvasObj.transform.rotation = Quaternion.identity;
                canvasObj.transform.localScale = Vector3.one;
            }

            if (Time.realtimeSinceStartup < nextRenderAt) return;
            nextRenderAt = Time.realtimeSinceStartup + RenderInterval;

            if (TryResolvePose(mode, out Vector3 camPos, out Vector3 lookAt, out string label))
            {
                camObj.transform.position = camPos;
                camObj.transform.LookAt(lookAt, Vector3.up);
                try { pipCam.Render(); } catch { }
                if (titleText != null) titleText.text = label;
            }
            else if (titleText != null)
            {
                titleText.text = $"{ModeLabels[mode]} (waiting)";
            }
        }

        private bool TryResolvePose(int mode, out Vector3 camPos, out Vector3 lookAt, out string label)
        {
            camPos = Vector3.zero;
            lookAt = Vector3.forward;
            label = ModeLabels[mode];

            if (mode == 1) // Target Player POV
            {
                VRRig target = FindTargetRig();
                if (target != null)
                {
                    Vector3 head = target.headMesh != null ? target.headMesh.transform.position : target.transform.position + Vector3.up * 0.45f;
                    Vector3 fwd = target.headMesh != null ? target.headMesh.transform.forward : target.transform.forward;
                    if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                    fwd.Normalize();
                    camPos = head - fwd * 1.35f + Vector3.up * 0.35f;
                    lookAt = head + fwd * 1.8f;
                    label = $"Camera · Target ({bridge.TargetLabel})";
                    return true;
                }
            }
            else if (mode == 2) // Lead Bot (#0) or Selected Bot POV
            {
                var bots = bridge.GetBotPositionsSnapshot();
                if (bots.Length > 0)
                {
                    int idx = SelectedBotSlot >= 0 ? Mathf.Clamp(SelectedBotSlot, 0, bots.Length - 1) : 0;
                    Vector3 bp = bots[idx];
                    Vector3 targetRef = GorillaTagger.Instance?.headCollider != null ? GorillaTagger.Instance.headCollider.transform.position : bp + Vector3.forward * 2f;
                    Vector3 dir = targetRef - bp;
                    dir.y = 0f;
                    if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
                    dir.Normalize();
                    camPos = bp - dir * 1.8f + Vector3.up * 0.60f;
                    lookAt = bp + dir * 1.2f + Vector3.up * 0.15f;
                    label = $"Camera · Bot #{idx}";
                    return true;
                }
            }
            else if (mode == 3) // Aerial Orbit Cam
            {
                Vector3 center = Vector3.zero;
                var bots = bridge.GetBotPositionsSnapshot();
                if (bots.Length > 0) center = bots[0];
                else if (GorillaTagger.Instance?.headCollider != null) center = GorillaTagger.Instance.headCollider.transform.position;
                float a = Time.realtimeSinceStartup * 0.45f;
                camPos = center + new Vector3(Mathf.Cos(a) * 6.5f, 4.8f, Mathf.Sin(a) * 6.5f);
                lookAt = center + Vector3.up * 0.25f;
                label = "Camera · Aerial Orbit";
                return true;
            }

            if (GorillaTagger.Instance?.headCollider != null)
            {
                var h = GorillaTagger.Instance.headCollider.transform;
                camPos = h.position - h.forward * 2.2f + Vector3.up * 0.6f;
                lookAt = h.position + h.forward * 1.5f;
                return true;
            }
            return false;
        }

        private VRRig FindTargetRig()
        {
            try
            {
                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null) return null;
                int wantActor = bridge.TargetActor;
                string wantName = bridge.TargetMode == 2 ? (bridge.TargetLabel ?? "") : "";
                for (int i = 0; i < rigs.Count; i++)
                {
                    var r = rigs[i];
                    if (r == null) continue;
                    if (wantActor > 0 && r.Creator != null && r.Creator.ActorNumber == wantActor) return r;
                    if (!string.IsNullOrEmpty(wantName) && r.Creator != null &&
                        string.Equals(r.Creator.NickName, wantName, StringComparison.OrdinalIgnoreCase))
                        return r;
                }
            }
            catch { }
            return null;
        }

        public void ApplyTheme()
        {
            int r = config != null ? config.ResolveRadius(16) : 16;
            if (bgImg != null)
            {
                bgImg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, r);
                bgImg.type = Image.Type.Sliced;
                bgImg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.88f);
            }
            if (borderImg != null)
            {
                bool showOut = config == null || config.WindowOutlineEnabled;
                borderImg.enabled = showOut;
                if (showOut)
                {
                    borderImg.sprite = MenuSprites.GetRoundBorder(r, config?.GetOutlineThicknessPx() ?? 1.6f);
                    borderImg.type = Image.Type.Sliced;
                    borderImg.color = config != null ? config.GetWindowOutlineColor() : new Color(0.56f, 0.55f, 0.60f, 0.82f);
                }
            }
            if (titleText != null)
                titleText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
        }

        private static GameObject CreateUi(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return go;
        }

        public void CaptureDiscordBotGridIfDue(bool enabled)
        {
            if (!enabled || discordUploadInFlight || bridge == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextDiscordSyncAt) return;
            nextDiscordSyncAt = now + 12f;

            var bots = bridge.GetBotInspectorList();
            if (bots == null || bots.Count == 0) return;

            int count = Math.Min(6, bots.Count);
            const int tileW = 320;
            const int tileH = 180;
            int cols = count <= 1 ? 1 : (count <= 4 ? 2 : 3);
            int rows = (count + cols - 1) / cols;
            int totalW = cols * tileW;
            int totalH = rows * tileH;

            EnsureCreated();
            if (discordRt == null)
            {
                discordRt = new RenderTexture(tileW, tileH, 16, RenderTextureFormat.ARGB32)
                {
                    name = "YBM_DiscordGridRT",
                    filterMode = FilterMode.Bilinear
                };
                discordRt.Create();
            }

            var prevTarget = pipCam.targetTexture;
            var prevActive = RenderTexture.active;
            Texture2D mosaic = null;
            byte[] pngBytes = null;
            try
            {
                pipCam.targetTexture = discordRt;
                mosaic = new Texture2D(totalW, totalH, TextureFormat.RGB24, false);
                var activeRigs = VRRigCache.ActiveRigs;

                for (int i = 0; i < count; i++)
                {
                    var b = bots[i];
                    Vector3 bp = b.Position;
                    Vector3 fwd = Vector3.forward;

                    if (activeRigs != null)
                    {
                        for (int r = 0; r < activeRigs.Count; r++)
                        {
                            var rig = activeRigs[r];
                            if (rig == null) continue;
                            bool match = (b.ActorNr > 0 && rig.Creator != null && rig.Creator.ActorNumber == b.ActorNr)
                                || (rig.transform.position - bp).sqrMagnitude < 0.25f;
                            if (!match) continue;
                            bp = rig.transform.position;
                            fwd = rig.transform.forward;
                            break;
                        }
                    }

                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                    else fwd.Normalize();

                    // 3rd-person camera 1.8m behind each bot
                    camObj.transform.position = bp - fwd * 1.8f + Vector3.up * 0.55f;
                    camObj.transform.LookAt(bp + Vector3.up * 0.25f, Vector3.up);
                    pipCam.Render();

                    int col = i % cols;
                    int row = rows - 1 - (i / cols);
                    RenderTexture.active = discordRt;
                    mosaic.ReadPixels(new Rect(0, 0, tileW, tileH), col * tileW, row * tileH, false);
                }

                mosaic.Apply(false, false);
                pngBytes = ImageConversion.EncodeToPNG(mosaic);
            }
            catch
            {
                pngBytes = null;
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (pipCam != null) pipCam.targetTexture = prevTarget;
                if (mosaic != null) UnityEngine.Object.Destroy(mosaic);
            }

            if (pngBytes == null || pngBytes.Length == 0) return;
            discordUploadInFlight = true;
            int sendCount = count;
            System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    using var req = new System.Net.Http.HttpRequestMessage(
                        System.Net.Http.HttpMethod.Post,
                        "http://127.0.0.1:17323/api/bot-snapshots");
                    req.Headers.Add("X-Bot-Count", sendCount.ToString());
                    req.Content = new System.Net.Http.ByteArrayContent(pngBytes);
                    req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                    using var resp = await discordHttp.SendAsync(req).ConfigureAwait(false);
                }
                catch { }
                finally
                {
                    discordUploadInFlight = false;
                }
            });
        }

        public void Dispose()
        {
            if (pipCam != null) pipCam.targetTexture = null;
            if (camObj != null) UnityEngine.Object.Destroy(camObj);
            if (canvasObj != null) UnityEngine.Object.Destroy(canvasObj);
            if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            if (discordRt != null) { discordRt.Release(); UnityEngine.Object.Destroy(discordRt); }
            camObj = null;
            pipCam = null;
            canvasObj = null;
            rt = null;
            discordRt = null;
        }
    }
}
