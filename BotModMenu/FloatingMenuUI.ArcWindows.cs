using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        private const float LeftWingW = 330f;
        private const float LeftWingH = 540f;
        private const float RightWingW = 460f;
        private const float RightWingH = 540f;
        private const float ArcWingGap = 26f;
        private const int LeftVisiblePlayers = 6;
        private const int RightSoundPadCount = 6;
        private const int RightSoundClipsPerPage = 6;
        private const int RightVisibleTabRows = 6;

        private sealed class LeftPlayerRowUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Image AvatarBg;
            public Text AvatarText;
            public Text NameText;
            public Image RoleBg;
            public Text RoleText;
            public int DropdownIdx = -1;
            public bool IsLocal;
            public int ActorNumber;
        }

        private sealed class SoundPadUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Text TitleText;
            public Text SubText;
            public int SoundIndex = -1;
            public string SoundName = "";
            public bool IsStopAll;
        }

        private sealed class RightTabRowUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Image AvatarBg;
            public Text AvatarText;
            public Text TitleText;
            public Text StatusText;
            public FeatureItem Bound;
        }

        // Left Players Deck (Preview 10)
        private GameObject leftWingRoot;
        private Canvas leftWingCanvas;
        private CanvasGroup leftWingCanvasGroup;
        private RectTransform leftWingCanvasRect;
        private RectTransform leftWingPanelRect;
        private GameObject leftWingBackCube;
        private GameObject leftWingBackPanel;
        private Image leftWingBackBg;
        private Image leftWingBackBorder;
        private Text leftWingBackText;
        private Image leftWingBg;
        private Image leftWingBackdropImg;
        private Image leftWingBorder;
        private Text leftWingTitleText;
        private RectTransform leftBotsRect;
        private Image leftBotsBg;
        private Image leftBotsBorder;
        private Text leftBotsText;
        private RectTransform leftHideRect;
        private Image leftHideBg;
        private Image leftHideBorder;
        private Text leftHideText;
        private readonly List<LeftPlayerRowUi> leftPlayerRows = new List<LeftPlayerRowUi>(LeftVisiblePlayers);
        private RectTransform leftSelfRect;
        private Image leftSelfBg;
        private Image leftSelfBorder;
        private Text leftSelfText;
        private RectTransform leftNearestRect;
        private Image leftNearestBg;
        private Image leftNearestBorder;
        private Text leftNearestText;
        private RectTransform leftPrevRect;
        private Image leftPrevBg;
        private Image leftPrevBorder;
        private Text leftPrevText;
        private RectTransform leftNextRect;
        private Image leftNextBg;
        private Image leftNextBorder;
        private Text leftNextText;
        private int leftPlayerScroll;
        private bool leftShowBots;
        private int lastLeftEntryCount = 1;

        // Right Pop-Out Window (Preview 8: Sounds & AI default, or any popped tab)
        private GameObject rightWingRoot;
        private Canvas rightWingCanvas;
        private CanvasGroup rightWingCanvasGroup;
        private RectTransform rightWingCanvasRect;
        private RectTransform rightWingPanelRect;
        private GameObject rightWingBackCube;
        private GameObject rightWingBackPanel;
        private Image rightWingBackBg;
        private Image rightWingBackBorder;
        private Text rightWingBackText;
        private Image rightWingBg;
        private Image rightWingBackdropImg;
        private Image rightWingBorder;
        private Text rightWingTitleText;
        private RectTransform rightDockRect;
        private Image rightDockBg;
        private Image rightDockBorder;
        private Text rightDockText;
        private RectTransform rightPinRect;
        private Image rightPinBg;
        private Image rightPinBorder;
        private Text rightPinText;

        // Right Window Mode A: Sounds & AI
        private GameObject rightSoundsAiGroup;
        private Text rightSoundSubLabel;
        private Text rightSoundEmptyText;
        private RectTransform rightSoundStopRect;
        private Image rightSoundStopBg;
        private Image rightSoundStopBorder;
        private Text rightSoundStopText;
        private RectTransform rightSoundFxRect;
        private Image rightSoundFxBg;
        private Image rightSoundFxBorder;
        private Text rightSoundFxText;
        private RectTransform rightSoundPrevRect;
        private Image rightSoundPrevBg;
        private Image rightSoundPrevBorder;
        private Text rightSoundPrevText;
        private RectTransform rightSoundNextRect;
        private Image rightSoundNextBg;
        private Image rightSoundNextBorder;
        private Text rightSoundNextText;
        private readonly List<SoundPadUi> rightSoundPads = new List<SoundPadUi>(RightSoundPadCount);
        private Image rightTranscriptBg;
        private Image rightTranscriptBorder;
        private Text rightTranscriptTitle;
        private Image rightTranscriptDivider;
        private readonly Text[] rightTranscriptLines = new Text[4];
        private RectTransform rightListenRect;
        private Image rightListenBg;
        private Image rightListenBorder;
        private Text rightListenText;
        private RectTransform rightTtsRect;
        private Image rightTtsBg;
        private Image rightTtsBorder;
        private Text rightTtsText;
        private RectTransform rightClearRect;
        private Image rightClearBg;
        private Image rightClearBorder;
        private Text rightClearText;
        private int rightSoundPage;

        // Right Window Mode B: Any Popped Tab
        private GameObject rightTabGroup;

        // Right Window Mode C: Admin Quick Deck (#34)
        private GameObject rightAdminDeckGroup;
        private Text rightAdminSubLabel;
        private readonly List<SoundPadUi> rightAdminPads = new List<SoundPadUi>(6);
        private RectTransform rightAdminHoloRect;
        private Image rightAdminHoloBg;
        private Image rightAdminHoloBorder;
        private Text rightAdminHoloText;
        private RectTransform rightAdminDualRect;
        private Image rightAdminDualBg;
        private Image rightAdminDualBorder;
        private Text rightAdminDualText;
        private RectTransform rightAdminHandRect;
        private Image rightAdminHandBg;
        private Image rightAdminHandBorder;
        private Text rightAdminHandText;
        private RectTransform rightAdminAllRect;
        private Image rightAdminAllBg;
        private Image rightAdminAllBorder;
        private Text rightAdminAllText;
        private RectTransform rightAdminSoundsRect;
        private Image rightAdminSoundsBg;
        private Image rightAdminSoundsBorder;
        private Text rightAdminSoundsText;
        private bool rightAdminShowFullList;
        private readonly List<RightTabRowUi> rightTabRows = new List<RightTabRowUi>(RightVisibleTabRows);
        private RectTransform rightTabPrevRect;
        private Image rightTabPrevBg;
        private Image rightTabPrevBorder;
        private Text rightTabPrevText;
        private Text rightTabPageText;
        private RectTransform rightTabNextRect;
        private Image rightTabNextBg;
        private Image rightTabNextBorder;
        private Text rightTabNextText;
        private RectTransform rightTabSoundsRect;
        private Image rightTabSoundsBg;
        private Image rightTabSoundsBorder;
        private Text rightTabSoundsText;
        private int rightTabScroll;
        private List<FeatureItem> rightTabItemsCache = new List<FeatureItem>();
        private float rightTabItemsRefreshAt = -10f;
        private int rightTabCachedId = -99;

        // Pointer / VR Drag State
        private bool hasLeftWingPointer;
        private Vector2 leftWingPointerLocal;
        private bool hasRightWingPointer;
        private Vector2 rightWingPointerLocal;
        private bool rightWingDetached;
        private bool draggingRightWing;
        private bool draggingRightWingWithLeft;
        private Vector3 rightDragLocalPos;
        private Quaternion rightDragLocalRot;

        private bool IsLeftWingActive() => config != null && config.ShowLeftPlayersWing;
        private bool IsRightWingActive() => config != null && config.ShowRightPopoutWindow && config.RightPopoutTab >= 0;

        private static string GetTabShortLabel(SidebarTab tab) => tab switch
        {
            SidebarTab.Home => "Home",
            SidebarTab.Bots => "Bots",
            SidebarTab.Poses => "Poses",
            SidebarTab.Players => "Players",
            SidebarTab.Emotes => "Emotes",
            SidebarTab.Sounds => "Sounds",
            SidebarTab.Setup => "Setup",
            SidebarTab.Admin => "Admin",
            SidebarTab.Beta => "Beta",
            _ => "Tab"
        };

        private static string GetPopoutTabDisplayName(int tabIdx)
        {
            if (tabIdx == (int)SidebarTab.Sounds) return "Sounds & AI";
            if (tabIdx >= 0 && tabIdx <= (int)SidebarTab.Admin)
                return GetTabShortLabel((SidebarTab)tabIdx);
            return "Sounds & AI";
        }

        private void HandlePopOutCurrentTabClick()
        {
            int targetTab = activeTab == SidebarTab.Players ? (int)SidebarTab.Sounds : (int)activeTab;
            if (config.ShowRightPopoutWindow && config.RightPopoutTab == targetTab && activeTab != SidebarTab.Players)
            {
                config.ShowRightPopoutWindow = false;
                config.RightPopoutPinned = false;
                rightWingDetached = false;
            }
            else
            {
                config.ShowRightPopoutWindow = true;
                config.RightPopoutTab = targetTab;
                rightTabScroll = 0;
                rightSoundPage = 0;
                rightAdminShowFullList = false;
                rightTabItemsRefreshAt = -10f;
            }
            config.Save(baseDir);
            SetArcWindowsVisible(isOpen);
            ConfigureArcWindowsRenderMode();
            UpdatePcOverlayScale();
            StepArcWindowsLayout();
            RefreshArcWindowsVisuals();
        }

        private void ResetArcWingPositions()
        {
            config.RightPopoutPinned = false;
            config.ShowLeftPlayersWing = true;
            config.ShowRightPopoutWindow = true;
            if (config.RightPopoutTab < 0) config.RightPopoutTab = (int)SidebarTab.Sounds;
            rightWingDetached = false;
            draggingRightWing = false;
            leftPlayerScroll = 0;
            rightSoundPage = 0;
            rightTabScroll = 0;
        }

        // Build Both Arc Wing Canvases

        private void BuildArcWindows()
        {
            BuildLeftPlayersWing();
            BuildRightPopoutWing();
            ApplyArcWindowsTheme();
            SetArcWindowsVisible(false);
        }

        private GameObject CreateWingBackingCube(Transform parent, string name, float w, float h)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = new Vector3(0f, 0f, 5.5f);
            cube.transform.localScale = new Vector3(w - 30f, h - 30f, 5f);
            var col = cube.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("GorillaTag/UberShader")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            var mr = cube.GetComponent<Renderer>();
            if (mr != null && shader != null)
                mr.material = new Material(shader) { color = new Color(0.11f, 0.09f, 0.16f, 1f), renderQueue = 2000 };
            return cube;
        }

        private GameObject CreateWingBacksidePanel(RectTransform canvasRect, string name, float w, float h, string label,
            out Image bg, out Image border, out Text titleTxt)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(canvasRect, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.localPosition = new Vector3(0f, 0f, 12.5f);
            rt.localRotation = Quaternion.Euler(0f, 180f, 0f);
            rt.localScale = Vector3.one;

            bg = go.AddComponent<Image>();
            bg.sprite = MenuSprites.GetRoundFill(16);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var bGo = CreateUiObject("Border", rt, Vector2.zero, new Vector2(w, h));
            border = bGo.AddComponent<Image>();
            border.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            border.type = Image.Type.Sliced;
            border.raycastTarget = false;
            border.enabled = false;

            titleTxt = CreateText("BackTitle", rt, Vector2.zero, new Vector2(w - 40f, 44f), label, 22, FontStyle.Bold, TextAnchor.MiddleCenter);
            return go;
        }

        private void BuildSmallPill(RectTransform parent, string name, Vector2 pos, Vector2 size, string text, int fontSize,
            out RectTransform rect, out Image bg, out Image border, out Text label)
        {
            var go = CreateUiObject(name, parent, pos, size);
            rect = go.GetComponent<RectTransform>();
            bg = go.AddComponent<Image>();
            bg.sprite = MenuSprites.GetRoundFill(8);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var bGo = CreateUiObject("Border", rect, Vector2.zero, size);
            border = bGo.AddComponent<Image>();
            border.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            border.type = Image.Type.Sliced;
            border.raycastTarget = false;
            border.enabled = false;

            label = CreateText("Label", rect, Vector2.zero, new Vector2(size.x - 10f, size.y - 4f),
                text, fontSize, FontStyle.Normal, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = fontSize;
        }

        private void BuildLeftPlayersWing()
        {
            leftWingRoot = new GameObject("YellowBotMenu_LeftPlayersWing");
            UnityEngine.Object.DontDestroyOnLoad(leftWingRoot);
            leftWingCanvas = leftWingRoot.AddComponent<Canvas>();
            leftWingCanvas.renderMode = RenderMode.WorldSpace;
            leftWingCanvas.sortingOrder = 498;
            leftWingCanvasGroup = leftWingRoot.AddComponent<CanvasGroup>();
            leftWingCanvasRect = leftWingRoot.GetComponent<RectTransform>();
            leftWingCanvasRect.sizeDelta = new Vector2(LeftWingW, LeftWingH);
            leftWingRoot.transform.localScale = Vector3.one * BaseWorldScale;

            leftWingBackCube = CreateWingBackingCube(leftWingRoot.transform, "YellowBotMenu_LeftWingBack", LeftWingW, LeftWingH);
            leftWingBackPanel = CreateWingBacksidePanel(leftWingCanvasRect, "YellowBotMenu_LeftWingBackside", LeftWingW, LeftWingH, "Players",
                out leftWingBackBg, out leftWingBackBorder, out leftWingBackText);

            var pGo = CreateUiObject("LeftWingPanel", leftWingCanvasRect, Vector2.zero, new Vector2(LeftWingW, LeftWingH));
            leftWingPanelRect = pGo.GetComponent<RectTransform>();
            leftWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
            leftWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
            leftWingPanelRect.pivot = new Vector2(0.5f, 0.5f);

            leftWingBg = pGo.AddComponent<Image>();
            leftWingBg.sprite = MenuSprites.GetRoundFill(16);
            leftWingBg.type = Image.Type.Sliced;
            leftWingBg.raycastTarget = false;

            var lBdGo = CreateUiObject("LeftWingBackdrop", leftWingPanelRect, Vector2.zero, new Vector2(LeftWingW, LeftWingH));
            leftWingBackdropImg = lBdGo.AddComponent<Image>();
            leftWingBackdropImg.type = Image.Type.Simple;
            leftWingBackdropImg.preserveAspect = false;
            leftWingBackdropImg.raycastTarget = false;
            leftWingBackdropImg.enabled = false;

            var bdrGo = CreateUiObject("Border", leftWingPanelRect, Vector2.zero, new Vector2(LeftWingW, LeftWingH));
            leftWingBorder = bdrGo.AddComponent<Image>();
            leftWingBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            leftWingBorder.type = Image.Type.Sliced;
            leftWingBorder.raycastTarget = false;
            leftWingBorder.enabled = false;

            leftWingTitleText = CreateText("Title", leftWingPanelRect, new Vector2(-68f, 236f), new Vector2(150f, 30f),
                "Players (1)", 16, FontStyle.Bold, TextAnchor.MiddleLeft);

            BuildSmallPill(leftWingPanelRect, "LeftBotsBtn", new Vector2(46f, 236f), new Vector2(58f, 28f), "Bots", 11,
                out leftBotsRect, out leftBotsBg, out leftBotsBorder, out leftBotsText);

            BuildSmallPill(leftWingPanelRect, "LeftHideBtn", new Vector2(114f, 236f), new Vector2(62f, 28f), "Hide", 11,
                out leftHideRect, out leftHideBg, out leftHideBorder, out leftHideText);

            leftPlayerRows.Clear();
            const float rowW = 294f;
            const float rowH = 54f;
            const float firstY = 176f;
            const float stepY = 62f;

            for (int i = 0; i < LeftVisiblePlayers; i++)
            {
                var rGo = CreateUiObject($"PlayerRow_{i}", leftWingPanelRect, new Vector2(0f, firstY - i * stepY), new Vector2(rowW, rowH));
                var rRt = rGo.GetComponent<RectTransform>();
                var rBg = rGo.AddComponent<Image>();
                rBg.sprite = MenuSprites.GetRoundFill(10);
                rBg.type = Image.Type.Sliced;
                rBg.raycastTarget = false;

                var rbGo = CreateUiObject("Border", rRt, Vector2.zero, new Vector2(rowW, rowH));
                var rb = rbGo.AddComponent<Image>();
                rb.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                rb.type = Image.Type.Sliced;
                rb.raycastTarget = false;
                rb.enabled = false;

                var avGo = CreateUiObject("Avatar", rRt, new Vector2(-rowW * 0.5f + 26f, 0f), new Vector2(30f, 30f));
                var avBg = avGo.AddComponent<Image>();
                avBg.sprite = MenuSprites.GetRoundFill(8);
                avBg.type = Image.Type.Sliced;
                avBg.raycastTarget = false;
                var avTxt = CreateText("Init", avBg.rectTransform, Vector2.zero, new Vector2(28f, 28f), "M", 13, FontStyle.Bold, TextAnchor.MiddleCenter);
                avTxt.color = Color.white;

                var nameTxt = CreateText("Name", rRt, new Vector2(-6f, 0f), new Vector2(168f, 30f), "", 14, FontStyle.Bold, TextAnchor.MiddleLeft);
                nameTxt.resizeTextForBestFit = true;
                nameTxt.resizeTextMinSize = 10;
                nameTxt.resizeTextMaxSize = 14;

                var roleGo = CreateUiObject("RolePill", rRt, new Vector2(rowW * 0.5f - 38f, 0f), new Vector2(58f, 20f));
                var roleBg = roleGo.AddComponent<Image>();
                roleBg.sprite = MenuSprites.GetRoundFill(6);
                roleBg.type = Image.Type.Sliced;
                roleBg.raycastTarget = false;
                var roleTxt = CreateText("RoleTxt", roleBg.rectTransform, Vector2.zero, new Vector2(52f, 18f), "", 10, FontStyle.Normal, TextAnchor.MiddleCenter);

                leftPlayerRows.Add(new LeftPlayerRowUi
                {
                    Root = rGo,
                    Rect = rRt,
                    Bg = rBg,
                    Border = rb,
                    AvatarBg = avBg,
                    AvatarText = avTxt,
                    NameText = nameTxt,
                    RoleBg = roleBg,
                    RoleText = roleTxt
                });
            }

            BuildSmallPill(leftWingPanelRect, "TargetSelfBtn", new Vector2(-95f, -234f), new Vector2(104f, 36f), "Target Self", 12,
                out leftSelfRect, out leftSelfBg, out leftSelfBorder, out leftSelfText);
            BuildSmallPill(leftWingPanelRect, "NearestBtn", new Vector2(15f, -234f), new Vector2(104f, 36f), "Nearest", 12,
                out leftNearestRect, out leftNearestBg, out leftNearestBorder, out leftNearestText);
            BuildSmallPill(leftWingPanelRect, "LeftPrevBtn", new Vector2(92f, -234f), new Vector2(34f, 36f), "<", 12,
                out leftPrevRect, out leftPrevBg, out leftPrevBorder, out leftPrevText);
            BuildSmallPill(leftWingPanelRect, "LeftNextBtn", new Vector2(131f, -234f), new Vector2(34f, 36f), ">", 12,
                out leftNextRect, out leftNextBg, out leftNextBorder, out leftNextText);
        }

        private void BuildRightPopoutWing()
        {
            rightWingRoot = new GameObject("YellowBotMenu_RightPopoutWing");
            UnityEngine.Object.DontDestroyOnLoad(rightWingRoot);
            rightWingCanvas = rightWingRoot.AddComponent<Canvas>();
            rightWingCanvas.renderMode = RenderMode.WorldSpace;
            rightWingCanvas.sortingOrder = 499;
            rightWingCanvasGroup = rightWingRoot.AddComponent<CanvasGroup>();
            rightWingCanvasRect = rightWingRoot.GetComponent<RectTransform>();
            rightWingCanvasRect.sizeDelta = new Vector2(RightWingW, RightWingH);
            rightWingRoot.transform.localScale = Vector3.one * BaseWorldScale;

            rightWingBackCube = CreateWingBackingCube(rightWingRoot.transform, "YellowBotMenu_RightWingBack", RightWingW, RightWingH);
            rightWingBackPanel = CreateWingBacksidePanel(rightWingCanvasRect, "YellowBotMenu_RightWingBackside", RightWingW, RightWingH, "Sounds & AI",
                out rightWingBackBg, out rightWingBackBorder, out rightWingBackText);

            var pGo = CreateUiObject("RightWingPanel", rightWingCanvasRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            rightWingPanelRect = pGo.GetComponent<RectTransform>();
            rightWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
            rightWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
            rightWingPanelRect.pivot = new Vector2(0.5f, 0.5f);

            rightWingBg = pGo.AddComponent<Image>();
            rightWingBg.sprite = MenuSprites.GetRoundFill(16);
            rightWingBg.type = Image.Type.Sliced;
            rightWingBg.raycastTarget = false;

            var rBdGo = CreateUiObject("RightWingBackdrop", rightWingPanelRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            rightWingBackdropImg = rBdGo.AddComponent<Image>();
            rightWingBackdropImg.type = Image.Type.Simple;
            rightWingBackdropImg.preserveAspect = false;
            rightWingBackdropImg.raycastTarget = false;
            rightWingBackdropImg.enabled = false;

            var bdrGo = CreateUiObject("Border", rightWingPanelRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            rightWingBorder = bdrGo.AddComponent<Image>();
            rightWingBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            rightWingBorder.type = Image.Type.Sliced;
            rightWingBorder.raycastTarget = false;
            rightWingBorder.enabled = false;

            // Header bar
            rightWingTitleText = CreateText("Title", rightWingPanelRect, new Vector2(-84f, 236f), new Vector2(256f, 30f),
                "Sounds & AI (Detached)", 15, FontStyle.Bold, TextAnchor.MiddleLeft);
            rightWingTitleText.resizeTextForBestFit = true;
            rightWingTitleText.resizeTextMinSize = 11;
            rightWingTitleText.resizeTextMaxSize = 15;

            BuildSmallPill(rightWingPanelRect, "DockBackBtn", new Vector2(102f, 236f), new Vector2(96f, 28f), "Dock Back", 11,
                out rightDockRect, out rightDockBg, out rightDockBorder, out rightDockText);
            BuildSmallPill(rightWingPanelRect, "PinBtn", new Vector2(184f, 236f), new Vector2(56f, 28f), "Pin", 11,
                out rightPinRect, out rightPinBg, out rightPinBorder, out rightPinText);

            // Mode A: Sounds & AI (Preview 8)
            rightSoundsAiGroup = CreateUiObject("SoundsAiGroup", rightWingPanelRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            var saiRt = rightSoundsAiGroup.GetComponent<RectTransform>();

            rightSoundSubLabel = CreateText("SoundSubLabel", saiRt, new Vector2(-132f, 198f), new Vector2(158f, 20f),
                "Soundboard", 12, FontStyle.Bold, TextAnchor.MiddleLeft);

            BuildSmallPill(saiRt, "SoundStopBtn", new Vector2(-12f, 198f), new Vector2(54f, 24f), "Stop", 10,
                out rightSoundStopRect, out rightSoundStopBg, out rightSoundStopBorder, out rightSoundStopText);

            BuildSmallPill(saiRt, "SoundFxBtn", new Vector2(76f, 198f), new Vector2(104f, 24f), "FX: Normal", 10,
                out rightSoundFxRect, out rightSoundFxBg, out rightSoundFxBorder, out rightSoundFxText);

            BuildSmallPill(saiRt, "SoundPrevBtn", new Vector2(154f, 198f), new Vector2(34f, 24f), "<", 12,
                out rightSoundPrevRect, out rightSoundPrevBg, out rightSoundPrevBorder, out rightSoundPrevText);
            BuildSmallPill(saiRt, "SoundNextBtn", new Vector2(194f, 198f), new Vector2(34f, 24f), ">", 12,
                out rightSoundNextRect, out rightSoundNextBg, out rightSoundNextBorder, out rightSoundNextText);

            rightSoundEmptyText = CreateText("SoundEmpty", saiRt, new Vector2(0f, 102f), new Vector2(390f, 60f),
                "Connect BotEngine to load Soundboard", 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            rightSoundEmptyText.gameObject.SetActive(false);

            rightSoundPads.Clear();
            const float padW = 134f;
            const float padH = 70f;
            const float padGapX = 12f;
            const float padGapY = 12f;
            const float gridTopY = 144f;

            for (int i = 0; i < RightSoundPadCount; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float x = (col - 1) * (padW + padGapX);
                float y = gridTopY - row * (padH + padGapY);

                var go = CreateUiObject($"SoundPad_{i}", saiRt, new Vector2(x, y), new Vector2(padW, padH));
                var rt = go.GetComponent<RectTransform>();
                var bg = go.AddComponent<Image>();
                bg.sprite = MenuSprites.GetRoundFill(10);
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;

                var bGo = CreateUiObject("Border", rt, Vector2.zero, new Vector2(padW, padH));
                var bdr = bGo.AddComponent<Image>();
                bdr.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                bdr.type = Image.Type.Sliced;
                bdr.raycastTarget = false;
                bdr.enabled = false;

                var tTxt = CreateText("Title", rt, new Vector2(0f, 8f), new Vector2(padW - 14f, 30f), "", 13, FontStyle.Bold, TextAnchor.MiddleCenter);
                tTxt.resizeTextForBestFit = true;
                tTxt.resizeTextMinSize = 9;
                tTxt.resizeTextMaxSize = 13;

                var sTxt = CreateText("Sub", rt, new Vector2(0f, -15f), new Vector2(padW - 14f, 18f), "", 10, FontStyle.Normal, TextAnchor.MiddleCenter);
                sTxt.resizeTextForBestFit = true;
                sTxt.resizeTextMinSize = 8;
                sTxt.resizeTextMaxSize = 10;

                rightSoundPads.Add(new SoundPadUi
                {
                    Root = go,
                    Rect = rt,
                    Bg = bg,
                    Border = bdr,
                    TitleText = tTxt,
                    SubText = sTxt,
                    IsStopAll = false
                });
            }

            // AI Transcript box (recessed surface with quiet 7.5% neutral hairline)
            var trGo = CreateUiObject("TranscriptBox", saiRt, new Vector2(0f, -108f), new Vector2(424f, 168f));
            trGo.AddComponent<RectMask2D>();
            var trRt = trGo.GetComponent<RectTransform>();
            rightTranscriptBg = trGo.AddComponent<Image>();
            rightTranscriptBg.sprite = MenuSprites.GetRoundFill(10);
            rightTranscriptBg.type = Image.Type.Sliced;
            rightTranscriptBg.raycastTarget = false;

            var trBGo = CreateUiObject("Border", trRt, Vector2.zero, new Vector2(424f, 168f));
            rightTranscriptBorder = trBGo.AddComponent<Image>();
            rightTranscriptBorder.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
            rightTranscriptBorder.type = Image.Type.Sliced;
            rightTranscriptBorder.raycastTarget = false;

            rightTranscriptTitle = CreateText("TrTitle", trRt, new Vector2(0f, 62f), new Vector2(396f, 24f),
                "AI Transcript", 13, FontStyle.Bold, TextAnchor.MiddleLeft);

            var divGo = CreateUiObject("Divider", trRt, new Vector2(0f, 44f), new Vector2(396f, 1.5f));
            rightTranscriptDivider = divGo.AddComponent<Image>();
            rightTranscriptDivider.sprite = MenuSprites.White;
            rightTranscriptDivider.raycastTarget = false;

            for (int i = 0; i < rightTranscriptLines.Length; i++)
            {
                rightTranscriptLines[i] = CreateText($"TrLine_{i}", trRt, new Vector2(0f, 24f - i * 31f), new Vector2(396f, 28f),
                    "", 11, FontStyle.Normal, TextAnchor.MiddleLeft);
                rightTranscriptLines[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                rightTranscriptLines[i].verticalOverflow = VerticalWrapMode.Truncate;
                rightTranscriptLines[i].resizeTextForBestFit = true;
                rightTranscriptLines[i].resizeTextMinSize = 9;
                rightTranscriptLines[i].resizeTextMaxSize = 11;
            }

            // Bottom 3-pill strip
            BuildSmallPill(saiRt, "AlwaysListenBtn", new Vector2(-124f, -234f), new Vector2(174f, 36f), "Always Listen: On", 12,
                out rightListenRect, out rightListenBg, out rightListenBorder, out rightListenText);
            BuildSmallPill(saiRt, "TypeTtsBtn", new Vector2(34f, -234f), new Vector2(124f, 36f), "Type TTS", 12,
                out rightTtsRect, out rightTtsBg, out rightTtsBorder, out rightTtsText);
            BuildSmallPill(saiRt, "ClearTrBtn", new Vector2(160f, -234f), new Vector2(106f, 36f), "Clear", 12,
                out rightClearRect, out rightClearBg, out rightClearBorder, out rightClearText);

            // Mode B: Any Popped Tab
            rightTabGroup = CreateUiObject("PoppedTabGroup", rightWingPanelRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            var tgRt = rightTabGroup.GetComponent<RectTransform>();
            rightTabRows.Clear();
            const float trowW = 424f;
            const float trowH = 54f;
            const float tFirstY = 176f;
            const float tStepY = 62f;

            for (int i = 0; i < RightVisibleTabRows; i++)
            {
                var rGo = CreateUiObject($"PopRow_{i}", tgRt, new Vector2(0f, tFirstY - i * tStepY), new Vector2(trowW, trowH));
                var rRt = rGo.GetComponent<RectTransform>();
                var rBg = rGo.AddComponent<Image>();
                rBg.sprite = MenuSprites.GetRoundFill(10);
                rBg.type = Image.Type.Sliced;
                rBg.raycastTarget = false;

                var rbGo = CreateUiObject("Border", rRt, Vector2.zero, new Vector2(trowW, trowH));
                var rb = rbGo.AddComponent<Image>();
                rb.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                rb.type = Image.Type.Sliced;
                rb.raycastTarget = false;
                rb.enabled = false;

                var avGo = CreateUiObject("Avatar", rRt, new Vector2(-trowW * 0.5f + 26f, 0f), new Vector2(30f, 30f));
                var avBg = avGo.AddComponent<Image>();
                avBg.sprite = MenuSprites.GetRoundFill(8);
                avBg.type = Image.Type.Sliced;
                avBg.raycastTarget = false;
                var avTxt = CreateText("Init", avBg.rectTransform, Vector2.zero, new Vector2(28f, 28f), "B", 13, FontStyle.Bold, TextAnchor.MiddleCenter);
                avTxt.color = Color.white;

                var titleTxt = CreateText("Title", rRt, new Vector2(-24f, 0f), new Vector2(256f, 30f), "", 13, FontStyle.Bold, TextAnchor.MiddleLeft);
                titleTxt.resizeTextForBestFit = true;
                titleTxt.resizeTextMinSize = 10;
                titleTxt.resizeTextMaxSize = 13;

                var stTxt = CreateText("Status", rRt, new Vector2(trowW * 0.5f - 58f, 0f), new Vector2(96f, 26f), "", 11, FontStyle.Normal, TextAnchor.MiddleRight);
                stTxt.resizeTextForBestFit = true;
                stTxt.resizeTextMinSize = 8;
                stTxt.resizeTextMaxSize = 11;

                rightTabRows.Add(new RightTabRowUi
                {
                    Root = rGo,
                    Rect = rRt,
                    Bg = rBg,
                    Border = rb,
                    AvatarBg = avBg,
                    AvatarText = avTxt,
                    TitleText = titleTxt,
                    StatusText = stTxt
                });
            }

            BuildSmallPill(tgRt, "TabPrevBtn", new Vector2(-170f, -234f), new Vector2(82f, 34f), "Prev", 11,
                out rightTabPrevRect, out rightTabPrevBg, out rightTabPrevBorder, out rightTabPrevText);
            rightTabPageText = CreateText("TabPageTxt", tgRt, new Vector2(-80f, -234f), new Vector2(84f, 26f),
                "1 / 1", 11, FontStyle.Bold, TextAnchor.MiddleCenter);
            BuildSmallPill(tgRt, "TabNextBtn", new Vector2(10f, -234f), new Vector2(82f, 34f), "Next", 11,
                out rightTabNextRect, out rightTabNextBg, out rightTabNextBorder, out rightTabNextText);
            BuildSmallPill(tgRt, "TabSoundsBtn", new Vector2(138f, -234f), new Vector2(146f, 34f), "Sounds & AI", 11,
                out rightTabSoundsRect, out rightTabSoundsBg, out rightTabSoundsBorder, out rightTabSoundsText);

            rightTabGroup.SetActive(false);

            // Mode C: Admin Quick Deck (Detached) (#34)
            rightAdminDeckGroup = CreateUiObject("AdminQuickDeckGroup", rightWingPanelRect, Vector2.zero, new Vector2(RightWingW, RightWingH));
            var adRt = rightAdminDeckGroup.GetComponent<RectTransform>();
            rightAdminSubLabel = CreateText("AdminSubLabel", adRt, new Vector2(0f, 198f), new Vector2(420f, 20f),
                "Quick Events & Guns (Menu Users Only)", 11, FontStyle.Bold, TextAnchor.MiddleLeft);

            string[] adminTitles = { "Juice WRLD", "Shake Lobby", "Lightning Gun", "Bring Gun", "Pistol Kick", "Stop Events" };
            string[] adminSubs = { "Live Event", "Screen Shake", "3D Bolt", "Pull Target", "sil-kick", "Cleanup" };
            rightAdminPads.Clear();
            for (int i = 0; i < 6; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float x = (col - 1) * (padW + padGapX);
                float y = 136f - row * (padH + 16f);
                var go = CreateUiObject($"AdminPad_{i}", adRt, new Vector2(x, y), new Vector2(padW, padH + 8f));
                var rt = go.GetComponent<RectTransform>();
                var bg = go.AddComponent<Image>();
                bg.sprite = MenuSprites.GetRoundFill(10);
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;
                var bGo = CreateUiObject("Border", rt, Vector2.zero, new Vector2(padW, padH + 8f));
                var bdr = bGo.AddComponent<Image>();
                bdr.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                bdr.type = Image.Type.Sliced;
                bdr.raycastTarget = false;
                bdr.enabled = false;
                var tTxt = CreateText("Title", rt, new Vector2(0f, 10f), new Vector2(padW - 14f, 30f), adminTitles[i], 13, FontStyle.Bold, TextAnchor.MiddleCenter);
                var sTxt = CreateText("Sub", rt, new Vector2(0f, -15f), new Vector2(padW - 14f, 18f), adminSubs[i], 10, FontStyle.Normal, TextAnchor.MiddleCenter);
                rightAdminPads.Add(new SoundPadUi { Root = go, Rect = rt, Bg = bg, Border = bdr, TitleText = tTxt, SubText = sTxt });
            }

            BuildSmallPill(adRt, "AdminHoloBtn", new Vector2(-142f, -38f), new Vector2(138f, 38f), "Travis Event", 12,
                out rightAdminHoloRect, out rightAdminHoloBg, out rightAdminHoloBorder, out rightAdminHoloText);
            BuildSmallPill(adRt, "AdminDualBtn", new Vector2(0f, -38f), new Vector2(126f, 38f), "Kick All", 12,
                out rightAdminDualRect, out rightAdminDualBg, out rightAdminDualBorder, out rightAdminDualText);
            BuildSmallPill(adRt, "AdminHandBtn", new Vector2(142f, -38f), new Vector2(138f, 38f), "Swap Hand", 12,
                out rightAdminHandRect, out rightAdminHandBg, out rightAdminHandBorder, out rightAdminHandText);

            BuildSmallPill(adRt, "AdminAllBtn", new Vector2(-106f, -234f), new Vector2(204f, 36f), "All Admin Rows", 12,
                out rightAdminAllRect, out rightAdminAllBg, out rightAdminAllBorder, out rightAdminAllText);
            BuildSmallPill(adRt, "AdminSoundsBtn", new Vector2(106f, -234f), new Vector2(204f, 36f), "Sounds & AI", 12,
                out rightAdminSoundsRect, out rightAdminSoundsBg, out rightAdminSoundsBorder, out rightAdminSoundsText);

            rightAdminDeckGroup.SetActive(false);
        }

        // Render Mode, Visibility, Positioning & Curved 3-Window Arc Math

        private void ConfigureArcWindowsRenderMode()
        {
            if (leftWingRoot != null && leftWingCanvas != null && leftWingCanvasRect != null && leftWingPanelRect != null)
            {
                if (isPcMode)
                {
                    leftWingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    leftWingCanvas.sortingOrder = 998;
                    leftWingCanvas.scaleFactor = 1f;
                    leftWingRoot.transform.rotation = Quaternion.identity;
                    if (leftWingBackCube != null) leftWingBackCube.SetActive(false);
                    if (leftWingBackPanel != null) leftWingBackPanel.SetActive(false);
                }
                else
                {
                    leftWingCanvas.renderMode = RenderMode.WorldSpace;
                    leftWingCanvas.sortingOrder = 498;
                    leftWingCanvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                    leftWingCanvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                    leftWingCanvasRect.pivot = new Vector2(0.5f, 0.5f);
                    leftWingCanvasRect.sizeDelta = new Vector2(LeftWingW, LeftWingH);
                    leftWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                    leftWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                    leftWingPanelRect.pivot = new Vector2(0.5f, 0.5f);
                    leftWingPanelRect.anchoredPosition = Vector2.zero;
                    leftWingPanelRect.sizeDelta = new Vector2(LeftWingW, LeftWingH);
                    leftWingPanelRect.localScale = Vector3.one;
                    if (leftWingBackCube != null) leftWingBackCube.SetActive(leftWingRoot.activeSelf);
                    if (leftWingBackPanel != null) leftWingBackPanel.SetActive(leftWingRoot.activeSelf);
                }
            }

            if (rightWingRoot != null && rightWingCanvas != null && rightWingCanvasRect != null && rightWingPanelRect != null)
            {
                if (isPcMode)
                {
                    rightWingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    rightWingCanvas.sortingOrder = 999;
                    rightWingCanvas.scaleFactor = 1f;
                    rightWingRoot.transform.rotation = Quaternion.identity;
                    if (rightWingBackCube != null) rightWingBackCube.SetActive(false);
                    if (rightWingBackPanel != null) rightWingBackPanel.SetActive(false);
                }
                else
                {
                    rightWingCanvas.renderMode = RenderMode.WorldSpace;
                    rightWingCanvas.sortingOrder = 499;
                    rightWingCanvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                    rightWingCanvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                    rightWingCanvasRect.pivot = new Vector2(0.5f, 0.5f);
                    rightWingCanvasRect.sizeDelta = new Vector2(RightWingW, RightWingH);
                    rightWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                    rightWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                    rightWingPanelRect.pivot = new Vector2(0.5f, 0.5f);
                    rightWingPanelRect.anchoredPosition = Vector2.zero;
                    rightWingPanelRect.sizeDelta = new Vector2(RightWingW, RightWingH);
                    rightWingPanelRect.localScale = Vector3.one;
                    if (rightWingBackCube != null) rightWingBackCube.SetActive(rightWingRoot.activeSelf);
                    if (rightWingBackPanel != null) rightWingBackPanel.SetActive(rightWingRoot.activeSelf);
                }
            }

            UpdatePcArcWindowsLayout();
            StepArcWindowsLayout();
        }

        private void SetArcWindowsVisible(bool mainVisible)
        {
            bool showLeft = mainVisible && IsLeftWingActive();
            bool showRight = IsRightWingActive() && (mainVisible || config.RightPopoutPinned);
            if (leftWingRoot != null && leftWingRoot.activeSelf != showLeft)
                leftWingRoot.SetActive(showLeft);
            if (rightWingRoot != null && rightWingRoot.activeSelf != showRight)
                rightWingRoot.SetActive(showRight);
            if (leftWingBackCube != null) leftWingBackCube.SetActive(showLeft && !isPcMode);
            if (leftWingBackPanel != null) leftWingBackPanel.SetActive(showLeft && !isPcMode);
            if (rightWingBackCube != null) rightWingBackCube.SetActive(showRight && !isPcMode);
            if (rightWingBackPanel != null) rightWingBackPanel.SetActive(showRight && !isPcMode);
        }

        private void UpdatePcArcWindowsLayout()
        {
            if (!isPcMode || panelRoot == null) return;
            float scale = panelRoot.localScale.x;
            float mainX = panelRoot.anchoredPosition.x;
            float mainY = panelRoot.anchoredPosition.y;
            const float gap = 24f;

            if (leftWingPanelRect != null && leftWingRoot != null && leftWingRoot.activeSelf)
            {
                leftWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                leftWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                leftWingPanelRect.pivot = new Vector2(0.5f, 0.5f);
                leftWingPanelRect.sizeDelta = new Vector2(LeftWingW, LeftWingH);
                leftWingPanelRect.localScale = Vector3.one * scale;
                float lx = mainX - (CanvasW * 0.5f + gap + LeftWingW * 0.5f) * scale;
                leftWingPanelRect.anchoredPosition = new Vector2(lx, mainY);
            }

            if (rightWingPanelRect != null && rightWingRoot != null && rightWingRoot.activeSelf)
            {
                rightWingPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                rightWingPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                rightWingPanelRect.pivot = new Vector2(0.5f, 0.5f);
                rightWingPanelRect.sizeDelta = new Vector2(RightWingW, RightWingH);
                rightWingPanelRect.localScale = Vector3.one * scale;
                float rx = mainX + (CanvasW * 0.5f + gap + RightWingW * 0.5f) * scale;
                rightWingPanelRect.anchoredPosition = new Vector2(rx, mainY);
            }
        }

        private void StepArcWindowsLayout()
        {
            if (canvasGroup != null)
            {
                float a = (isOpen || animClosing) ? canvasGroup.alpha : 1f;
                if (leftWingCanvasGroup != null) leftWingCanvasGroup.alpha = a;
                if (rightWingCanvasGroup != null)
                    rightWingCanvasGroup.alpha = (config.RightPopoutPinned && !isOpen && !animClosing) ? 1f : a;
            }

            if (isPcMode)
            {
                UpdatePcArcWindowsLayout();
                return;
            }
            if (canvasObj == null) return;

            float pScale = GetVrPlayerScale();
            float s = BaseWorldScale * config.GetMenuScale() * (isOpen || animClosing ? currentAnimScale : 1f) * pScale;
            float angle = config.GetArcCurveAngle();
            float rad = angle * Mathf.Deg2Rad;
            Vector3 right = canvasObj.transform.right;
            Vector3 fwd = canvasObj.transform.forward;
            Quaternion baseRot = canvasObj.transform.rotation;

            if (leftWingRoot != null && leftWingRoot.activeSelf)
            {
                float offsetX = (CanvasW * 0.5f + ArcWingGap + LeftWingW * 0.5f * Mathf.Cos(rad)) * s;
                float offsetZ = (LeftWingW * 0.5f * Mathf.Sin(rad)) * s;
                leftWingRoot.transform.position = canvasObj.transform.position - right * offsetX - fwd * offsetZ;
                leftWingRoot.transform.rotation = baseRot * Quaternion.Euler(0f, -angle, 0f);
                leftWingRoot.transform.localScale = Vector3.one * s;
            }

            if (rightWingRoot != null && rightWingRoot.activeSelf)
            {
                if (!rightWingDetached && !draggingRightWing && (isOpen || animClosing))
                {
                    float offsetX = (CanvasW * 0.5f + ArcWingGap + RightWingW * 0.5f * Mathf.Cos(rad)) * s;
                    float offsetZ = (RightWingW * 0.5f * Mathf.Sin(rad)) * s;
                    rightWingRoot.transform.position = canvasObj.transform.position + right * offsetX - fwd * offsetZ;
                    rightWingRoot.transform.rotation = baseRot * Quaternion.Euler(0f, angle, 0f);
                    rightWingRoot.transform.localScale = Vector3.one * s;
                }
                else if (!draggingRightWing)
                {
                    rightWingRoot.transform.localScale = Vector3.one * (BaseWorldScale * config.GetMenuScale() * pScale);
                }
            }
        }

        private void TickPinnedRightWindowWhenClosed()
        {
            if (!IsRightWingActive() || !config.RightPopoutPinned) return;
            if (rightWingRoot != null && !rightWingRoot.activeSelf)
                SetArcWindowsVisible(false);

            if (isPcMode)
            {
                // Keep pinned window visible on PC without unlocking or hijacking the cursor.
                RefreshArcWindowsVisuals();
                return;
            }

            // VR pinned mode: allow grabbing, laser raycasting, clicking, scrolling, and TTS keyboard.
            var poller = ControllerInputPoller.instance;
            Transform lTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.leftHandTransform : null;
            Transform rTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            TryUpdateRightWingVrDrag(poller, lTf, rTf, false);
            StepKeyboardAnimation();

            Color acc = config.GetAccentColor();
            UpdateVrFingerDots(lTf, rTf, acc);
            UpdateKeyboardFingertipPoke(lTf, true);
            UpdateKeyboardFingertipPoke(rTf, false);

            hasPointer = false;
            hasLeftWingPointer = false;
            hasRightWingPointer = false;
            hasKeyboardPointer = false;
            isPointerOverMenu = false;

            if (rTf != null && string.IsNullOrEmpty(rightKbHoverId))
            {
                Vector3 origin = rTf.TransformPoint(FingerTipLocalOffset);
                Vector3 dir = -rTf.up;
                int hitPanel = 0;
                float bestT = float.MaxValue;
                Vector3 bestHit = Vector3.zero;
                Vector2 bestLocal = Vector2.zero;

                if (activeKeyboard != null && keyboardRoot != null && keyboardRoot.activeSelf &&
                    TryRaycastPlane(origin, dir, keyboardRoot.transform, KeyboardW, KeyboardH, out float kt, out Vector3 kh, out Vector2 kl) &&
                    kt < bestT)
                {
                    bestT = kt; bestHit = kh; bestLocal = kl; hitPanel = 1;
                }
                if (rightWingRoot != null && rightWingRoot.activeSelf &&
                    TryRaycastPlane(origin, dir, rightWingRoot.transform, RightWingW, RightWingH, out float rt, out Vector3 rh, out Vector2 rl) &&
                    rt < bestT)
                {
                    bestT = rt; bestHit = rh; bestLocal = rl; hitPanel = 4;
                }

                if (hitPanel != 0)
                {
                    isPointerOverMenu = true;
                    if (hitPanel == 1) { hasKeyboardPointer = true; keyboardPointerLocal = bestLocal; }
                    else { hasRightWingPointer = true; rightWingPointerLocal = bestLocal; }

                    Vector3 visHit = bestHit + (origin - bestHit).normalized * 0.008f;
                    if (menuLaserLine != null)
                    {
                        menuLaserLine.enabled = true;
                        menuLaserLine.startColor = acc;
                        menuLaserLine.endColor = acc;
                        menuLaserLine.SetPosition(0, origin);
                        menuLaserLine.SetPosition(1, visHit);
                    }
                    if (menuLaserDot != null)
                    {
                        menuLaserDot.SetActive(true);
                        menuLaserDot.transform.position = visHit;
                        var dr = menuLaserDot.GetComponent<Renderer>(); if (dr != null) dr.material.color = acc;
                    }
                }
                else
                {
                    if (menuLaserLine != null) menuLaserLine.enabled = false;
                    if (menuLaserDot != null) menuLaserDot.SetActive(false);
                }
            }
            else
            {
                if (menuLaserLine != null) menuLaserLine.enabled = false;
                if (menuLaserDot != null) menuLaserDot.SetActive(false);
            }

            if (poller != null && hasRightWingPointer && Math.Abs(poller.rightControllerPrimary2DAxis.y) > 0.45f &&
                Time.realtimeSinceStartup >= nextListStickScroll)
            {
                ScrollRightWing(poller.rightControllerPrimary2DAxis.y > 0f ? -1 : 1);
                nextListStickScroll = Time.realtimeSinceStartup + 0.16f;
            }

            UpdateHoveredId();

            bool trig = poller != null && poller.rightControllerIndexFloat > 0.65f;
            bool trigEdge = trig && !prevTriggerDown;
            prevTriggerDown = trig;
            if (trigEdge && isPointerOverMenu && Time.realtimeSinceStartup - lastClickTime >= 0.14f)
            {
                lastClickTime = Time.realtimeSinceStartup;
                if (hasKeyboardPointer) HandleKeyboardClick(keyboardPointerLocal);
                else if (hasRightWingPointer) HandleRightWingClick(rightWingPointerLocal);
                PlayClickFeedback(false);
            }
            else if (Time.realtimeSinceStartup - lastClickTime >= 0.22f)
            {
                if (TryPokeRightPinned(lTf, true) || TryPokeRightPinned(rTf, false))
                    lastClickTime = Time.realtimeSinceStartup;
            }

            RefreshKeyboardVisuals(acc, config.GetPrimaryTextColor(), config.GetMutedTextColor());
            RefreshArcWindowsVisuals();
        }

        private bool TryPokeRightPinned(Transform handTf, bool isLeft)
        {
            if (handTf == null) return false;
            Vector3 tip = handTf.TransformPoint(FingerTipLocalOffset);
            if (rightWingRoot != null && rightWingRoot.activeSelf)
            {
                Vector3 rlp = rightWingRoot.transform.InverseTransformPoint(tip);
                if (Math.Abs(rlp.x) <= RightWingW * 0.5f && Math.Abs(rlp.y) <= RightWingH * 0.5f && Math.Abs(rlp.z) <= 45f)
                {
                    HandleRightWingClick(new Vector2(rlp.x, rlp.y));
                    PlayClickFeedback(isLeft);
                    return true;
                }
            }
            return false;
        }

        private bool TryUpdateRightWingVrDrag(ControllerInputPoller poller, Transform lTf, Transform rTf, bool blocked)
        {
            if (poller == null || rightWingRoot == null || !rightWingRoot.activeSelf || !config.RightPopoutPinned)
            {
                draggingRightWing = false;
                return false;
            }
            if (draggingRightWing)
            {
                bool held = draggingRightWingWithLeft ? poller.leftGrab : poller.rightGrab;
                Transform h = draggingRightWingWithLeft ? lTf : rTf;
                if (!held || h == null) draggingRightWing = false;
                else
                {
                    rightWingRoot.transform.position = h.TransformPoint(rightDragLocalPos);
                    rightWingRoot.transform.rotation = h.rotation * rightDragLocalRot;
                    return true;
                }
            }
            else if (!blocked)
            {
                bool rwL = poller.leftGrab && lTf != null && IsNearRightWingEdge(lTf.position);
                bool rwR = !rwL && poller.rightGrab && rTf != null && IsNearRightWingEdge(rTf.position);
                if (rwL || rwR)
                {
                    Transform h = rwL ? lTf : rTf;
                    draggingRightWing = true;
                    rightWingDetached = true;
                    draggingRightWingWithLeft = rwL;
                    rightDragLocalPos = h.InverseTransformPoint(rightWingRoot.transform.position);
                    rightDragLocalRot = Quaternion.Inverse(h.rotation) * rightWingRoot.transform.rotation;
                    return true;
                }
            }
            return false;
        }

        private bool IsNearRightWingEdge(Vector3 worldPos)
        {
            if (rightWingRoot == null) return false;
            Vector3 lp = rightWingRoot.transform.InverseTransformPoint(worldPos);
            return Math.Abs(lp.x) <= RightWingW * 0.58f && Math.Abs(lp.y) <= RightWingH * 0.58f && Math.Abs(lp.z) <= 130f &&
                   (Math.Abs(lp.x) >= RightWingW * 0.42f || Math.Abs(lp.y) >= RightWingH * 0.44f);
        }

        private static bool TryRaycastPlane(Vector3 origin, Vector3 dir, Transform tf, float w, float h,
            out float t, out Vector3 hit, out Vector2 local)
        {
            t = 0f;
            hit = Vector3.zero;
            local = Vector2.zero;
            Vector3 normal = tf.forward;
            float denom = Vector3.Dot(dir, normal);
            if (Math.Abs(denom) <= 0.0001f) return false;
            t = Vector3.Dot(tf.position - origin, normal) / denom;
            if (t <= 0.005f || t >= 4.5f) return false;
            hit = origin + dir * t;
            Vector3 lp = tf.InverseTransformPoint(hit);
            if (Math.Abs(lp.x) > w * 0.5f || Math.Abs(lp.y) > h * 0.5f) return false;
            local = new Vector2(lp.x, lp.y);
            return true;
        }

        private bool TryHitLeftWingScreen(Vector2 screenPos)
        {
            if (leftWingRoot == null || !leftWingRoot.activeSelf || leftWingPanelRect == null) return false;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(leftWingPanelRect, screenPos, null, out Vector2 lp) &&
                Math.Abs(lp.x) <= LeftWingW * 0.5f && Math.Abs(lp.y) <= LeftWingH * 0.5f)
            {
                hasLeftWingPointer = true;
                leftWingPointerLocal = lp;
                return true;
            }
            return false;
        }

        private bool TryHitRightWingScreen(Vector2 screenPos)
        {
            if (rightWingRoot == null || !rightWingRoot.activeSelf || rightWingPanelRect == null) return false;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rightWingPanelRect, screenPos, null, out Vector2 lp) &&
                Math.Abs(lp.x) <= RightWingW * 0.5f && Math.Abs(lp.y) <= RightWingH * 0.5f)
            {
                hasRightWingPointer = true;
                rightWingPointerLocal = lp;
                return true;
            }
            return false;
        }

        private bool TryPokeArcWings(Vector3 tip, bool isLeft)
        {
            if (leftWingRoot != null && leftWingRoot.activeSelf)
            {
                Vector3 lp = leftWingRoot.transform.InverseTransformPoint(tip);
                if (Math.Abs(lp.x) <= LeftWingW * 0.5f && Math.Abs(lp.y) <= LeftWingH * 0.5f && Math.Abs(lp.z) <= 45f)
                {
                    HandleLeftWingClick(new Vector2(lp.x, lp.y));
                    PlayClickFeedback(isLeft);
                    return true;
                }
            }
            if (rightWingRoot != null && rightWingRoot.activeSelf)
            {
                Vector3 rp = rightWingRoot.transform.InverseTransformPoint(tip);
                if (Math.Abs(rp.x) <= RightWingW * 0.5f && Math.Abs(rp.y) <= RightWingH * 0.5f && Math.Abs(rp.z) <= 45f)
                {
                    HandleRightWingClick(new Vector2(rp.x, rp.y));
                    PlayClickFeedback(isLeft);
                    return true;
                }
            }
            return false;
        }

        // Hover, Click & Scroll Handlers

        private void UpdateLeftWingHoveredId()
        {
            Vector2 lp = leftWingPointerLocal;
            if (leftBotsRect != null && HitRect(leftBotsRect, lp)) { hoveredId = "lw_bots"; return; }
            if (HitRect(leftHideRect, lp)) { hoveredId = "lw_hide"; return; }
            if (HitRect(leftSelfRect, lp)) { hoveredId = "lw_self"; return; }
            if (HitRect(leftNearestRect, lp)) { hoveredId = "lw_nearest"; return; }
            if (leftPrevRect != null && leftPrevRect.gameObject.activeSelf && HitRect(leftPrevRect, lp)) { hoveredId = "lw_prev"; return; }
            if (leftNextRect != null && leftNextRect.gameObject.activeSelf && HitRect(leftNextRect, lp)) { hoveredId = "lw_next"; return; }
            for (int i = 0; i < leftPlayerRows.Count; i++)
            {
                if (leftPlayerRows[i].Root.activeSelf && HitRect(leftPlayerRows[i].Rect, lp))
                {
                    hoveredId = $"lw_row_{i}";
                    return;
                }
            }
        }

        private void UpdateRightWingHoveredId()
        {
            Vector2 rp = rightWingPointerLocal;
            if (HitRect(rightDockRect, rp)) { hoveredId = "rw_dock"; return; }
            if (HitRect(rightPinRect, rp)) { hoveredId = "rw_pin"; return; }

            if (config.RightPopoutTab == (int)SidebarTab.Sounds)
            {
                if (rightSoundStopRect != null && HitRect(rightSoundStopRect, rp)) { hoveredId = "rw_sstop"; return; }
                if (rightSoundFxRect != null && HitRect(rightSoundFxRect, rp)) { hoveredId = "rw_sfx"; return; }
                if (rightSoundPrevRect != null && rightSoundPrevRect.gameObject.activeSelf && HitRect(rightSoundPrevRect, rp))
                { hoveredId = "rw_sprev"; return; }
                if (rightSoundNextRect != null && rightSoundNextRect.gameObject.activeSelf && HitRect(rightSoundNextRect, rp))
                { hoveredId = "rw_snext"; return; }
                for (int i = 0; i < rightSoundPads.Count; i++)
                {
                    if (rightSoundPads[i].Root.activeSelf && HitRect(rightSoundPads[i].Rect, rp))
                    { hoveredId = $"rw_pad_{i}"; return; }
                }
                if (HitRect(rightListenRect, rp)) { hoveredId = "rw_listen"; return; }
                if (HitRect(rightTtsRect, rp)) { hoveredId = "rw_tts"; return; }
                if (HitRect(rightClearRect, rp)) { hoveredId = "rw_clear"; return; }
            }
            else if (config.RightPopoutTab == (int)SidebarTab.Admin && BananaConsole.IsLocalAdmin && !rightAdminShowFullList)
            {
                for (int i = 0; i < rightAdminPads.Count; i++)
                    if (HitRect(rightAdminPads[i].Rect, rp)) { hoveredId = $"rw_apad_{i}"; return; }
                if (HitRect(rightAdminHoloRect, rp)) { hoveredId = "rw_aholo"; return; }
                if (HitRect(rightAdminDualRect, rp)) { hoveredId = "rw_adual"; return; }
                if (HitRect(rightAdminHandRect, rp)) { hoveredId = "rw_ahand"; return; }
                if (HitRect(rightAdminAllRect, rp)) { hoveredId = "rw_aall"; return; }
                if (HitRect(rightAdminSoundsRect, rp)) { hoveredId = "rw_asounds"; return; }
            }
            else
            {
                if (HitRect(rightTabPrevRect, rp)) { hoveredId = "rw_tprev"; return; }
                if (HitRect(rightTabNextRect, rp)) { hoveredId = "rw_tnext"; return; }
                if (HitRect(rightTabSoundsRect, rp)) { hoveredId = "rw_tsounds"; return; }
                for (int i = 0; i < rightTabRows.Count; i++)
                {
                    if (rightTabRows[i].Root.activeSelf && rightTabRows[i].Bound != null && HitRect(rightTabRows[i].Rect, rp))
                    { hoveredId = $"rw_trow_{i}"; return; }
                }
            }
        }

        private void ScrollLeftWing(int dir)
        {
            int maxOff = Math.Max(0, lastLeftEntryCount - LeftVisiblePlayers);
            leftPlayerScroll = Mathf.Clamp(leftPlayerScroll + dir, 0, maxOff);
            RefreshArcWindowsVisuals();
        }

        private void ScrollRightWing(int dir)
        {
            if (config.RightPopoutTab == (int)SidebarTab.Sounds)
            {
                int count = bridge.GetSoundboardCount();
                int pages = Math.Max(1, (count + RightSoundClipsPerPage - 1) / RightSoundClipsPerPage);
                rightSoundPage = Mathf.Clamp(rightSoundPage + dir, 0, pages - 1);
            }
            else
            {
                int maxOff = Math.Max(0, rightTabItemsCache.Count - RightVisibleTabRows);
                rightTabScroll = Mathf.Clamp(rightTabScroll + dir, 0, maxOff);
            }
            RefreshArcWindowsVisuals();
        }

        private void HandleLeftWingClick(Vector2 lp)
        {
            if (leftBotsRect != null && HitRect(leftBotsRect, lp))
            {
                FlashClick("lw_bots");
                leftShowBots = !leftShowBots;
                leftPlayerScroll = 0;
                RefreshArcWindowsVisuals();
                return;
            }
            if (HitRect(leftHideRect, lp))
            {
                FlashClick("lw_hide");
                config.ShowLeftPlayersWing = false;
                config.Save(baseDir);
                SetArcWindowsVisible(isOpen);
                UpdatePcOverlayScale();
                return;
            }
            if (HitRect(leftSelfRect, lp))
            {
                FlashClick("lw_self");
                bridge.SetLobbyTargetByDropdownIndex(0);
                RefreshArcWindowsVisuals();
                return;
            }
            if (HitRect(leftNearestRect, lp))
            {
                FlashClick("lw_nearest");
                bridge.SetLobbyTargetByDropdownIndex(1);
                RefreshArcWindowsVisuals();
                return;
            }
            if (leftPrevRect != null && leftPrevRect.gameObject.activeSelf && HitRect(leftPrevRect, lp))
            {
                FlashClick("lw_prev");
                ScrollLeftWing(-LeftVisiblePlayers);
                return;
            }
            if (leftNextRect != null && leftNextRect.gameObject.activeSelf && HitRect(leftNextRect, lp))
            {
                FlashClick("lw_next");
                ScrollLeftWing(LeftVisiblePlayers);
                return;
            }
            for (int i = 0; i < leftPlayerRows.Count; i++)
            {
                var r = leftPlayerRows[i];
                if (r.Root.activeSelf && r.DropdownIdx >= 0 && HitRect(r.Rect, lp))
                {
                    FlashClick($"lw_row_{i}");
                    bridge.SetLobbyTargetByDropdownIndex(r.DropdownIdx);
                    RefreshArcWindowsVisuals();
                    return;
                }
            }
        }

        private void HandleRightWingClick(Vector2 rp)
        {
            if (HitRect(rightDockRect, rp))
            {
                FlashClick("rw_dock");
                config.ShowRightPopoutWindow = false;
                config.RightPopoutPinned = false;
                rightWingDetached = false;
                config.Save(baseDir);
                SetArcWindowsVisible(isOpen);
                UpdatePcOverlayScale();
                return;
            }
            if (HitRect(rightPinRect, rp))
            {
                FlashClick("rw_pin");
                config.RightPopoutPinned = !config.RightPopoutPinned;
                if (!config.RightPopoutPinned) rightWingDetached = false;
                config.Save(baseDir);
                StepArcWindowsLayout();
                RefreshArcWindowsVisuals();
                return;
            }

            if (config.RightPopoutTab == (int)SidebarTab.Sounds)
            {
                if (rightSoundStopRect != null && HitRect(rightSoundStopRect, rp))
                {
                    FlashClick("rw_sstop");
                    bridge.StopSoundboard();
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (rightSoundFxRect != null && HitRect(rightSoundFxRect, rp))
                {
                    FlashClick("rw_sfx");
                    bridge.VoiceFilterMode = (bridge.VoiceFilterMode + 1) % MenuConfig.VoiceFilterLabels.Length;
                    SaveAllConfig();
                    bridge.PushStateImmediate();
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (rightSoundPrevRect != null && rightSoundPrevRect.gameObject.activeSelf && HitRect(rightSoundPrevRect, rp))
                {
                    FlashClick("rw_sprev");
                    ScrollRightWing(-1);
                    return;
                }
                if (rightSoundNextRect != null && rightSoundNextRect.gameObject.activeSelf && HitRect(rightSoundNextRect, rp))
                {
                    FlashClick("rw_snext");
                    ScrollRightWing(1);
                    return;
                }
                for (int i = 0; i < rightSoundPads.Count; i++)
                {
                    var pad = rightSoundPads[i];
                    if (pad.Root.activeSelf && HitRect(pad.Rect, rp))
                    {
                        FlashClick($"rw_pad_{i}");
                        if (pad.IsStopAll)
                            bridge.StopSoundboard();
                        else if (pad.SoundIndex >= 0)
                            bridge.PlaySoundboardClip(pad.SoundIndex);
                        RefreshArcWindowsVisuals();
                        return;
                    }
                }
                if (HitRect(rightListenRect, rp))
                {
                    FlashClick("rw_listen");
                    if (bridge.AiListenEnabled)
                    {
                        bridge.AiListenEnabled = false;
                        bridge.PushStateImmediate();
                        SaveAllConfig();
                    }
                    else
                    {
                        AiLoggingGui.RequestEnableAiWithWarning("AI Voice Listening", config, bridge, console, () =>
                        {
                            bridge.AiListenEnabled = true;
                            bridge.PushStateImmediate();
                            SaveAllConfig();
                        });
                    }
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (HitRect(rightTtsRect, rp))
                {
                    FlashClick("rw_tts");
                    OpenKeyboard(new KeyboardSpec
                    {
                        Title = bridge.TtsWaitForTarget ? "TTS KEYBOARD (WAITS FOR TARGET)" : "TTS KEYBOARD - TYPE TO SPEAK",
                        SubmitLabel = "SAY",
                        Placeholder = "Tap keys or type what bots should say...",
                        MaxLength = 280,
                        KeepOpenOnSubmit = true,
                        ShowStopTts = true,
                        OnSubmit = txt => bridge.SpeakTtsFromMenu(txt)
                    });
                    return;
                }
                if (HitRect(rightClearRect, rp))
                {
                    FlashClick("rw_clear");
                    bridge.ClearLogs();
                    RefreshArcWindowsVisuals();
                    return;
                }
            }
            else if (config.RightPopoutTab == (int)SidebarTab.Admin && BananaConsole.IsLocalAdmin && !rightAdminShowFullList)
            {
                for (int i = 0; i < rightAdminPads.Count; i++)
                {
                    if (HitRect(rightAdminPads[i].Rect, rp))
                    {
                        FlashClick($"rw_apad_{i}");
                        switch (i)
                        {
                            case 0:
                                BananaConsole.ExecuteCommand("juicewrld-event", Photon.Realtime.ReceiverGroup.All, "start", true, true, true, 0.9f, 52f, 22f);
                                break;
                            case 1:
                                console?.TriggerScreenShake(0.45f, 1.4f, false);
                                break;
                            case 2:
                                gun.ActiveMode = gun.ActiveMode == GunMode.AdminLightning ? GunMode.Off : GunMode.AdminLightning;
                                break;
                            case 3:
                                gun.ActiveMode = gun.ActiveMode == GunMode.AdminBring ? GunMode.Off : GunMode.AdminBring;
                                break;
                            case 4:
                                gun.ActiveMode = gun.ActiveMode == GunMode.AdminPistolKick ? GunMode.Off : GunMode.AdminPistolKick;
                                break;
                            case 5:
                                console?.StopAllLiveEvents();
                                console?.ClearAdminProps();
                                gun.ActiveMode = GunMode.Off;
                                break;
                        }
                        RefreshArcWindowsVisuals();
                        return;
                    }
                }
                if (HitRect(rightAdminHoloRect, rp))
                {
                    FlashClick("rw_aholo");
                    console?.StartTravisScottEvent();
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (HitRect(rightAdminDualRect, rp))
                {
                    FlashClick("rw_adual");
                    console?.KickAllMenuUsers();
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (HitRect(rightAdminHandRect, rp))
                {
                    FlashClick("rw_ahand");
                    config.SwapGunHand = !config.SwapGunHand;
                    config.Save(baseDir);
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (HitRect(rightAdminAllRect, rp))
                {
                    FlashClick("rw_aall");
                    rightAdminShowFullList = true;
                    rightTabScroll = 0;
                    rightTabItemsRefreshAt = -10f;
                    RefreshArcWindowsVisuals();
                    return;
                }
                if (HitRect(rightAdminSoundsRect, rp))
                {
                    FlashClick("rw_asounds");
                    config.RightPopoutTab = (int)SidebarTab.Sounds;
                    rightAdminShowFullList = false;
                    config.Save(baseDir);
                    RefreshArcWindowsVisuals();
                    return;
                }
            }
            else
            {
                if (HitRect(rightTabPrevRect, rp))
                {
                    FlashClick("rw_tprev");
                    ScrollRightWing(-RightVisibleTabRows);
                    return;
                }
                if (HitRect(rightTabNextRect, rp))
                {
                    FlashClick("rw_tnext");
                    ScrollRightWing(RightVisibleTabRows);
                    return;
                }
                if (HitRect(rightTabSoundsRect, rp))
                {
                    FlashClick("rw_tsounds");
                    config.RightPopoutTab = (int)SidebarTab.Sounds;
                    rightSoundPage = 0;
                    config.Save(baseDir);
                    RefreshArcWindowsVisuals();
                    return;
                }
                for (int i = 0; i < rightTabRows.Count; i++)
                {
                    var row = rightTabRows[i];
                    if (row.Root.activeSelf && row.Bound != null && HitRect(row.Rect, rp))
                    {
                        FlashClick($"rw_trow_{i}");
                        var item = row.Bound;
                        if (item.OnPrimary != null)
                        {
                            RecordRecent(item.Id);
                            item.OnPrimary();
                            YellowBotPlugin.MarkConfigDirty();
                            SaveAllConfig();
                        }
                        else if (item.DropdownFactory != null)
                        {
                            if (!isOpen) ToggleVrMenu();
                            OpenDropdown(item.DropdownFactory());
                        }
                        rightTabItemsRefreshAt = -10f;
                        RefreshArcWindowsVisuals();
                        return;
                    }
                }
            }
        }

        // Theme & Live Visual Refresh (Preexisting Theme, ZERO Emojis)

        private void ApplyArcWingBackdrop(int rWin, Color tint)
        {
            bool show = config.BackdropEnabled && config.BackdropOnWings && !string.IsNullOrEmpty(config.BackdropFileName);
            if (leftWingBackdropImg != null)
            {
                if (show)
                {
                    var sp = MenuBackdropManager.GetBackdropSprite(baseDir, config.BackdropFileName, (int)LeftWingW, (int)LeftWingH, rWin, config.BackdropBlur, "left");
                    if (sp != null)
                    {
                        leftWingBackdropImg.sprite = sp;
                        leftWingBackdropImg.color = tint;
                        leftWingBackdropImg.enabled = true;
                    }
                    else
                    {
                        leftWingBackdropImg.enabled = false;
                    }
                }
                else
                {
                    leftWingBackdropImg.enabled = false;
                }
            }
            if (rightWingBackdropImg != null)
            {
                if (show)
                {
                    var sp = MenuBackdropManager.GetBackdropSprite(baseDir, config.BackdropFileName, (int)RightWingW, (int)RightWingH, rWin, config.BackdropBlur, "right");
                    if (sp != null)
                    {
                        rightWingBackdropImg.sprite = sp;
                        rightWingBackdropImg.color = tint;
                        rightWingBackdropImg.enabled = true;
                    }
                    else
                    {
                        rightWingBackdropImg.enabled = false;
                    }
                }
                else
                {
                    rightWingBackdropImg.enabled = false;
                }
            }
        }

        private void ApplyArcWindowsTheme()
        {
            int rWin = config.ResolveRadius(16);
            int rRow = config.ResolveRadius(10);
            int rBtn = config.ResolveRadius(8);
            float outThick = config.GetOutlineThicknessPx();
            bool showOut = config.WindowOutlineEnabled;
            Color outCol = config.GetWindowOutlineColor();

            Sprite panelSp = MenuSprites.GetThemePanelSprite(config.ThemeIndex, rWin);
            Sprite winBdrSp = MenuSprites.GetRoundBorder(rWin, outThick);
            Sprite rowSp = MenuSprites.GetRoundFill(rRow);
            Sprite btnSp = MenuSprites.GetRoundFill(rBtn);
            Sprite btnBdrSp = MenuSprites.GetRoundBorder(rBtn, 1.0f);
            Color panelTint = config.GetWindowImageTint();
            Color winFill = config.GetWindowFillColor();
            Color recFill = config.GetRecessedBgColor();
            Color hair = config.GetRecessedHairlineColor(false);
            Color pri = config.GetPrimaryTextColor();
            Color mut = config.GetMutedTextColor();

            if (leftWingBg != null) { leftWingBg.sprite = panelSp; leftWingBg.type = Image.Type.Sliced; leftWingBg.color = panelTint; }
            if (leftWingBorder != null) { leftWingBorder.enabled = showOut; if (showOut) { leftWingBorder.sprite = winBdrSp; leftWingBorder.type = Image.Type.Sliced; leftWingBorder.color = outCol; } }
            if (leftWingTitleText != null) leftWingTitleText.color = pri;

            if (rightWingBg != null) { rightWingBg.sprite = panelSp; rightWingBg.type = Image.Type.Sliced; rightWingBg.color = panelTint; }
            ApplyArcWingBackdrop(rWin, config.GetBackdropTint());
            if (rightWingBorder != null) { rightWingBorder.enabled = showOut; if (showOut) { rightWingBorder.sprite = winBdrSp; rightWingBorder.type = Image.Type.Sliced; rightWingBorder.color = outCol; } }
            if (rightWingTitleText != null) rightWingTitleText.color = pri;
            if (rightSoundSubLabel != null) rightSoundSubLabel.color = mut;
            if (rightTranscriptBg != null) { rightTranscriptBg.sprite = rowSp; rightTranscriptBg.type = Image.Type.Sliced; rightTranscriptBg.color = recFill; }
            if (rightTranscriptBorder != null) { rightTranscriptBorder.enabled = true; rightTranscriptBorder.sprite = btnBdrSp; rightTranscriptBorder.type = Image.Type.Sliced; rightTranscriptBorder.color = hair; }
            if (rightTranscriptTitle != null) rightTranscriptTitle.color = pri;
            if (rightTranscriptDivider != null)
                rightTranscriptDivider.color = config.IsLightTheme ? new Color(0.12f, 0.10f, 0.08f, 0.10f) : new Color(0.95f, 0.94f, 0.97f, 0.08f);
            if (rightTabPageText != null) rightTabPageText.color = mut;
            if (rightAdminSubLabel != null) rightAdminSubLabel.color = mut;

            for (int i = 0; i < leftPlayerRows.Count; i++)
                if (leftPlayerRows[i].Bg != null) { leftPlayerRows[i].Bg.sprite = rowSp; leftPlayerRows[i].Bg.type = Image.Type.Sliced; }
            for (int i = 0; i < rightSoundPads.Count; i++)
                if (rightSoundPads[i].Bg != null) { rightSoundPads[i].Bg.sprite = btnSp; rightSoundPads[i].Bg.type = Image.Type.Sliced; }
            for (int i = 0; i < rightAdminPads.Count; i++)
                if (rightAdminPads[i].Bg != null) { rightAdminPads[i].Bg.sprite = btnSp; rightAdminPads[i].Bg.type = Image.Type.Sliced; }
            for (int i = 0; i < rightTabRows.Count; i++)
                if (rightTabRows[i].Bg != null) { rightTabRows[i].Bg.sprite = rowSp; rightTabRows[i].Bg.type = Image.Type.Sliced; }

            Color backColor = new Color(winFill.r * 0.86f, winFill.g * 0.86f, winFill.b * 0.86f, 1f);
            Color backPanelFill = config.IsMaterialTheme
                ? new Color(0.92f, 0.92f, 0.92f, 1f)
                : new Color(winFill.r * 0.92f, winFill.g * 0.92f, winFill.b * 0.92f, 1f);
            if (leftWingBackCube != null)
            {
                var r = leftWingBackCube.GetComponent<Renderer>();
                if (r != null) r.material.color = backColor;
            }
            if (rightWingBackCube != null)
            {
                var r = rightWingBackCube.GetComponent<Renderer>();
                if (r != null) r.material.color = backColor;
            }
            if (leftWingBackBg != null) { leftWingBackBg.sprite = panelSp; leftWingBackBg.type = Image.Type.Sliced; leftWingBackBg.color = backPanelFill; }
            if (leftWingBackBorder != null) { leftWingBackBorder.enabled = showOut; if (showOut) { leftWingBackBorder.sprite = winBdrSp; leftWingBackBorder.type = Image.Type.Sliced; leftWingBackBorder.color = outCol; } }
            if (leftWingBackText != null) leftWingBackText.color = mut;
            if (rightWingBackBg != null) { rightWingBackBg.sprite = panelSp; rightWingBackBg.type = Image.Type.Sliced; rightWingBackBg.color = backPanelFill; }
            if (rightWingBackBorder != null) { rightWingBackBorder.enabled = showOut; if (showOut) { rightWingBackBorder.sprite = winBdrSp; rightWingBackBorder.type = Image.Type.Sliced; rightWingBackBorder.color = outCol; } }
            if (rightWingBackText != null) rightWingBackText.color = mut;
            if (rightSoundEmptyText != null) rightSoundEmptyText.color = mut;
        }

        private void StylePill(Image bg, Image border, Text label, bool active, bool hovered, bool flash, Color acc, Color pri, Color mut)
        {
            if (bg == null) return;
            Color fill = config.GetPillBgColor(active || flash, hovered);
            if (flash) fill = Color.Lerp(fill, acc, 0.25f);
            bg.color = fill;
            if (border != null) border.enabled = false;
            if (label != null)
            {
                label.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                label.color = (active || flash) ? acc : (hovered ? pri : config.GetSecondaryTextColor());
            }
        }

        private void RefreshArcWindowsVisuals()
        {
            Color acc = config.GetAccentColor();
            Color pri = config.GetPrimaryTextColor();
            Color mut = config.GetMutedTextColor();

            if (leftWingRoot != null && leftWingRoot.activeSelf)
                RefreshLeftPlayersWing(acc, pri, mut);

            if (rightWingRoot != null && rightWingRoot.activeSelf)
                RefreshRightPopoutWing(acc, pri, mut);
        }

        private static string FormatSoundPadTitle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Sound";
            string s = raw.Trim();
            string[] exts = { ".mp3", ".wav", ".ogg", ".m4a" };
            for (int i = 0; i < exts.Length; i++)
            {
                if (s.EndsWith(exts[i], StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - exts[i].Length);
                    break;
                }
            }
            s = s.Replace('_', ' ').Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length > 0 ? s : "Sound";
        }

        private static string CleanTranscriptLine(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            // Strip leading [HH:MM:SS] timestamp if present
            if (s.Length > 10 && s[0] == '[' && s[9] == ']' && s[3] == ':' && s[6] == ':')
                s = s.Substring(10).TrimStart();
            string[] tags = { "[ai] ", "[tts] ", "[AI] ", "[TTS] " };
            for (int i = 0; i < tags.Length; i++)
            {
                if (s.StartsWith(tags[i], StringComparison.Ordinal))
                    s = s.Substring(tags[i].Length).TrimStart();
            }
            s = s.Replace(" (Microsoft David Desktop)", "");
            s = s.Replace(" (Microsoft Zira Desktop)", "");
            s = s.Replace(" (Microsoft Mark Desktop)", "");
            s = s.Replace("  ->  ", ": ");
            if (s.Length > 66) s = s.Substring(0, 63).TrimEnd() + "...";
            return s;
        }

        private void RefreshLeftPlayersWing(Color acc, Color pri, Color mut)
        {
            var humans = new List<(string name, string role, bool isLocal, bool isBot, int actor, int ddIdx, bool active)>(8);
            var bots = new List<(string name, string role, bool isLocal, bool isBot, int actor, int ddIdx, bool active)>(8);
            string localName = "Me";
            try
            {
                if (PhotonNetwork.LocalPlayer != null && !string.IsNullOrEmpty(PhotonNetwork.LocalPlayer.NickName))
                    localName = PhotonNetwork.LocalPlayer.NickName;
            }
            catch { }

            string localRole = BananaConsole.IsLocalOwnerAdmin ? "Owner"
                : (BananaConsole.IsLocalAdmin ? "Admin" : "You");
            humans.Add((localName, localRole, true, false, 0, 0, bridge.TargetMode == 0));

            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                if (others != null)
                {
                    for (int i = 0; i < others.Length; i++)
                    {
                        var p = others[i];
                        if (p == null) continue;
                        string nm = string.IsNullOrEmpty(p.NickName) ? $"Player #{p.ActorNumber}" : p.NickName;
                        string uid = p.UserId ?? "";
                        bool isBot = bridge.IsOwnBotActor(p.ActorNumber, nm);
                        string role = isBot ? "Bot"
                            : (BananaConsole.IsOwnerAdmin(uid) ? "Owner"
                            : (BananaConsole.IsAdmin(uid) ? "Admin" : ""));
                        bool isAct = bridge.TargetMode == 2 && bridge.TargetActor == p.ActorNumber;
                        if (isBot)
                            bots.Add((nm, role, false, true, p.ActorNumber, i + 2, isAct));
                        else
                            humans.Add((nm, role, false, false, p.ActorNumber, i + 2, isAct));
                    }
                }
            }
            catch { }

            int humanCount = humans.Count;
            var entries = new List<(string name, string role, bool isLocal, bool isBot, int actor, int ddIdx, bool active)>(humans.Count + (leftShowBots ? bots.Count : 0));
            entries.AddRange(humans);
            if (leftShowBots) entries.AddRange(bots);
            lastLeftEntryCount = entries.Count;

            int maxOff = Math.Max(0, entries.Count - LeftVisiblePlayers);
            if (leftPlayerScroll > maxOff) leftPlayerScroll = maxOff;
            SetText(leftWingTitleText, $"Players ({humanCount})");

            if (leftBotsText != null) SetText(leftBotsText, leftShowBots ? $"Bots {bots.Count}" : "Bots");
            StylePill(leftBotsBg, leftBotsBorder, leftBotsText, leftShowBots, hoveredId == "lw_bots", IsFlashing("lw_bots"), acc, pri, mut);
            StylePill(leftHideBg, leftHideBorder, leftHideText, false, hoveredId == "lw_hide", IsFlashing("lw_hide"), acc, pri, mut);
            StylePill(leftSelfBg, leftSelfBorder, leftSelfText, bridge.TargetMode == 0, hoveredId == "lw_self", IsFlashing("lw_self"), acc, pri, mut);
            StylePill(leftNearestBg, leftNearestBorder, leftNearestText, bridge.TargetMode == 1, hoveredId == "lw_nearest", IsFlashing("lw_nearest"), acc, pri, mut);

            bool showPager = entries.Count > LeftVisiblePlayers;
            if (leftPrevRect != null && leftPrevRect.gameObject.activeSelf != showPager) leftPrevRect.gameObject.SetActive(showPager);
            if (leftNextRect != null && leftNextRect.gameObject.activeSelf != showPager) leftNextRect.gameObject.SetActive(showPager);
            if (showPager)
            {
                StylePill(leftPrevBg, leftPrevBorder, leftPrevText, leftPlayerScroll > 0, hoveredId == "lw_prev", IsFlashing("lw_prev"), acc, pri, mut);
                StylePill(leftNextBg, leftNextBorder, leftNextText, leftPlayerScroll < maxOff, hoveredId == "lw_next", IsFlashing("lw_next"), acc, pri, mut);
            }

            for (int i = 0; i < leftPlayerRows.Count; i++)
            {
                var row = leftPlayerRows[i];
                int idx = leftPlayerScroll + i;
                bool vis = idx >= 0 && idx < entries.Count;
                if (row.Root.activeSelf != vis) row.Root.SetActive(vis);
                if (!vis) { row.DropdownIdx = -1; continue; }

                var e = entries[idx];
                row.DropdownIdx = e.ddIdx;
                row.IsLocal = e.isLocal;
                row.ActorNumber = e.actor;

                bool hov = hoveredId == $"lw_row_{i}";
                bool flash = IsFlashing($"lw_row_{i}");
                Color bg = config.GetCardBgColor(e.active || flash, hov);
                if (flash) bg = Color.Lerp(bg, acc, 0.22f);
                row.Bg.color = bg;
                if (row.Border != null) row.Border.enabled = false;

                Color accContrast = config.GetAccentContrastTextColor();
                Color sec = config.GetSecondaryTextColor();
                bool isPriv = e.role == "Owner" || e.role == "Admin";
                if (e.active || flash)
                {
                    row.AvatarBg.color = acc;
                    row.AvatarText.color = accContrast;
                }
                else if (isPriv)
                {
                    row.AvatarBg.color = acc;
                    row.AvatarText.color = accContrast;
                }
                else if (e.isBot)
                {
                    row.AvatarBg.color = config.GetRecessedBgColor();
                    row.AvatarText.color = mut;
                }
                else
                {
                    row.AvatarBg.color = config.GetRecessedBgColor();
                    row.AvatarText.color = sec;
                }
                SetText(row.AvatarText, string.IsNullOrEmpty(e.name) ? "P" : e.name.Substring(0, 1).ToUpperInvariant());
                SetText(row.NameText, e.name);
                row.NameText.color = e.isBot ? mut : pri;

                bool showRole = !string.IsNullOrEmpty(e.role);
                if (row.RoleBg.gameObject.activeSelf != showRole) row.RoleBg.gameObject.SetActive(showRole);
                if (showRole)
                {
                    Color quietRole = config.IsLightTheme ? new Color(0.12f, 0.10f, 0.08f, 0.08f) : new Color(0.95f, 0.94f, 0.97f, 0.06f);
                    row.RoleBg.color = e.role == "Owner"
                        ? new Color(acc.r, acc.g, acc.b, 0.20f)
                        : quietRole;
                    SetText(row.RoleText, e.role);
                    row.RoleText.color = e.role == "Owner" ? acc : (e.isBot ? mut : sec);
                }
            }
        }

        private void RefreshRightPopoutWing(Color acc, Color pri, Color mut)
        {
            bool soundsAiMode = config.RightPopoutTab == (int)SidebarTab.Sounds;
            bool adminDeckMode = config.RightPopoutTab == (int)SidebarTab.Admin && BananaConsole.IsLocalAdmin && !rightAdminShowFullList;
            bool tabListMode = !soundsAiMode && !adminDeckMode;
            if (rightSoundsAiGroup.activeSelf != soundsAiMode) rightSoundsAiGroup.SetActive(soundsAiMode);
            if (rightAdminDeckGroup != null && rightAdminDeckGroup.activeSelf != adminDeckMode) rightAdminDeckGroup.SetActive(adminDeckMode);
            if (rightTabGroup.activeSelf != tabListMode) rightTabGroup.SetActive(tabListMode);

            SetText(rightWingTitleText, soundsAiMode
                ? "Sounds & AI (Detached)"
                : (adminDeckMode ? "Admin Deck (Detached)" : $"{GetPopoutTabDisplayName(config.RightPopoutTab)} (Detached)"));
            if (rightWingBackText != null)
                SetText(rightWingBackText, soundsAiMode
                    ? "Sounds & AI"
                    : (adminDeckMode ? "Admin Deck" : GetPopoutTabDisplayName(config.RightPopoutTab)));

            StylePill(rightDockBg, rightDockBorder, rightDockText, false, hoveredId == "rw_dock", IsFlashing("rw_dock"), acc, pri, mut);
            StylePill(rightPinBg, rightPinBorder, rightPinText, config.RightPopoutPinned, hoveredId == "rw_pin", IsFlashing("rw_pin"), acc, pri, mut);

            if (soundsAiMode)
            {
                int fxIdx = Mathf.Clamp(bridge.VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1);
                string fxShort = MenuConfig.VoiceFilterLabels[fxIdx].Split(' ')[0];
                if (rightSoundFxText != null) SetText(rightSoundFxText, $"FX: {fxShort}");
                StylePill(rightSoundFxBg, rightSoundFxBorder, rightSoundFxText, fxIdx != 0, hoveredId == "rw_sfx", IsFlashing("rw_sfx"), acc, pri, mut);
                string[] sbNames = bridge.GetSoundboardSnapshot(out int[] sbIdx, out string[] sbCats);
                int pages = Math.Max(1, (sbNames.Length + RightSoundClipsPerPage - 1) / RightSoundClipsPerPage);
                if (rightSoundPage >= pages) rightSoundPage = pages - 1;
                if (rightSoundPage < 0) rightSoundPage = 0;

                bool showPager = pages > 1;
                if (rightSoundPrevRect.gameObject.activeSelf != showPager) rightSoundPrevRect.gameObject.SetActive(showPager);
                if (rightSoundNextRect.gameObject.activeSelf != showPager) rightSoundNextRect.gameObject.SetActive(showPager);
                SetText(rightSoundSubLabel, showPager ? $"Soundboard ({rightSoundPage + 1}/{pages})" : "Soundboard");
                if (showPager)
                {
                    StylePill(rightSoundPrevBg, rightSoundPrevBorder, rightSoundPrevText, false, hoveredId == "rw_sprev", IsFlashing("rw_sprev"), acc, pri, mut);
                    StylePill(rightSoundNextBg, rightSoundNextBorder, rightSoundNextText, false, hoveredId == "rw_snext", IsFlashing("rw_snext"), acc, pri, mut);
                }

                string nowPlaying = bridge.SoundboardNowPlaying ?? "";
                bool anyPlaying = !string.IsNullOrEmpty(nowPlaying);
                if (rightSoundStopRect != null)
                    StylePill(rightSoundStopBg, rightSoundStopBorder, rightSoundStopText, anyPlaying, hoveredId == "rw_sstop", IsFlashing("rw_sstop"), acc, pri, mut);
                if (rightSoundEmptyText != null)
                {
                    bool showEmpty = sbNames.Length == 0;
                    if (rightSoundEmptyText.gameObject.activeSelf != showEmpty) rightSoundEmptyText.gameObject.SetActive(showEmpty);
                }

                int start = rightSoundPage * RightSoundClipsPerPage;
                for (int i = 0; i < rightSoundPads.Count; i++)
                {
                    var pad = rightSoundPads[i];
                    int ci = start + i;
                    bool hasClip = ci >= 0 && ci < sbNames.Length;
                    if (pad.Root.activeSelf != hasClip) pad.Root.SetActive(hasClip);
                    if (!hasClip)
                    {
                        pad.SoundIndex = -1;
                        pad.SoundName = "";
                        continue;
                    }

                    bool hov = hoveredId == $"rw_pad_{i}";
                    bool flash = IsFlashing($"rw_pad_{i}");
                    pad.SoundIndex = sbIdx[ci];
                    pad.SoundName = sbNames[ci];
                    bool isPlaying = anyPlaying && string.Equals(nowPlaying, sbNames[ci], StringComparison.OrdinalIgnoreCase);

                    Color bg = config.GetCardBgColor(isPlaying || flash, hov);
                    if (flash) bg = Color.Lerp(bg, acc, 0.22f);
                    pad.Bg.color = bg;
                    if (pad.Border != null) pad.Border.enabled = false;
                    SetText(pad.TitleText, FormatSoundPadTitle(sbNames[ci]));
                    pad.TitleText.color = isPlaying ? acc : pri;
                    string cat = sbCats[ci] ?? "";
                    string sub = isPlaying ? "Playing"
                        : ((cat.Length == 0 || cat.IndexOf("CheemResources", StringComparison.OrdinalIgnoreCase) >= 0) ? "Sound" : cat);
                    SetText(pad.SubText, sub);
                    pad.SubText.color = isPlaying ? acc : mut;
                }

                // AI Transcript (strict AI/TTS/voice lines only - no Photon join/op 226 debug spam)
                string[] allLogs = bridge.GetRecentLogsSnapshot();
                var filtered = new List<string>(4);
                for (int i = allLogs.Length - 1; i >= 0 && filtered.Count < 4; i--)
                {
                    string ln = allLogs[i];
                    if (string.IsNullOrWhiteSpace(ln)) continue;
                    string lo = ln.ToLowerInvariant();
                    if (lo.Contains("[bot ") || lo.Contains("op 226") || lo.Contains("joined \"") ||
                        lo.Contains("disconnected") || lo.Contains("connecting to") || lo.Contains("auth+") ||
                        lo.Contains("[acct:") || lo.Contains("[grab]") || lo.Contains("synced ") ||
                        lo.Contains("actor=") || lo.Contains("view="))
                        continue;

                    if (lo.Contains("[ai]") || lo.Contains("[tts]") || lo.Contains("tts:") ||
                        lo.Contains("hey bananabot") || lo.Contains("-> ai") || lo.Contains("asked") ||
                        lo.Contains("voice cmd") || lo.Contains("said:") || lo.Contains("reply") ||
                        lo.Contains("convo") || lo.Contains("listen"))
                    {
                        string cleaned = CleanTranscriptLine(ln);
                        if (cleaned.Length > 0) filtered.Add(cleaned);
                    }
                }
                filtered.Reverse();

                if (filtered.Count == 0)
                {
                    SetText(rightTranscriptLines[0], "Say 'Hey BananaBot' or tap Type TTS");
                    rightTranscriptLines[0].color = mut;
                    for (int i = 1; i < rightTranscriptLines.Length; i++) SetText(rightTranscriptLines[i], "");
                }
                else
                {
                    for (int i = 0; i < rightTranscriptLines.Length; i++)
                    {
                        if (i < filtered.Count)
                        {
                            SetText(rightTranscriptLines[i], filtered[i]);
                            rightTranscriptLines[i].color = i == filtered.Count - 1 ? pri : mut;
                        }
                        else
                        {
                            SetText(rightTranscriptLines[i], "");
                        }
                    }
                }

                SetText(rightListenText, bridge.AiListenEnabled ? "AI Listen: On" : "AI Listen: Off");
                StylePill(rightListenBg, rightListenBorder, rightListenText, bridge.AiListenEnabled, hoveredId == "rw_listen", IsFlashing("rw_listen"), acc, pri, mut);
                StylePill(rightTtsBg, rightTtsBorder, rightTtsText, activeKeyboard != null, hoveredId == "rw_tts", IsFlashing("rw_tts"), acc, pri, mut);
                StylePill(rightClearBg, rightClearBorder, rightClearText, false, hoveredId == "rw_clear", IsFlashing("rw_clear"), acc, pri, mut);
            }
            else if (adminDeckMode)
            {
                bool[] activeFlags =
                {
                    console != null && console.IsJuiceWrldRunning,
                    false,
                    gun.ActiveMode == GunMode.AdminLightning,
                    gun.ActiveMode == GunMode.AdminBring,
                    gun.ActiveMode == GunMode.AdminPistolKick,
                    false
                };
                for (int i = 0; i < rightAdminPads.Count; i++)
                {
                    var pad = rightAdminPads[i];
                    bool on = activeFlags[i];
                    bool hov = hoveredId == $"rw_apad_{i}";
                    bool flash = IsFlashing($"rw_apad_{i}");
                    Color bg = config.GetCardBgColor(on || flash, hov);
                    if (flash) bg = Color.Lerp(bg, acc, 0.22f);
                    pad.Bg.color = bg;
                    if (pad.Border != null) pad.Border.enabled = false;
                    pad.TitleText.color = (on || flash) ? acc : pri;
                    pad.SubText.color = (on || flash) ? acc : mut;
                }
                StylePill(rightAdminHoloBg, rightAdminHoloBorder, rightAdminHoloText, console != null && console.IsTravisEventRunning, hoveredId == "rw_aholo", IsFlashing("rw_aholo"), acc, pri, mut);
                StylePill(rightAdminDualBg, rightAdminDualBorder, rightAdminDualText, false, hoveredId == "rw_adual", IsFlashing("rw_adual"), acc, pri, mut);
                StylePill(rightAdminHandBg, rightAdminHandBorder, rightAdminHandText, config.SwapGunHand, hoveredId == "rw_ahand", IsFlashing("rw_ahand"), acc, pri, mut);
                StylePill(rightAdminAllBg, rightAdminAllBorder, rightAdminAllText, false, hoveredId == "rw_aall", IsFlashing("rw_aall"), acc, pri, mut);
                StylePill(rightAdminSoundsBg, rightAdminSoundsBorder, rightAdminSoundsText, false, hoveredId == "rw_asounds", IsFlashing("rw_asounds"), acc, pri, mut);
            }
            else
            {
                if (rightTabCachedId != config.RightPopoutTab || Time.realtimeSinceStartup - rightTabItemsRefreshAt >= 0.45f)
                {
                    rightTabCachedId = config.RightPopoutTab;
                    rightTabItemsRefreshAt = Time.realtimeSinceStartup;
                    rightTabItemsCache = BuildItemsForTab((SidebarTab)Mathf.Clamp(config.RightPopoutTab, 0, (int)SidebarTab.Admin), out _);
                }

                int total = rightTabItemsCache.Count;
                int maxOff = Math.Max(0, total - RightVisibleTabRows);
                if (rightTabScroll > maxOff) rightTabScroll = maxOff;
                int pages = Math.Max(1, (total + RightVisibleTabRows - 1) / RightVisibleTabRows);
                int curPage = (rightTabScroll / RightVisibleTabRows) + 1;
                SetText(rightTabPageText, $"{Mathf.Clamp(curPage, 1, pages)} / {pages}");

                StylePill(rightTabPrevBg, rightTabPrevBorder, rightTabPrevText, false, hoveredId == "rw_tprev", IsFlashing("rw_tprev"), acc, pri, mut);
                StylePill(rightTabNextBg, rightTabNextBorder, rightTabNextText, false, hoveredId == "rw_tnext", IsFlashing("rw_tnext"), acc, pri, mut);
                StylePill(rightTabSoundsBg, rightTabSoundsBorder, rightTabSoundsText, false, hoveredId == "rw_tsounds", IsFlashing("rw_tsounds"), acc, pri, mut);

                for (int i = 0; i < rightTabRows.Count; i++)
                {
                    var row = rightTabRows[i];
                    int idx = rightTabScroll + i;
                    bool vis = idx >= 0 && idx < total;
                    if (row.Root.activeSelf != vis) row.Root.SetActive(vis);
                    if (!vis) { row.Bound = null; continue; }

                    var item = rightTabItemsCache[idx];
                    row.Bound = item;
                    bool on = item.IsToggle && item.IsOn != null && item.IsOn();
                    bool hov = hoveredId == $"rw_trow_{i}";
                    bool flash = IsFlashing($"rw_trow_{i}");

                    Color bg = config.GetCardBgColor(on || flash, hov);
                    if (flash) bg = Color.Lerp(bg, acc, 0.22f);
                    row.Bg.color = bg;
                    if (row.Border != null) row.Border.enabled = false;

                    string catLow = (item.Category ?? "").ToLowerInvariant();
                    bool isGoldCat = catLow.Contains("admin") || catLow.Contains("super") || catLow.Contains("server") ||
                                     catLow.Contains("world") || catLow.Contains("users") || catLow.Contains("fx");
                    row.AvatarBg.color = (on || flash) ? acc : config.GetCardAvatarColor(item.Category);
                    row.AvatarText.color = (on || flash || isGoldCat) ? config.GetAccentContrastTextColor() : config.GetSecondaryTextColor();
                    SetText(row.AvatarText, string.IsNullOrEmpty(item.Initial) ? "B" : item.Initial);
                    SetText(row.TitleText, item.Title ?? "");
                    row.TitleText.color = pri;

                    string st = item.IsToggle
                        ? (on ? "On" : "Off")
                        : (item.ActionLabel != null ? item.ActionLabel() : "");
                    SetText(row.StatusText, st);
                    row.StatusText.color = (on || flash) ? acc : mut;
                }
            }
        }

        private void DisposeArcWindows()
        {
            if (leftWingRoot != null) UnityEngine.Object.Destroy(leftWingRoot);
            if (rightWingRoot != null) UnityEngine.Object.Destroy(rightWingRoot);
        }
    }
}
