using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace YellowBotMenu
{
    /// <summary>
    /// Frameless compact read-only wrist/bottom Mini-HUD bar shown while the main menu is closed.
    /// Displays live link status dot and active mode/target summary (no buttons).
    /// </summary>
    public sealed class MiniHudBar : IDisposable
    {
        private const float BarW = 318f;
        private const float BarH = 34f;
        private const float VrScale = 0.00072f;

        private readonly MenuConfig config;
        private readonly BotBridgeClient bridge;
        private readonly Font uiFont;

        private GameObject canvasObj;
        private Canvas canvas;
        private RectTransform canvasRect;
        private Image bgImg;
        private Image borderImg;
        private Image statusDot;
        private Text infoText;

        private bool currentIsWorldSpace;
        private float nextTextUpdateAt;

        public MiniHudBar(MenuConfig config, BotBridgeClient bridge)
        {
            this.config = config;
            this.bridge = bridge;
            uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 12);
            Build();
            ApplyTheme();
            canvasObj.SetActive(false);
        }

        private void Build()
        {
            canvasObj = new GameObject("YellowBotMenu_MiniHudBar");
            UnityEngine.Object.DontDestroyOnLoad(canvasObj);
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 940;
            canvasRect = canvasObj.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(BarW, BarH);

            var bgGo = CreateUi("Bg", canvasRect, Vector2.zero, new Vector2(BarW, BarH));
            bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, config != null ? config.ResolveRadius(10) : 10);
            bgImg.type = Image.Type.Sliced;
            bgImg.raycastTarget = false;

            var bdGo = CreateUi("Border", canvasRect, Vector2.zero, new Vector2(BarW, BarH));
            borderImg = bdGo.AddComponent<Image>();
            borderImg.sprite = MenuSprites.GetRoundBorder(config != null ? config.ResolveRadius(10) : 10, config?.GetOutlineThicknessPx() ?? 1.6f);
            borderImg.type = Image.Type.Sliced;
            borderImg.raycastTarget = false;

            var dotGo = CreateUi("Dot", canvasRect, new Vector2(-BarW * 0.5f + 16f, 0f), new Vector2(8f, 8f));
            statusDot = dotGo.AddComponent<Image>();
            statusDot.sprite = MenuSprites.Circle;
            statusDot.raycastTarget = false;

            var txtGo = CreateUi("Info", canvasRect, new Vector2(10f, 0f), new Vector2(BarW - 38f, 24f));
            infoText = txtGo.AddComponent<Text>();
            infoText.font = uiFont;
            infoText.fontSize = 11;
            infoText.fontStyle = FontStyle.Normal;
            infoText.alignment = TextAnchor.MiddleLeft;
            infoText.horizontalOverflow = HorizontalWrapMode.Wrap;
            infoText.verticalOverflow = VerticalWrapMode.Truncate;
            infoText.raycastTarget = false;
            infoText.text = "Offline";

            ApplyPcPlacement();
        }

        public void ApplyTheme()
        {
            int rPanel = config != null ? config.ResolveRadius(10) : 10;
            if (bgImg != null)
            {
                bgImg.sprite = MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, rPanel);
                bgImg.type = Image.Type.Sliced;
                bgImg.color = config != null ? config.GetWindowImageTint() : new Color(0.140f, 0.122f, 0.198f, 0.87f);
            }
            if (borderImg != null)
            {
                bool showOut = config == null || config.WindowOutlineEnabled;
                borderImg.enabled = showOut;
                if (showOut)
                {
                    borderImg.sprite = MenuSprites.GetRoundBorder(rPanel, config?.GetOutlineThicknessPx() ?? 1.6f);
                    borderImg.type = Image.Type.Sliced;
                    borderImg.color = config != null ? config.GetWindowOutlineColor() : new Color(0.56f, 0.55f, 0.60f, 0.82f);
                }
            }
            if (infoText != null)
                infoText.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
        }

        public void Tick(bool menuOpen)
        {
            if (canvasObj == null || bridge == null || config == null) return;
            bool show = config.MiniHudEnabled && !menuOpen;
            if (!show)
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

            bool useVr = vrActive && head != null && leftHand != null;
            if (useVr)
            {
                float pScale = BotBridgeClient.GetLocalPlayerScale();
                if (!currentIsWorldSpace)
                {
                    currentIsWorldSpace = true;
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.sortingOrder = 505;
                    canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                    canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                    canvasRect.pivot = new Vector2(0.5f, 0.5f);
                    canvasRect.sizeDelta = new Vector2(BarW, BarH);
                }
                canvasObj.transform.localScale = Vector3.one * (VrScale * pScale);
                float upOff = bridge.RadarEnabled ? 0.175f : 0.065f;
                Vector3 wristPos = leftHand.position + (leftHand.up * upOff - leftHand.right * 0.02f) * pScale;
                canvasObj.transform.position = wristPos;
                canvasObj.transform.rotation = Quaternion.LookRotation(wristPos - head.position, Vector3.up);
            }
            else if (currentIsWorldSpace)
            {
                ApplyPcPlacement();
            }

            if (config.IsOutlineRainbowAnimated && borderImg != null && borderImg.enabled)
                borderImg.color = config.GetWindowOutlineColor();

            float now = Time.realtimeSinceStartup;
            if (now >= nextTextUpdateAt)
            {
                nextTextUpdateAt = now + 0.25f;
                bool linked = bridge.ConnectedClientCount > 0;
                if (statusDot != null)
                    statusDot.color = linked ? config.GetAccentColor() : config.GetMutedTextColor();
                string modeName = (bridge.Mode >= 0 && bridge.Mode < BotBridgeClient.ModeLabels.Length)
                    ? BotBridgeClient.ModeLabels[bridge.Mode]
                    : $"Mode {bridge.Mode}";
                if (modeName.Length > 15) modeName = modeName.Substring(0, 15);
                string emoteTag = "";
                if (bridge.ActiveEmote >= 0)
                {
                    string eName = bridge.GetEmoteDisplayName(bridge.ActiveEmote);
                    if (!string.IsNullOrEmpty(eName))
                    {
                        if (eName.Length > 12) eName = eName.Substring(0, 12);
                        emoteTag = $" · {eName}";
                    }
                }
                float pScale = BotBridgeClient.GetLocalPlayerScale();
                string tinyTag = (bridge.BotTrainShrink || bridge.LocalTrainShrink || pScale < 0.85f)
                    ? $" · Tiny {pScale:0.00}x"
                    : "";
                string headTxt = linked ? $"{bridge.EngineJoinedCount}/{bridge.EngineTotalBots} Bots" : "Offline";
                if (infoText != null)
                    infoText.text = $"{headTxt} · {modeName}{emoteTag}{tinyTag}";
            }
        }

        private void ApplyPcPlacement()
        {
            currentIsWorldSpace = false;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 940;
            canvasRect.anchorMin = new Vector2(0.5f, 0f);
            canvasRect.anchorMax = new Vector2(0.5f, 0f);
            canvasRect.pivot = new Vector2(0.5f, 0.5f);
            canvasRect.sizeDelta = new Vector2(BarW, BarH);
            canvasRect.anchoredPosition = new Vector2(0f, 30f);
            canvasObj.transform.rotation = Quaternion.identity;
            canvasObj.transform.localScale = Vector3.one;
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
