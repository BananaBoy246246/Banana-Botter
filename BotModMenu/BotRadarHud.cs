using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace YellowBotMenu
{
    /// <summary>
    /// Compact circular Wrist (VR) / Top-Right Corner (PC) Mini-Map Bot Radar HUD (#10).
    /// Displays BananaBots in bright yellow, you in green (center + heading cone), and other lobby players in cyan.
    /// </summary>
    public sealed class BotRadarHud : IDisposable
    {
        private const int MaxDots = 24;
        private const float CanvasW = 160f;
        private const float CanvasH = 182f;
        private const float DiscSize = 144f;
        private const float DiscRadius = DiscSize * 0.5f;
        private const float VrScale = 0.00072f;

        private readonly MenuConfig config;
        private readonly BotBridgeClient bridge;
        private readonly Font uiFont;

        private GameObject canvasObj;
        private Canvas canvas;
        private RectTransform canvasRect;
        private Image discBg;
        private Image outerRing;
        private Image innerRing;
        private Image crossH;
        private Image crossV;
        private Image trainZoneMarker;
        private Image selfDot;
        private Image headingTip;
        private Image targetRing;
        private Image targetDot;
        private readonly Text[] cardinalLabels = new Text[4];
        private static readonly string[] CardinalNames = { "N", "E", "S", "W" };
        private static readonly Vector2[] CardinalDirs = { new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(-1f, 0f) };
        private Text captionText;
        private readonly Image[] botDots = new Image[MaxDots];
        private readonly Image[] playerDots = new Image[MaxDots];
        private bool currentIsWorldSpace;
        private float lastCaptionUpdate = -10f;
        private float nextDotUpdateAt;

        public BotRadarHud(MenuConfig config, BotBridgeClient bridge)
        {
            this.config = config;
            this.bridge = bridge;
            uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 14);
            BuildHud();
            ApplyTheme();
            canvasObj.SetActive(false);
        }

        private void BuildHud()
        {
            canvasObj = new GameObject("YellowBotMenu_RadarHud");
            UnityEngine.Object.DontDestroyOnLoad(canvasObj);
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;
            canvasRect = canvasObj.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(CanvasW, CanvasH);

            // Disc container shifted slightly up to leave room for compact bottom caption
            var discObj = CreateUiObject("RadarDisc", canvasRect, new Vector2(0f, 11f), new Vector2(DiscSize, DiscSize));
            var discRt = discObj.GetComponent<RectTransform>();
            discBg = discObj.AddComponent<Image>();
            discBg.sprite = MenuSprites.GetRoundFill(72);
            discBg.type = Image.Type.Simple;
            discBg.raycastTarget = false;

            var innerObj = CreateUiObject("InnerRing", discRt, Vector2.zero, new Vector2(DiscSize * 0.5f, DiscSize * 0.5f));
            innerRing = innerObj.AddComponent<Image>();
            innerRing.sprite = MenuSprites.GetRoundBorder(36, 1.2f);
            innerRing.type = Image.Type.Simple;
            innerRing.raycastTarget = false;

            var hObj = CreateUiObject("CrossH", discRt, Vector2.zero, new Vector2(DiscSize - 10f, 1f));
            crossH = hObj.AddComponent<Image>();
            crossH.sprite = MenuSprites.White;
            crossH.raycastTarget = false;

            var vObj = CreateUiObject("CrossV", discRt, Vector2.zero, new Vector2(1f, DiscSize - 10f));
            crossV = vObj.AddComponent<Image>();
            crossV.sprite = MenuSprites.White;
            crossV.raycastTarget = false;

            // #53: Forest Train shrink boundary zone projection marker
            var tzObj = CreateUiObject("TrainZoneMarker", discRt, Vector2.zero, new Vector2(16f, 16f));
            trainZoneMarker = tzObj.AddComponent<Image>();
            trainZoneMarker.sprite = MenuSprites.GetRoundFill(4);
            trainZoneMarker.type = Image.Type.Sliced;
            trainZoneMarker.color = new Color(0.95f, 0.78f, 0.18f, 0.28f);
            trainZoneMarker.raycastTarget = false;
            tzObj.SetActive(false);

            var ringObj = CreateUiObject("OuterRing", discRt, Vector2.zero, new Vector2(DiscSize, DiscSize));
            outerRing = ringObj.AddComponent<Image>();
            outerRing.sprite = MenuSprites.GetRoundBorder(72, 1.0f);
            outerRing.type = Image.Type.Simple;
            outerRing.raycastTarget = false;
            outerRing.enabled = false;

            // Player dot pool (cyan) & bot dot pool (bright neon yellow)
            for (int i = 0; i < MaxDots; i++)
            {
                var pObj = CreateUiObject($"PlrDot_{i}", discRt, Vector2.zero, new Vector2(7f, 7f));
                var pImg = pObj.AddComponent<Image>();
                pImg.sprite = MenuSprites.Circle;
                pImg.color = new Color(0.22f, 0.85f, 1.0f, 0.95f);
                pImg.raycastTarget = false;
                pObj.SetActive(false);
                playerDots[i] = pImg;
            }
            for (int i = 0; i < MaxDots; i++)
            {
                var bObj = CreateUiObject($"BotDot_{i}", discRt, Vector2.zero, new Vector2(8.5f, 8.5f));
                var bImg = bObj.AddComponent<Image>();
                bImg.sprite = MenuSprites.Circle;
                bImg.color = new Color(1.0f, 0.92f, 0.15f, 1.0f);
                bImg.raycastTarget = false;
                bObj.SetActive(false);
                botDots[i] = bImg;
            }

            // Selected target highlight ring + pulsing crimson/magenta dot + rotating N/E/S/W labels
            var tRingObj = CreateUiObject("TargetRing", discRt, Vector2.zero, new Vector2(18f, 18f));
            targetRing = tRingObj.AddComponent<Image>();
            targetRing.sprite = MenuSprites.GetRoundBorder(18, 2f);
            targetRing.color = new Color(1.0f, 0.22f, 0.55f, 0.95f);
            targetRing.raycastTarget = false;
            tRingObj.SetActive(false);

            var tDotObj = CreateUiObject("TargetDot", discRt, Vector2.zero, new Vector2(9f, 9f));
            targetDot = tDotObj.AddComponent<Image>();
            targetDot.sprite = MenuSprites.Circle;
            targetDot.color = new Color(1.0f, 0.16f, 0.48f, 1.0f);
            targetDot.raycastTarget = false;
            tDotObj.SetActive(false);

            for (int c = 0; c < 4; c++)
            {
                var cObj = CreateUiObject($"Card_{CardinalNames[c]}", discRt, CardinalDirs[c] * (DiscRadius - 8f), new Vector2(14f, 14f));
                var ct = cObj.AddComponent<Text>();
                ct.font = uiFont;
                ct.fontSize = 9;
                ct.fontStyle = FontStyle.Bold;
                ct.alignment = TextAnchor.MiddleCenter;
                ct.color = c == 0 ? new Color(1.0f, 0.35f, 0.35f, 0.95f) : new Color(0.9f, 0.92f, 0.96f, 0.72f);
                ct.raycastTarget = false;
                ct.text = CardinalNames[c];
                cardinalLabels[c] = ct;
            }

            // Center green dot (you) + tiny upward heading indicator
            var selfObj = CreateUiObject("SelfDot", discRt, Vector2.zero, new Vector2(8f, 8f));
            selfDot = selfObj.AddComponent<Image>();
            selfDot.sprite = MenuSprites.Circle;
            selfDot.color = new Color(0.24f, 0.91f, 0.48f, 1.0f);
            selfDot.raycastTarget = false;

            var tipObj = CreateUiObject("HeadingTip", discRt, new Vector2(0f, 7f), new Vector2(3f, 8f));
            headingTip = tipObj.AddComponent<Image>();
            headingTip.sprite = MenuSprites.White;
            headingTip.color = new Color(0.24f, 0.91f, 0.48f, 0.95f);
            headingTip.raycastTarget = false;

            // Caption label
            var capObj = CreateUiObject("Caption", canvasRect, new Vector2(0f, -CanvasH * 0.5f + 13f), new Vector2(CanvasW + 12f, 20f));
            captionText = capObj.AddComponent<Text>();
            captionText.font = uiFont;
            captionText.fontSize = 11;
            captionText.fontStyle = FontStyle.Normal;
            captionText.alignment = TextAnchor.MiddleCenter;
            captionText.horizontalOverflow = HorizontalWrapMode.Overflow;
            captionText.verticalOverflow = VerticalWrapMode.Overflow;
            captionText.raycastTarget = false;
            captionText.text = "Radar 25m";

            ApplyCornerPlacement();
        }

        public void ApplyTheme()
        {
            Color wf = config != null ? config.GetWindowFillColor() : new Color(0.140f, 0.122f, 0.198f, 0.88f);
            bool isLight = config != null && config.IsLightTheme;
            Color tickCol = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.10f) : new Color(0.95f, 0.94f, 0.97f, 0.08f);
            if (discBg != null) discBg.color = new Color(wf.r, wf.g, wf.b, 0.88f);
            if (outerRing != null)
            {
                bool showOut = config == null || config.WindowOutlineEnabled;
                outerRing.enabled = showOut;
                if (showOut)
                    outerRing.color = config != null ? config.GetWindowOutlineColor() : new Color(0.56f, 0.55f, 0.60f, 0.82f);
            }
            if (innerRing != null) innerRing.color = tickCol;
            if (crossH != null) crossH.color = tickCol;
            if (crossV != null) crossV.color = tickCol;
            if (captionText != null) captionText.color = config != null ? config.GetSecondaryTextColor() : new Color(0.76f, 0.74f, 0.83f, 1f);
            for (int c = 0; c < cardinalLabels.Length; c++)
            {
                if (cardinalLabels[c] == null) continue;
                cardinalLabels[c].color = c == 0
                    ? new Color(0.90f, 0.36f, 0.36f, 0.92f)
                    : (config != null ? config.GetMutedTextColor() : new Color(0.65f, 0.63f, 0.72f, 0.82f));
            }
        }

        public void Tick(bool pcOverlayMode)
        {
            if (canvasObj == null || bridge == null) return;
            if (!bridge.RadarEnabled)
            {
                if (canvasObj.activeSelf) canvasObj.SetActive(false);
                return;
            }
            if (!canvasObj.activeSelf) canvasObj.SetActive(true);

            Transform head = (GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null)
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);
            Transform leftHand = GorillaTagger.Instance != null ? GorillaTagger.Instance.leftHandTransform : null;

            bool vrActive = false;
            try
            {
                vrActive = InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid ||
                           (ControllerInputPoller.instance != null && ControllerInputPoller.instance.leftControllerDevice.isValid);
            }
            catch { }
            bool useWristVr = vrActive && !pcOverlayMode && head != null && leftHand != null;
            if (useWristVr)
            {
                float pScale = BotBridgeClient.GetLocalPlayerScale();
                if (!currentIsWorldSpace)
                {
                    currentIsWorldSpace = true;
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.sortingOrder = 510;
                    canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                    canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                    canvasRect.pivot = new Vector2(0.5f, 0.5f);
                    canvasRect.sizeDelta = new Vector2(CanvasW, CanvasH);
                }
                canvasObj.transform.localScale = Vector3.one * (VrScale * pScale);
                Vector3 wristPos = leftHand.position + (leftHand.up * 0.09f + leftHand.forward * 0.04f) * pScale;
                canvasObj.transform.position = wristPos;
                canvasObj.transform.rotation = Quaternion.LookRotation(wristPos - head.position, Vector3.up);
            }
            else if (currentIsWorldSpace)
            {
                ApplyCornerPlacement();
            }

            if (config != null && config.IsOutlineRainbowAnimated && outerRing != null && outerRing.enabled)
                outerRing.color = config.GetWindowOutlineColor();
            if (head == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextDotUpdateAt) return;
            nextDotUpdateAt = now + 0.05f;

            Vector3 origin = head.position;
            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            else fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

            float range = Math.Max(4f, bridge.GetRadarRangeMeters());
            float maxPlotRadius = DiscRadius * 0.90f;

            // #53: Plot Forest Train shrink boundary zone rectangle if detected
            if (trainZoneMarker != null)
            {
                if (bridge.TryGetDetectedTrainBounds(out Bounds tb))
                {
                    Vector3 delta = tb.center - origin;
                    float rx = delta.x * right.x + delta.z * right.z;
                    float rz = delta.x * fwd.x + delta.z * fwd.z;
                    Vector2 norm = new Vector2(rx / range, rz / range);
                    if (norm.magnitude <= 1.05f)
                    {
                        if (norm.magnitude > 0.90f) norm = norm.normalized * 0.90f;
                        float worldW = Mathf.Max(1.8f, tb.size.x);
                        float worldD = Mathf.Max(1.8f, tb.size.z);
                        float pxW = Mathf.Clamp((worldW / range) * maxPlotRadius, 12f, 52f);
                        float pxH = Mathf.Clamp((worldD / range) * maxPlotRadius, 12f, 52f);
                        trainZoneMarker.rectTransform.anchoredPosition = norm * maxPlotRadius;
                        trainZoneMarker.rectTransform.sizeDelta = new Vector2(pxW, pxH);
                        trainZoneMarker.color = bridge.BotTrainShrink || bridge.LocalTrainShrink
                            ? new Color(0.32f, 0.95f, 0.48f, 0.34f)
                            : new Color(0.95f, 0.78f, 0.18f, 0.26f);
                        if (!trainZoneMarker.gameObject.activeSelf) trainZoneMarker.gameObject.SetActive(true);
                    }
                    else if (trainZoneMarker.gameObject.activeSelf)
                    {
                        trainZoneMarker.gameObject.SetActive(false);
                    }
                }
                else if (trainZoneMarker.gameObject.activeSelf)
                {
                    trainZoneMarker.gameObject.SetActive(false);
                }
            }

            // Plot BananaBots (bright neon yellow dots)
            Vector3[] bots = bridge.GetBotPositionsSnapshot();
            int botCount = Math.Min(MaxDots, bots.Length);
            for (int i = 0; i < botCount; i++)
            {
                Vector3 delta = bots[i] - origin;
                float rx = delta.x * right.x + delta.z * right.z;
                float rz = delta.x * fwd.x + delta.z * fwd.z;
                Vector2 norm = new Vector2(rx / range, rz / range);
                if (norm.magnitude > 0.92f) norm = norm.normalized * 0.92f;
                var img = botDots[i];
                img.rectTransform.anchoredPosition = norm * maxPlotRadius;
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            }
            for (int i = botCount; i < MaxDots; i++)
                if (botDots[i].gameObject.activeSelf) botDots[i].gameObject.SetActive(false);

            // Plot non-local / non-bot lobby players (cyan dots), highlighting selected target in crimson/magenta
            int plrCount = 0;
            bool hasTargetPlot = false;
            float targetDist = -1f;
            int wantTargetActor = bridge.TargetActor;
            string wantTargetName = bridge.TargetMode == 2 ? (bridge.TargetLabel ?? "") : "";
            try
            {
                var rigs = VRRigCache.ActiveRigs;
                if (rigs != null)
                {
                    for (int i = 0; i < rigs.Count && plrCount < MaxDots; i++)
                    {
                        var r = rigs[i];
                        if (r == null || r == VRRig.LocalRig || r.isOfflineVRRig) continue;
                        Vector3 p = r.transform.position;

                        bool isKnownBot = false;
                        for (int b = 0; b < bots.Length; b++)
                        {
                            float dx = p.x - bots[b].x;
                            float dz = p.z - bots[b].z;
                            if (dx * dx + dz * dz < 0.25f) { isKnownBot = true; break; }
                        }
                        if (isKnownBot) continue;

                        Vector3 delta = p - origin;
                        float rx = delta.x * right.x + delta.z * right.z;
                        float rz = delta.x * fwd.x + delta.z * fwd.z;
                        Vector2 norm = new Vector2(rx / range, rz / range);
                        if (norm.magnitude > 0.92f) norm = norm.normalized * 0.92f;

                        bool isTarget = r.Creator != null &&
                            ((wantTargetActor > 0 && r.Creator.ActorNumber == wantTargetActor) ||
                             (!string.IsNullOrEmpty(wantTargetName) && string.Equals(r.Creator.NickName, wantTargetName, StringComparison.OrdinalIgnoreCase)));
                        if (isTarget && targetDot != null && targetRing != null)
                        {
                            hasTargetPlot = true;
                            targetDist = delta.magnitude;
                            Vector2 pos = norm * maxPlotRadius;
                            targetDot.rectTransform.anchoredPosition = pos;
                            targetRing.rectTransform.anchoredPosition = pos;
                            targetRing.rectTransform.localScale = Vector3.one;
                            if (!targetDot.gameObject.activeSelf) targetDot.gameObject.SetActive(true);
                            if (!targetRing.gameObject.activeSelf) targetRing.gameObject.SetActive(true);
                        }

                        var img = playerDots[plrCount++];
                        img.rectTransform.anchoredPosition = norm * maxPlotRadius;
                        if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                    }
                }
            }
            catch { }
            for (int i = plrCount; i < MaxDots; i++)
                if (playerDots[i].gameObject.activeSelf) playerDots[i].gameObject.SetActive(false);
            if (!hasTargetPlot)
            {
                if (targetDot != null && targetDot.gameObject.activeSelf) targetDot.gameObject.SetActive(false);
                if (targetRing != null && targetRing.gameObject.activeSelf) targetRing.gameObject.SetActive(false);
            }

            // Rotate N/E/S/W cardinal ticks synced to player yaw
            float cardRad = DiscRadius - 9f;
            for (int c = 0; c < 4; c++)
            {
                var ct = cardinalLabels[c];
                if (ct == null) continue;
                Vector3 worldDir = c == 0 ? Vector3.forward : c == 1 ? Vector3.right : c == 2 ? Vector3.back : Vector3.left;
                float cx = worldDir.x * right.x + worldDir.z * right.z;
                float cz = worldDir.x * fwd.x + worldDir.z * fwd.z;
                ct.rectTransform.anchoredPosition = new Vector2(cx, cz) * cardRad;
            }

            if (Time.realtimeSinceStartup - lastCaptionUpdate >= 0.2f && captionText != null)
            {
                lastCaptionUpdate = Time.realtimeSinceStartup;
                captionText.text = hasTargetPlot
                    ? $"Radar {range:0}m · {bots.Length}B · {plrCount}P · Tgt {targetDist:0.0}m"
                    : $"Radar {range:0}m · {bots.Length}B · {plrCount}P";
            }
        }

        private void ApplyCornerPlacement()
        {
            currentIsWorldSpace = false;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;
            canvasRect.anchorMin = new Vector2(1f, 1f);
            canvasRect.anchorMax = new Vector2(1f, 1f);
            canvasRect.pivot = new Vector2(0.5f, 0.5f);
            canvasRect.sizeDelta = new Vector2(CanvasW, CanvasH);
            canvasRect.anchoredPosition = new Vector2(-96f, -108f);
            canvasObj.transform.rotation = Quaternion.identity;
            canvasObj.transform.localScale = Vector3.one;
        }

        private static GameObject CreateUiObject(string name, Transform parent, Vector2 pos, Vector2 size)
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

        public void Dispose()
        {
            if (canvasObj != null)
            {
                UnityEngine.Object.Destroy(canvasObj);
                canvasObj = null;
            }
        }
    }
}
