using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        private GameObject videoCtrlRoot;
        private Canvas videoCtrlCanvas;
        private RectTransform videoCtrlCanvasRect;
        private RectTransform videoCtrlPanelRect;
        private Text videoCtrlTitleText;
        private Text videoCtrlStatusText;
        private Text videoCtrlUrlText;
        private Text videoCtrlTimeText;
        private Image videoCtrlProgressFill;
        private bool videoCtrlOpen;
        private bool videoCtrlPrevMouseDown;
        private bool videoCtrlPrevVrTrig;

        private sealed class VideoCtrlBtn
        {
            public RectTransform Rect;
            public Image Bg;
            public Text Label;
            public Action OnClick;
            public Func<string> DynamicLabel;
        }
        private readonly List<VideoCtrlBtn> videoCtrlButtons = new List<VideoCtrlBtn>(16);

        private void OpenVideoUrlPrompt(string targetSpec, string label, bool equipHeldItem)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (bridge != null)
            {
                BananaEdgeStreamer.RegisterAudioLoopbackHooks(
                    () => bridge.PcAudioLoopback,
                    enable => bridge.TogglePcAudioLoopback(enable));
            }
            CloseVideoControlPanel();
            string initial = console != null ? (console.ActiveVideoRawInput ?? "") : "";
            BananaEdgeStreamer.OpenDesktopUrlPopup(console, targetSpec, label, equipHeldItem, initial);
            console?.ShowToast("Opened Microsoft Edge URL popup on desktop.", 2.6f);
        }

        private void OpenVideoControlPanel()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (bridge != null)
            {
                BananaEdgeStreamer.RegisterAudioLoopbackHooks(
                    () => bridge.PcAudioLoopback,
                    enable => bridge.TogglePcAudioLoopback(enable));
            }
            CloseVideoControlPanel();
            BananaEdgeStreamer.OpenDesktopControllerPopup(console);
        }

        private void CloseVideoControlPanel()
        {
            videoCtrlOpen = false;
            if (videoCtrlRoot != null) videoCtrlRoot.SetActive(false);
        }

        private void ConfigureVideoCtrlRenderMode()
        {
            if (videoCtrlCanvas == null || videoCtrlCanvasRect == null || videoCtrlPanelRect == null) return;
            if (isPcMode)
            {
                videoCtrlCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                videoCtrlCanvas.sortingOrder = 1015;
                videoCtrlCanvas.scaleFactor = 1f;
                videoCtrlPanelRect.anchorMin = new Vector2(0.5f, 0.04f);
                videoCtrlPanelRect.anchorMax = new Vector2(0.5f, 0.04f);
                videoCtrlPanelRect.pivot = new Vector2(0.5f, 0f);
                videoCtrlPanelRect.anchoredPosition = Vector2.zero;
                videoCtrlPanelRect.localScale = Vector3.one;
            }
            else
            {
                videoCtrlCanvas.renderMode = RenderMode.WorldSpace;
                videoCtrlCanvas.sortingOrder = 515;
                videoCtrlCanvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                videoCtrlCanvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                videoCtrlCanvasRect.pivot = new Vector2(0.5f, 0.5f);
                videoCtrlCanvasRect.sizeDelta = new Vector2(560f, 240f);
                videoCtrlPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                videoCtrlPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                videoCtrlPanelRect.pivot = new Vector2(0.5f, 0.5f);
                videoCtrlPanelRect.anchoredPosition = Vector2.zero;
                videoCtrlRoot.transform.localScale = Vector3.one * (0.00125f * GetVrPlayerScale());
                Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
                if (head != null)
                {
                    Vector3 pos = head.position + head.forward * 0.72f - head.up * 0.22f;
                    videoCtrlRoot.transform.position = pos;
                    videoCtrlRoot.transform.rotation = Quaternion.LookRotation(pos - head.position, Vector3.up);
                }
            }
        }

        private void EnsureVideoControlPanelBuilt()
        {
            if (videoCtrlRoot != null) return;
            videoCtrlButtons.Clear();

            videoCtrlRoot = new GameObject("YellowBotMenu_VideoCtrlGui");
            UnityEngine.Object.DontDestroyOnLoad(videoCtrlRoot);

            videoCtrlCanvas = videoCtrlRoot.AddComponent<Canvas>();
            videoCtrlCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            videoCtrlCanvas.sortingOrder = 1015;
            videoCtrlCanvasRect = videoCtrlCanvas.GetComponent<RectTransform>();
            videoCtrlRoot.AddComponent<GraphicRaycaster>();

            var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(videoCtrlRoot.transform, false);
            videoCtrlPanelRect = panelGo.GetComponent<RectTransform>();
            videoCtrlPanelRect.sizeDelta = new Vector2(560f, 240f);
            var panelImg = panelGo.GetComponent<Image>();
            panelImg.color = new Color(0.08f, 0.08f, 0.11f, 0.94f);
            if (MenuSprites.GetThemePanelSprite(config?.ThemeIndex ?? 0, 12) is Sprite spr)
            {
                panelImg.sprite = spr;
                panelImg.type = Image.Type.Sliced;
            }

            // Title bar
            videoCtrlTitleText = CreateVcText(panelGo.transform, "Title", "VIDEO SCREEN CONTROLLER", 14, FontStyle.Bold, new Color(1f, 0.87f, 0.2f, 1f), TextAnchor.MiddleLeft, new Vector2(-10f, 94f), new Vector2(440f, 26f));
            AddVcButton(panelGo.transform, "Hide", "-", new Vector2(218f, 94f), new Vector2(30f, 24f), new Color(0.22f, 0.22f, 0.28f, 1f), CloseVideoControlPanel);
            AddVcButton(panelGo.transform, "Close", "X", new Vector2(252f, 94f), new Vector2(30f, 24f), new Color(0.65f, 0.18f, 0.18f, 1f), CloseVideoControlPanel);

            // Status & URL row
            videoCtrlStatusText = CreateVcText(panelGo.transform, "Status", "Status: Idle", 12, FontStyle.Normal, new Color(0.75f, 0.92f, 0.75f, 1f), TextAnchor.MiddleLeft, new Vector2(-115f, 68f), new Vector2(300f, 20f));
            videoCtrlTimeText = CreateVcText(panelGo.transform, "Time", "00:00 / 00:00", 12, FontStyle.Bold, Color.white, TextAnchor.MiddleRight, new Vector2(145f, 68f), new Vector2(220f, 20f));
            videoCtrlUrlText = CreateVcText(panelGo.transform, "Url", "", 11, FontStyle.Italic, new Color(0.75f, 0.75f, 0.82f, 1f), TextAnchor.MiddleLeft, new Vector2(0f, 48f), new Vector2(530f, 18f));

            // Progress bar
            var pbBg = new GameObject("ProgressBg", typeof(RectTransform), typeof(Image));
            pbBg.transform.SetParent(panelGo.transform, false);
            var pbBgRt = pbBg.GetComponent<RectTransform>();
            pbBgRt.anchoredPosition = new Vector2(0f, 30f);
            pbBgRt.sizeDelta = new Vector2(530f, 8f);
            pbBg.GetComponent<Image>().color = new Color(0.20f, 0.20f, 0.25f, 1f);

            var pbFill = new GameObject("ProgressFill", typeof(RectTransform), typeof(Image));
            pbFill.transform.SetParent(pbBg.transform, false);
            var pfRt = pbFill.GetComponent<RectTransform>();
            pfRt.anchorMin = new Vector2(0f, 0f);
            pfRt.anchorMax = new Vector2(0f, 1f);
            pfRt.pivot = new Vector2(0f, 0.5f);
            pfRt.offsetMin = Vector2.zero;
            pfRt.offsetMax = Vector2.zero;
            videoCtrlProgressFill = pbFill.GetComponent<Image>();
            videoCtrlProgressFill.color = new Color(1f, 0.85f, 0.2f, 1f);

            // Big URL input button
            AddVcButton(panelGo.transform, "TypeUrl", "TYPE URL / SEARCH (YOUTUBE / HULU / MP4)", new Vector2(0f, 0f), new Vector2(530f, 32f), new Color(0.18f, 0.36f, 0.62f, 1f), () =>
            {
                OpenVideoUrlPrompt(
                    console.ActiveVideoTargetSpec,
                    string.IsNullOrEmpty(console.ActiveVideoSourceLabel) ? "Cinema Screen" : console.ActiveVideoSourceLabel,
                    console.ActiveVideoIsHeldItem);
            });

            // Row 1: Play/Pause | -10s | +10s | Restart
            AddVcButton(panelGo.transform, "PlayPause", "PAUSE", new Vector2(-198f, -38f), new Vector2(126f, 28f), new Color(0.22f, 0.45f, 0.26f, 1f), () => console.VideoCtrlTogglePause(), () => console.ActiveVideoPaused ? "PLAY" : "PAUSE");
            AddVcButton(panelGo.transform, "Back10", "-10s", new Vector2(-66f, -38f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlSeekDelta(-10.0));
            AddVcButton(panelGo.transform, "Fwd10", "+10s", new Vector2(66f, -38f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlSeekDelta(10.0));
            AddVcButton(panelGo.transform, "Restart", "RESTART", new Vector2(198f, -38f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlRestart());

            // Row 2: Vol- | Mute | Vol+ | Loop
            AddVcButton(panelGo.transform, "VolDown", "VOL -", new Vector2(-198f, -70f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlSetVolume(console.ActiveVideoVolume - 0.1f));
            AddVcButton(panelGo.transform, "Mute", "MUTE", new Vector2(-66f, -70f), new Vector2(126f, 28f), new Color(0.32f, 0.26f, 0.18f, 1f), () => console.VideoCtrlToggleMute(), () => console.ActiveVideoMuted ? "UNMUTE" : $"MUTE ({Mathf.RoundToInt(console.ActiveVideoVolume * 100f)}%)");
            AddVcButton(panelGo.transform, "VolUp", "VOL +", new Vector2(66f, -70f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlSetVolume(console.ActiveVideoVolume + 0.1f));
            AddVcButton(panelGo.transform, "Loop", "LOOP: ON", new Vector2(198f, -70f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlToggleLoop(), () => console.ActiveVideoLoop ? "LOOP: ON" : "LOOP: OFF");

            // Row 3: Size- | Size+ | Move To Me | Stop Screen
            AddVcButton(panelGo.transform, "SizeDown", "SIZE -", new Vector2(-198f, -102f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlAdjustScale(-0.2f));
            AddVcButton(panelGo.transform, "SizeUp", "SIZE +", new Vector2(-66f, -102f), new Vector2(126f, 28f), new Color(0.22f, 0.22f, 0.28f, 1f), () => console.VideoCtrlAdjustScale(0.2f));
            AddVcButton(panelGo.transform, "MoveMe", "MOVE TO ME", new Vector2(66f, -102f), new Vector2(126f, 28f), new Color(0.22f, 0.30f, 0.42f, 1f), () => console.VideoCtrlMoveToMe());
            AddVcButton(panelGo.transform, "StopAll", "STOP SCREEN", new Vector2(198f, -102f), new Vector2(126f, 28f), new Color(0.58f, 0.16f, 0.16f, 1f), () => { console.VideoCtrlStopAll(); CloseVideoControlPanel(); });

            videoCtrlRoot.SetActive(false);
        }

        private Text CreateVcText(Transform parent, string name, string text, int fontSize, FontStyle style, Color col, TextAnchor align, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.GetComponent<Text>();
            t.font = uiFont;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private void AddVcButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bgCol, Action onClick, Func<string> dynLabel = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var bg = go.GetComponent<Image>();
            bg.color = bgCol;
            var txt = CreateVcText(go.transform, "Label", label, 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, Vector2.zero, size - new Vector2(6f, 2f));
            videoCtrlButtons.Add(new VideoCtrlBtn { Rect = rt, Bg = bg, Label = txt, OnClick = onClick, DynamicLabel = dynLabel });
        }

        private void UpdateVideoControlTexts()
        {
            if (console == null || videoCtrlRoot == null || !videoCtrlOpen) return;
            string srcLabel = string.IsNullOrEmpty(console.ActiveVideoSourceLabel) ? "VIDEO SCREEN" : console.ActiveVideoSourceLabel.ToUpperInvariant();
            if (videoCtrlTitleText != null) videoCtrlTitleText.text = $"{srcLabel} CONTROLLER";
            if (videoCtrlStatusText != null) videoCtrlStatusText.text = $"Status: {console.ActiveVideoStatus}";
            if (videoCtrlUrlText != null)
            {
                string u = console.ActiveVideoRawInput ?? "";
                videoCtrlUrlText.text = u.Length > 72 ? u.Substring(0, 72) + "..." : u;
            }
            VideoPlayer vp = console.GetActiveVideoPlayer();
            double cur = 0.0, len = 0.0;
            if (vp != null)
            {
                try { cur = vp.time; len = vp.length; } catch { }
            }
            if (videoCtrlTimeText != null) videoCtrlTimeText.text = $"{FormatMmSs(cur)} / {FormatMmSs(len)}";
            if (videoCtrlProgressFill != null)
            {
                float frac = (len > 0.01) ? Mathf.Clamp01((float)(cur / len)) : 0f;
                var rt = videoCtrlProgressFill.rectTransform;
                rt.anchorMax = new Vector2(frac, 1f);
            }
            for (int i = 0; i < videoCtrlButtons.Count; i++)
            {
                var b = videoCtrlButtons[i];
                if (b.DynamicLabel != null && b.Label != null) b.Label.text = b.DynamicLabel();
            }
        }

        private static string FormatMmSs(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.0) seconds = 0.0;
            int total = (int)seconds;
            return $"{total / 60:00}:{total % 60:00}";
        }

        private void TickVideoControlPanel()
        {
            if (!videoCtrlOpen || videoCtrlRoot == null || !videoCtrlRoot.activeSelf) return;
            UpdateVideoControlTexts();

            // Do not steal clicks while the keyboard URL prompt is open above us
            if (activeKeyboard != null) return;

            if (isPcMode && Mouse.current != null)
            {
                bool down = Mouse.current.leftButton.isPressed;
                bool clicked = down && !videoCtrlPrevMouseDown;
                videoCtrlPrevMouseDown = down;
                if (clicked)
                {
                    Vector2 mp = Mouse.current.position.ReadValue();
                    for (int i = 0; i < videoCtrlButtons.Count; i++)
                    {
                        var b = videoCtrlButtons[i];
                        if (b.Rect != null && RectTransformUtility.RectangleContainsScreenPoint(b.Rect, mp, null))
                        {
                            try { b.OnClick?.Invoke(); } catch { }
                            PlayMenuPopSound(opening: true);
                            break;
                        }
                    }
                }
            }
            else if (!isPcMode && ControllerInputPoller.instance != null && videoCtrlCanvasRect != null)
            {
                bool trig = ControllerInputPoller.instance.rightControllerIndexFloat > 0.7f;
                bool clicked = trig && !videoCtrlPrevVrTrig;
                videoCtrlPrevVrTrig = trig;
                if (clicked && GorillaTagger.Instance?.rightHandTransform != null)
                {
                    Transform rh = GorillaTagger.Instance.rightHandTransform;
                    var plane = new Plane(-videoCtrlCanvasRect.forward, videoCtrlCanvasRect.position);
                    var ray = new Ray(rh.position, rh.right);
                    if (plane.Raycast(ray, out float dist) && dist > 0f && dist < 4f)
                    {
                        Vector3 hitWorld = ray.GetPoint(dist);
                        for (int i = 0; i < videoCtrlButtons.Count; i++)
                        {
                            var b = videoCtrlButtons[i];
                            if (b.Rect == null) continue;
                            Vector3 local = b.Rect.InverseTransformPoint(hitWorld);
                            if (b.Rect.rect.Contains(new Vector2(local.x, local.y)))
                            {
                                try { b.OnClick?.Invoke(); } catch { }
                                PlayMenuPopSound(opening: true);
                                break;
                            }
                        }
                    }
                }
            }
        }
    }
}
