using System;
using System.Collections.Generic;
using GorillaLocomotion;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI : IDisposable
    {
        private enum SidebarTab
        {
            Home = 0,
            Bots = 1,
            Poses = 2,
            Players = 3,
            Emotes = 4,
            Sounds = 5,
            Setup = 6,
            Admin = 7,
            Beta = 8
        }

        private sealed class DropdownSpec
        {
            public string Title;
            public Func<string[]> GetOptions;
            public Func<int> GetSelectedIndex;
            public Action<int> OnSelectIndex;
            public Func<int, Color?> GetOptionSwatch;
            public Func<int, Color?> GetOptionAccentSwatch;
        }

        private sealed class FeatureItem
        {
            public string Id;
            public string Title;
            public string Category;
            public string Initial;
            public bool IsToggle;
            public Func<bool> IsOn;
            public Func<string> StatusText;
            public Func<string> ActionLabel;
            public Action OnPrimary;
            public Func<DropdownSpec> DropdownFactory;
            public Func<InlineDrawerSpec> InlineDrawerFactory;
            public bool CanFavorite = true;
        }

        private sealed class SidebarBtnUi
        {
            public SidebarTab Tab;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Text Label;
            public Image BadgeBg;
            public Text BadgeText;
        }

        private sealed class ChipBtnUi
        {
            public int Index;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Text Label;
        }

        private sealed class CardRowUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Image AvatarBg;
            public Text AvatarText;
            public Text TitleText;
            public Image CatBg;
            public Text CatText;
            public Text StatusText;
            public RectTransform StarHit;
            public Text StarText;
            public RectTransform OptHit;
            public Text OptText;
            public RectTransform ToggleHit;
            public Image ToggleTrack;
            public Image ToggleKnob;
            public Text ActionPillText;
            public FeatureItem Bound;
        }

        private sealed class DropdownRowUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Image SwatchBg;
            public Image SwatchAccent;
            public Text Label;
        }

        private enum KeyKind
        {
            Char,
            Backspace,
            Shift,
            Space,
            Clear,
            StopTts,
            Submit,
            QuickWord
        }

        private sealed class KeyboardSpec
        {
            public string Title;
            public string SubmitLabel = "Send";
            public string Placeholder = "Type a message";
            public int MaxLength = 280;
            public bool KeepOpenOnSubmit;
            public bool ShowStopTts;
            public Action<string> OnSubmit;
            public Action<string> OnChanged;
        }

        private sealed class KeyBtnUi
        {
            public string Id;
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Text Label;
            public KeyKind Kind;
            public string NormalText;
            public string ShiftText;
        }

        private const float CanvasW = 940f;
        private const float CanvasH = 560f;
        private const float BaseWorldScale = 0.00068f;
        private const int VisibleCards = 7;
        private const int MaxChips = 11;
        private const int VisibleDropSlots = 8;
        private const float CardW = 796f;
        private const float CardH = 48f;
        private const float CardStep = 54f;
        private const float CardStartX = 48f;
        private const float CardFirstY = 128f;

        private readonly string baseDir;
        private readonly MenuConfig config;
        private readonly BotBridgeClient bridge;
        private readonly YellowGunLib gun;
        private readonly BananaConsole console;
        private readonly Font uiFont;

        private GameObject canvasObj;
        private Canvas canvas;
        private CanvasGroup canvasGroup;
        private RectTransform canvasRect;
        private RectTransform panelRoot;
        private GameObject worldBackingCube;
        private GameObject backsideRoot;
        private Image backsideBg;
        private Image backsideBorder;
        private Image backsideAccentBar;
        private Text backsideTitle;
        private Text backsideSub;
        private Image windowBg;
        private Image windowBackdropImg;
        private Image windowBorder;
        private Image sidebarBg;

        // Open/close animation + matching synthesized pop audio
        private const float OpenAnimDuration = 0.16f;
        private const float CloseAnimDuration = 0.11f;
        private bool animOpening;
        private bool animClosing;
        private float animElapsed;
        private float currentAnimScale = 1f;
        private Vector3 openTargetPos;
        private Vector3 openStartPos;
        private GameObject sfxObj;
        private AudioSource sfxSource;
        private AudioClip openPopClip;
        private AudioClip closePopClip;

        private RectTransform searchRect;
        private Image searchBg;
        private Image searchBorder;
        private Text searchText;
        private RectTransform searchClearRect;
        private Text searchClearText;

        private RectTransform statusPillRect;
        private Image statusPillBg;
        private Image statusPillBorder;
        private Image statusDot;
        private Text statusPillText;

        private RectTransform popOutBtnRect;
        private Image popOutBtnBg;
        private Image popOutBtnBorder;
        private Text popOutBtnText;

        private RectTransform setupGearRect;
        private Image setupGearBg;
        private Image setupGearBorder;
        private Image setupGearIcon;
        private SidebarTab lastNonSetupTab = SidebarTab.Bots;

        private Text sectionTitleText;
        private RectTransform showAllRect;
        private Image showAllBg;
        private Image showAllBorder;
        private Text showAllText;

        private RectTransform scrollTrackRect;
        private Image scrollThumb;
        private RectTransform scrollTopRect;
        private Image scrollTopBg;
        private Image scrollTopBorder;
        private Text scrollTopText;
        private RectTransform scrollBotRect;
        private Image scrollBotBg;
        private Image scrollBotBorder;
        private Text scrollBotText;
        private RectTransform scrollPgUpRect;
        private Image scrollPgUpBg;
        private Text scrollPgUpText;
        private RectTransform scrollPgDnRect;
        private Image scrollPgDnBg;
        private Text scrollPgDnText;
        private Text footerHintText;
        private string lastHapticHoverId = "";

        private readonly List<SidebarBtnUi> sidebarBtns = new List<SidebarBtnUi>(8);
        private readonly List<ChipBtnUi> chipBtns = new List<ChipBtnUi>(MaxChips);
        private readonly List<CardRowUi> cardRows = new List<CardRowUi>(VisibleCards);

        // Frosted Dropdown overlay
        private GameObject dropdownRoot;
        private RectTransform dropdownPanelRect;
        private Image dropdownBg;
        private Image dropdownBorder;
        private Text dropdownTitleText;
        private RectTransform dropdownCloseRect;
        private Image dropdownCloseBg;
        private Text dropdownCloseText;
        private RectTransform dropdownTopRect;
        private Image dropdownTopBg;
        private Text dropdownTopText;
        private RectTransform dropdownBotRect;
        private Image dropdownBotBg;
        private Text dropdownBotText;
        private readonly List<DropdownRowUi> dropdownRows = new List<DropdownRowUi>(VisibleDropSlots);

        // Separate pulled-out Frosted Virtual Keyboard Canvas (VR + PC)
        private const float KeyboardW = 880f;
        private const float KeyboardH = 470f;
        private GameObject keyboardRoot;
        private Canvas keyboardCanvas;
        private CanvasGroup keyboardCanvasGroup;
        private RectTransform keyboardCanvasRect;
        private GameObject keyboardBackCube;
        private RectTransform keyboardPanelRect;
        private Image keyboardBg;
        private Image keyboardBorder;
        private Text keyboardTitleText;
        private Image keyboardPreviewBg;
        private Image keyboardPreviewBorder;
        private Text keyboardPreviewText;
        private Text keyboardCountText;
        private Text keyboardHintText;
        private RectTransform keyboardCloseRect;
        private Image keyboardCloseBg;
        private Text keyboardCloseText;
        private readonly List<KeyBtnUi> keyboardKeys = new List<KeyBtnUi>(64);
        private KeyboardSpec activeKeyboard;
        private string keyboardText = "";
        private bool keyboardShift;
        private string keyboardLastSentNote = "";
        private float keyboardLastSentUntil = -10f;
        private bool hasKeyboardPointer;
        private Vector2 keyboardPointerLocal;
        private bool keyboardDetached;
        private bool draggingKeyboard;
        private bool draggingKeyboardWithLeft;
        private Vector3 kbDragLocalPos;
        private Quaternion kbDragLocalRot;
        private float keyboardAnimElapsed;
        private bool keyboardAnimatingIn;
        private Vector3 kbAnchorPos;
        private Quaternion kbAnchorRot;
        private bool kbHasAnchor;
        private bool leftKbPokeDown;
        private bool rightKbPokeDown;
        private float leftKbLastClick = -10f;
        private float rightKbLastClick = -10f;
        private string leftKbHoverId = "";
        private string rightKbHoverId = "";

        // State
        private SidebarTab activeTab = SidebarTab.Bots;
        private int activeFilterIdx = 0;
        private int emoteAlphaFilter = 0;
        private static readonly string[] EmoteAlphaLabels = { "All (A–Z)", "A – D", "E – H", "I – L", "M – P", "Q – T", "U – Z" };
        private string searchQuery = "";
        private bool searchFocused;
        private bool ttsInputFocused;
        private string ttsInputText = "";
        private static readonly string[] QuickTtsPhrases =
        {
            "Hey everyone! I'm BananaBot.",
            "What's up monke!",
            "Follow me to the stump!",
            "Wait a second, I'm talking!",
            "Nice move!",
            "Anyone want to play tag?",
            "Good game!"
        };
        private int listScrollOffset = 0;
        private readonly Dictionary<string, int> tabScrollMemory = new Dictionary<string, int>();
        private readonly Dictionary<SidebarTab, int> tabLastFilterMemory = new Dictionary<SidebarTab, int>();
        private readonly Dictionary<string, int> dropdownScrollMemory = new Dictionary<string, int>();
        private float menuOpenedAt = -10f;
        private sealed class UndoSnapshot
        {
            public int Mode;
            public int ControlMode;
            public int ActiveEmote;
            public int ColorMode;
            public bool CopyMovement;
            public bool FreezeBots;
            public string Label;
        }
        private readonly Stack<UndoSnapshot> undoStack = new Stack<UndoSnapshot>();
        private static readonly float[] OpacitySliderPresets = { 0.25f, 0.40f, 0.55f, 0.70f, 0.80f, 0.88f, 0.95f, 1.00f };
        private static readonly string[] OpacitySliderLabels = { "25%", "40%", "55%", "70%", "80%", "88% (Default)", "95%", "100% (Solid)" };

        private int GetOpacityPresetIndex()
        {
            float cur = Mathf.Clamp(config?.BackgroundOpacity ?? 0.88f, 0.25f, 1f);
            int bestIdx = 5;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < OpacitySliderPresets.Length; i++)
            {
                float d = Mathf.Abs(OpacitySliderPresets[i] - cur);
                if (d < bestDiff) { bestDiff = d; bestIdx = i; }
            }
            return bestIdx;
        }

        private static System.Reflection.PropertyInfo cachedCopyBufferProp;
        private static bool copyBufferLookedUp;

        private static System.Reflection.PropertyInfo GetCopyBufferProp()
        {
            if (copyBufferLookedUp) return cachedCopyBufferProp;
            copyBufferLookedUp = true;
            try
            {
                var t = Type.GetType("UnityEngine.GUIUtility, UnityEngine.IMGUIModule");
                if (t != null)
                    cachedCopyBufferProp = t.GetProperty("systemCopyBuffer", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            }
            catch { }
            return cachedCopyBufferProp;
        }

        private static string GetClipboardText()
        {
            try { return GetCopyBufferProp()?.GetValue(null, null) as string ?? ""; }
            catch { return ""; }
        }

        private static void SetClipboardText(string value)
        {
            try { GetCopyBufferProp()?.SetValue(null, value ?? "", null); }
            catch { }
        }

        private string CurrentScrollKey() => $"{(int)activeTab}:{activeFilterIdx}";
        private readonly List<string> recentIds = new List<string>(24);
        private List<FeatureItem> currentFiltered = new List<FeatureItem>();
        private string[] currentChipLabels = Array.Empty<string>();
        private float lastCatalogRefresh = -10f;
        private int lastEmoteCount = -1;
        private int lastEmoteCatalogVersion = -1;
        private float nextAutoEmoteRefreshAt = 0f;
        private int lastSoundboardVersion = -1;
        private float nextAutoSoundboardRefreshAt = 0f;
        private int lastPlayerCount = -1;
        private float nextVisualRefreshAt = -10f;
        private string lastRefreshedHoverId = "";
        private string lastRefreshedFlashId = "";

        private static readonly string[] SideIds = { "side_0", "side_1", "side_2", "side_3", "side_4", "side_5", "side_6", "side_7" };
        private static readonly string[] ChipIds = { "chip_0", "chip_1", "chip_2", "chip_3", "chip_4", "chip_5", "chip_6", "chip_7" };
        private static readonly string[] CardIds = { "card_0", "card_1", "card_2", "card_3", "card_4", "card_5", "card_6", "card_7" };
        private static readonly string[] DropIds = { "drop_0", "drop_1", "drop_2", "drop_3", "drop_4", "drop_5", "drop_6", "drop_7" };

        private static void SetText(Text t, string s)
        {
            if (t == null) return;
            string v = s ?? "";
            if (!string.Equals(t.text, v, StringComparison.Ordinal))
                t.text = v;
        }

        private static string GetIndexedId(string[] table, int idx, string prefix)
        {
            return (idx >= 0 && idx < table.Length) ? table[idx] : (prefix + idx);
        }

        private DropdownSpec activeDropdown;
        private int dropdownScrollOffset = 0;
        private bool prevStickDown;
        private bool prevStickUp;
        private bool prevStickClick;
        private float nextStickRepeat;
        private float nextListStickScroll;

        // Input / Hover / Drag
        private bool isOpen;
        private bool isPcMode;
        private CursorLockMode savedLockMode;
        private bool savedCursorVisible;
        private bool cursorSaved;
        private bool hasPointer;
        private Vector2 pointerLocal;
        private bool isPointerOverMenu;
        private string hoveredId = "";
        private string lastClickedId = "";
        private float lastClickFlashEnd = -10f;
        private bool draggingMenu;
        private bool draggingWithLeft;
        private Vector3 dragLocalPos;
        private Quaternion dragLocalRot;
        private bool prevTriggerDown;
        private float lastClickTime = -10f;

        // VR pointer visuals (fingertip offset & size)
        private static readonly Vector3 FingerTipLocalOffset = new Vector3(0f, -0.1f, 0f);
        private const float FingerDotScale = 0.01f;
        private GameObject pokeLeft;
        private GameObject pokeRight;
        private LineRenderer menuLaserLine;
        private GameObject menuLaserDot;
        private bool textInputHooked;
        private BotRadarHud radarHud;
        private PipCameraPanel pipCamera;
        private MiniHudBar miniHud;
        private CinematicCameraController cinematicCam;
        private float prevVrHandDist = 1f;
        private float nextClapSummonAt;
        private bool prevLeftGripGesture;
        private float lastLeftGripRiseAt = -10f;

        public bool IsOpen => isOpen;
        public bool IsPcMode => isPcMode;
        public bool IsPointerOverMenu => isPointerOverMenu;
        public bool IsDraggingLeft => draggingMenu && draggingWithLeft;
        public bool IsDraggingRight => draggingMenu && !draggingWithLeft;
        public bool IsDropdownOpen => activeDropdown != null;
        public bool IsKeyboardOpen => activeKeyboard != null;
        public bool IsSearchFocused => isOpen && isPcMode && (searchFocused || ttsInputFocused || activeKeyboard != null);

        public FloatingMenuUI(string baseDir, MenuConfig config, BotBridgeClient bridge, YellowGunLib gun, BananaConsole console = null)
        {
            this.baseDir = baseDir;
            this.config = config;
            this.bridge = bridge;
            this.gun = gun;
            this.console = console;
            uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Font.CreateDynamicFontFromOSFont("Arial", 16);

            BuildCanvas();
            BuildSidebar();
            BuildHeader();
            BuildChips();
            BuildSectionHeader();
            BuildCardViewport();
            BuildDropdownOverlay();
            BuildKeyboardOverlay();
            BuildArcWindows();
            BuildInlineDrawerOverlay();
            BuildVrPointerVisuals();
            BuildPopAudio();
            radarHud = new BotRadarHud(config, bridge);
            pipCamera = new PipCameraPanel(config, bridge);
            miniHud = new MiniHudBar(config, bridge);
            cinematicCam = new CinematicCameraController();

            HookTextInput();
            RebuildFilteredList(resetScroll: true);
            ApplyThemeColors();
            SetVisible(false);
        }

        private void HookTextInput()
        {
            try
            {
                if (!textInputHooked && Keyboard.current != null)
                {
                    Keyboard.current.onTextInput += OnKeyboardTextInput;
                    textInputHooked = true;
                }
            }
            catch { }
        }

        private void UnhookTextInput()
        {
            try
            {
                if (textInputHooked && Keyboard.current != null)
                {
                    Keyboard.current.onTextInput -= OnKeyboardTextInput;
                }
            }
            catch { }
            textInputHooked = false;
        }

        private void OnKeyboardTextInput(char ch)
        {
            if (!isOpen || !isPcMode) return;
            if (BananaKeybinds.IsCapturing) return;
            if (activeKeyboard != null)
            {
                if (ch == '\b') { BackspaceKeyboard(); return; }
                if (ch == '\r' || ch == '\n') { SubmitKeyboard(); return; }
                if (ch == '\x1b' || char.IsControl(ch)) return;
                AppendKeyboardText(ch.ToString());
                return;
            }
            if (ttsInputFocused)
            {
                if (ch == '\b')
                {
                    if (ttsInputText.Length > 0)
                        ttsInputText = ttsInputText.Substring(0, ttsInputText.Length - 1);
                    return;
                }
                if (ch == '\r' || ch == '\n')
                {
                    if (!string.IsNullOrWhiteSpace(ttsInputText))
                    {
                        bridge.SpeakTtsFromMenu(ttsInputText);
                        ttsInputText = "";
                    }
                    return;
                }
                if (ch == '\x1b' || char.IsControl(ch)) return;
                if (ttsInputText.Length < 280)
                    ttsInputText += ch;
                return;
            }

            if (!searchFocused) return;
            if (ch == '\b')
            {
                if (searchQuery.Length > 0)
                {
                    searchQuery = searchQuery.Substring(0, searchQuery.Length - 1);
                    RebuildFilteredList(resetScroll: true);
                }
                return;
            }
            if (ch == '\r' || ch == '\n')
            {
                searchFocused = false;
                return;
            }
            if (ch == '\x1b' || char.IsControl(ch)) return;
            if (searchQuery.Length < 40)
            {
                searchQuery += ch;
                RebuildFilteredList(resetScroll: true);
            }
        }

        public void Toggle() => ToggleVrMenu();

        public void ToggleVrMenu()
        {
            if (isOpen && !isPcMode)
            {
                CloseMenu();
                return;
            }
            isPcMode = false;
            RestoreCursorIfSaved();
            CloseKeyboard();
            searchFocused = false;
            ttsInputFocused = false;
            ConfigureCanvasRenderMode();
            PlaceInFrontOfPlayer();
            menuOpenedAt = Time.realtimeSinceStartup;
            isOpen = true;
            SetVisible(true);
            StartOpenAnimation();
            RebuildFilteredList(resetScroll: false);
            ApplyThemeColors();
        }

        public void TogglePcOverlay()
        {
            if (isOpen && isPcMode)
            {
                CloseMenu();
                return;
            }
            isPcMode = true;
            CloseKeyboard();
            HookTextInput();
            SaveAndUnlockCursor();
            ConfigureCanvasRenderMode();
            menuOpenedAt = Time.realtimeSinceStartup;
            isOpen = true;
            SetVisible(true);
            Canvas.ForceUpdateCanvases();
            StartOpenAnimation();
            HideVrPointerVisuals();
            RebuildFilteredList(resetScroll: false);
            ApplyThemeColors();
        }

        private void CloseMenu()
        {
            BananaKeybinds.CancelCapture();
            CloseKeyboard();
            CloseDropdown();
            searchFocused = false;
            ttsInputFocused = false;
            isOpen = false;
            draggingMenu = false;
            isPointerOverMenu = false;
            RestoreCursorIfSaved();
            HideVrPointerVisuals();
            animOpening = false;
            animClosing = true;
            animElapsed = 0f;
            PlayMenuPopSound(opening: false);
        }

        private void StartOpenAnimation()
        {
            animOpening = true;
            animClosing = false;
            animElapsed = 0f;
            currentAnimScale = 0.94f;
            if (canvasObj != null)
            {
                openTargetPos = canvasObj.transform.position;
                openStartPos = isPcMode ? openTargetPos : (openTargetPos + canvasObj.transform.forward * 0.025f);
                if (!isPcMode) canvasObj.transform.position = openStartPos;
            }
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            ApplyCurrentScale();
            StepArcWindowsLayout();
            PlayMenuPopSound(opening: true);
        }

        private static float GetVrPlayerScale() => BotBridgeClient.GetLocalPlayerScale();

        private void ApplyCurrentScale()
        {
            if (canvasObj == null) return;
            if (isPcMode) UpdatePcOverlayScale();
            else canvasObj.transform.localScale = Vector3.one * (BaseWorldScale * config.GetMenuScale() * currentAnimScale * GetVrPlayerScale());
            StepArcWindowsLayout();
        }

        private static float EvalOpenPopScale(float t)
        {
            float u = 1f - Mathf.Clamp01(t);
            float ease = 1f - u * u * u;
            return Mathf.Lerp(0.94f, 1.0f, ease);
        }

        private void StepMenuAnimation()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (animOpening)
            {
                animElapsed += dt;
                float t = Mathf.Clamp01(animElapsed / OpenAnimDuration);
                currentAnimScale = EvalOpenPopScale(t);
                if (canvasGroup != null) canvasGroup.alpha = Mathf.Clamp01(t * 1.45f);
                if (!isPcMode && canvasObj != null && !draggingMenu)
                {
                    float easePos = 1f - (1f - t) * (1f - t) * (1f - t);
                    canvasObj.transform.position = Vector3.Lerp(openStartPos, openTargetPos, easePos);
                }
                if (t >= 1f)
                {
                    animOpening = false;
                    currentAnimScale = 1f;
                    if (canvasGroup != null) canvasGroup.alpha = 1f;
                    if (!isPcMode && canvasObj != null && !draggingMenu)
                        canvasObj.transform.position = openTargetPos;
                }
                ApplyCurrentScale();
            }
            else if (animClosing)
            {
                animElapsed += dt;
                float t = Mathf.Clamp01(animElapsed / CloseAnimDuration);
                float easeIn = t * t;
                currentAnimScale = Mathf.Lerp(1f, 0.96f, easeIn);
                if (canvasGroup != null) canvasGroup.alpha = 1f - easeIn;
                ApplyCurrentScale();
                if (t >= 1f)
                {
                    animClosing = false;
                    currentAnimScale = 1f;
                    if (canvasGroup != null) canvasGroup.alpha = 1f;
                    SetVisible(false);
                }
            }
        }

        private void BuildPopAudio()
        {
            try
            {
                sfxObj = new GameObject("YellowBotMenu_PopSfx");
                UnityEngine.Object.DontDestroyOnLoad(sfxObj);
                sfxSource = sfxObj.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f; // Crisp 2D UI sound in both VR & PC
                sfxSource.volume = 1f;

                openPopClip = CreatePopClip("YellowBotMenu_OpenPop", duration: 0.12f, fStart: 230f, fEnd: 820f, decay: 34f, harmonic: 0.28f);
                closePopClip = CreatePopClip("YellowBotMenu_ClosePop", duration: 0.085f, fStart: 540f, fEnd: 210f, decay: 44f, harmonic: 0.18f);
            }
            catch { }
        }

        private static AudioClip CreatePopClip(string name, float duration, float fStart, float fEnd, float decay, float harmonic)
        {
            const int sr = 44100;
            int samples = Mathf.Max(256, Mathf.RoundToInt(sr * duration));
            var data = new float[samples];
            double phase = 0.0;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float norm = i / (float)(samples - 1);
                float freq = Mathf.Lerp(fStart, fEnd, Mathf.Pow(norm, 0.65f));
                phase += (Math.PI * 2.0 * freq) / sr;
                float attack = Mathf.Clamp01(t / 0.006f);
                float env = attack * Mathf.Exp(-t * decay);
                float wave = (float)(Math.Sin(phase) + harmonic * Math.Sin(phase * 2.0));
                data[i] = Mathf.Clamp(wave * env * 0.72f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void PlayMenuPopSound(bool opening)
        {
            try
            {
                if (sfxSource == null) return;
                AudioClip clip = opening ? openPopClip : closePopClip;
                if (clip != null) sfxSource.PlayOneShot(clip, opening ? 0.42f : 0.30f);
            }
            catch { }
        }

        private void SaveAndUnlockCursor()
        {
            try
            {
                if (!cursorSaved)
                {
                    savedLockMode = Cursor.lockState;
                    savedCursorVisible = Cursor.visible;
                    cursorSaved = true;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            catch { }
        }

        private void RestoreCursorIfSaved()
        {
            try
            {
                if (cursorSaved)
                {
                    if (!BananaLegsWalkSim.WalkSimLegsEnabled && savedLockMode == CursorLockMode.Locked)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    else
                    {
                        Cursor.lockState = savedLockMode;
                        Cursor.visible = savedCursorVisible;
                    }
                    cursorSaved = false;
                }
            }
            catch { }
        }

        private void ConfigureCanvasRenderMode()
        {
            if (canvas == null || canvasObj == null || canvasRect == null) return;
            if (isPcMode)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 1000;
                canvas.scaleFactor = 1f;
                canvasObj.transform.rotation = Quaternion.identity;
                if (panelRoot != null)
                {
                    panelRoot.anchorMin = new Vector2(0.5f, 0.5f);
                    panelRoot.anchorMax = new Vector2(0.5f, 0.5f);
                    panelRoot.pivot = new Vector2(0.5f, 0.5f);
                    panelRoot.anchoredPosition = Vector2.zero;
                    panelRoot.sizeDelta = new Vector2(CanvasW, CanvasH);
                    panelRoot.localRotation = Quaternion.identity;
                }
                UpdatePcOverlayScale();
                if (worldBackingCube != null) worldBackingCube.SetActive(false);
                if (backsideRoot != null) backsideRoot.SetActive(false);
            }
            else
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 500;
                canvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                canvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                canvasRect.pivot = new Vector2(0.5f, 0.5f);
                canvasRect.sizeDelta = new Vector2(CanvasW, CanvasH);
                canvasObj.transform.localScale = Vector3.one * (BaseWorldScale * config.GetMenuScale() * currentAnimScale * GetVrPlayerScale());
                if (panelRoot != null)
                {
                    panelRoot.anchorMin = new Vector2(0.5f, 0.5f);
                    panelRoot.anchorMax = new Vector2(0.5f, 0.5f);
                    panelRoot.pivot = new Vector2(0.5f, 0.5f);
                    panelRoot.anchoredPosition = Vector2.zero;
                    panelRoot.sizeDelta = new Vector2(CanvasW, CanvasH);
                    panelRoot.localRotation = Quaternion.identity;
                    panelRoot.localScale = Vector3.one;
                }
                if (worldBackingCube != null) worldBackingCube.SetActive(true);
                UpdateBacksideVisibility();
            }
            ConfigureKeyboardRenderMode();
            ConfigureArcWindowsRenderMode();
        }

        private void ConfigureKeyboardRenderMode()
        {
            if (keyboardCanvas == null || keyboardRoot == null || keyboardCanvasRect == null || keyboardPanelRect == null) return;
            if (isPcMode)
            {
                keyboardCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                keyboardCanvas.sortingOrder = 1010;
                keyboardCanvas.scaleFactor = 1f;
                keyboardRoot.transform.rotation = Quaternion.identity;
                if (keyboardBackCube != null) keyboardBackCube.SetActive(false);
                UpdatePcKeyboardLayout();
            }
            else
            {
                keyboardCanvas.renderMode = RenderMode.WorldSpace;
                keyboardCanvas.sortingOrder = 510;
                keyboardCanvasRect.anchorMin = new Vector2(0.5f, 0.5f);
                keyboardCanvasRect.anchorMax = new Vector2(0.5f, 0.5f);
                keyboardCanvasRect.pivot = new Vector2(0.5f, 0.5f);
                keyboardCanvasRect.sizeDelta = new Vector2(KeyboardW, KeyboardH);
                keyboardPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                keyboardPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                keyboardPanelRect.pivot = new Vector2(0.5f, 0.5f);
                keyboardPanelRect.anchoredPosition = Vector2.zero;
                keyboardPanelRect.sizeDelta = new Vector2(KeyboardW, KeyboardH);
                keyboardPanelRect.localScale = Vector3.one;
                if (keyboardBackCube != null) keyboardBackCube.SetActive(true);
            }
        }

        private void GetPulledOutVrPose(out Vector3 targetPos, out Quaternion targetRot, out float targetScale)
        {
            float pScale = GetVrPlayerScale();

            float ms = Mathf.Clamp(config.GetMenuScale(), 0.85f, 1.20f);
            Transform head = GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);

            if (head != null)
            {
                Vector3 fwd = head.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                else fwd.Normalize();

                float typingY = head.position.y - 0.24f * pScale;
                float reachDist = 0.44f * pScale;
                targetPos = new Vector3(head.position.x, typingY, head.position.z) + fwd * reachDist;
                targetRot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(30f, 0f, 0f);
                targetScale = BaseWorldScale * ms * 0.90f * pScale;
                return;
            }

            if (canvasObj == null)
            {
                targetPos = Vector3.zero;
                targetRot = Quaternion.identity;
                targetScale = BaseWorldScale * ms * 0.90f * pScale;
                return;
            }
            // Fallback relative to menu tablet when no head/camera transform is available.
            targetPos = canvasObj.transform.position
                - canvasObj.transform.forward * (0.24f * ms * pScale)
                - canvasObj.transform.up * (0.28f * ms * pScale);
            targetRot = canvasObj.transform.rotation * Quaternion.Euler(30f, 0f, 0f);
            targetScale = BaseWorldScale * ms * 0.90f * pScale;
        }

        private void UpdatePcKeyboardLayout()
        {
            if (!isPcMode || keyboardPanelRect == null || activeKeyboard == null) return;
            float viewW = (keyboardCanvas != null && keyboardCanvas.pixelRect.width > 1f) ? keyboardCanvas.pixelRect.width : Screen.width;
            float viewH = (keyboardCanvas != null && keyboardCanvas.pixelRect.height > 1f) ? keyboardCanvas.pixelRect.height : Screen.height;
            float animScale = 1f;
            if (keyboardAnimatingIn)
            {
                float t = Mathf.Clamp01(keyboardAnimElapsed / 0.18f);
                animScale = EvalOpenPopScale(t);
            }
            float sx = (viewW * 0.86f) / KeyboardW;
            float sy = (viewH * 0.44f) / KeyboardH;
            float sc = Mathf.Clamp(Mathf.Min(sx, sy), 0.42f, 1.02f) * animScale;
            keyboardPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
            keyboardPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
            keyboardPanelRect.pivot = new Vector2(0.5f, 0.5f);
            keyboardPanelRect.sizeDelta = new Vector2(KeyboardW, KeyboardH);
            keyboardPanelRect.localScale = Vector3.one * sc;
            keyboardPanelRect.anchoredPosition = new Vector2(0f, -viewH * 0.24f);
        }

        private void StepKeyboardAnimation()
        {
            if (activeKeyboard == null || keyboardRoot == null || !keyboardRoot.activeSelf) return;
            const float animDur = 0.18f;
            float animScale = 1f;
            float alpha = 1f;
            if (keyboardAnimatingIn)
            {
                keyboardAnimElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(keyboardAnimElapsed / animDur);
                animScale = EvalOpenPopScale(t);
                alpha = Mathf.Clamp01(t * 1.4f);
                if (t >= 1f)
                {
                    keyboardAnimatingIn = false;
                    animScale = 1f;
                    alpha = 1f;
                }
            }
            if (keyboardCanvasGroup != null) keyboardCanvasGroup.alpha = alpha;

            if (isPcMode)
            {
                UpdatePcKeyboardLayout();
                return;
            }

            GetPulledOutVrPose(out Vector3 freshPos, out Quaternion freshRot, out float tgtScale);
            if (!kbHasAnchor)
            {
                kbAnchorPos = freshPos;
                kbAnchorRot = freshRot;
                kbHasAnchor = true;
            }
            else if (!keyboardDetached && !draggingKeyboard)
            {
                Transform head = GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                    ? GorillaTagger.Instance.headCollider.transform
                    : (Camera.main != null ? Camera.main.transform : null);
                if (head != null)
                {
                    float pScale = GetVrPlayerScale();
                    float dx = head.position.x - kbAnchorPos.x;
                    float dz = head.position.z - kbAnchorPos.z;
                    float horizDistSq = dx * dx + dz * dz;
                    float maxDist = 1.05f * pScale;
                    float dy = Mathf.Abs((head.position.y - 0.24f * pScale) - kbAnchorPos.y);
                    if (horizDistSq > maxDist * maxDist || dy > 0.55f * pScale)
                    {
                        kbAnchorPos = freshPos;
                        kbAnchorRot = freshRot;
                    }
                }
            }

            Vector3 tgtPos = kbAnchorPos;
            Quaternion tgtRot = kbAnchorRot;
            if (keyboardAnimatingIn && !keyboardDetached && !draggingKeyboard)
            {
                float t = Mathf.Clamp01(keyboardAnimElapsed / animDur);
                float ease = 1f - (1f - t) * (1f - t);
                Vector3 startPos = (canvasObj != null && canvasObj.activeSelf)
                    ? Vector3.Lerp(canvasObj.transform.position, tgtPos, 0.35f)
                    : (tgtPos + Vector3.up * 0.06f);
                keyboardRoot.transform.position = Vector3.LerpUnclamped(startPos, tgtPos, ease);
                keyboardRoot.transform.rotation = tgtRot;
                keyboardRoot.transform.localScale = Vector3.one * (tgtScale * animScale);
            }
            else if (!keyboardDetached && !draggingKeyboard)
            {
                keyboardRoot.transform.position = Vector3.Lerp(keyboardRoot.transform.position, tgtPos, Time.deltaTime * 10f);
                keyboardRoot.transform.rotation = Quaternion.Slerp(keyboardRoot.transform.rotation, tgtRot, Time.deltaTime * 10f);
                keyboardRoot.transform.localScale = Vector3.one * (tgtScale * animScale);
            }
            else
            {
                keyboardRoot.transform.localScale = Vector3.one * tgtScale;
            }
        }

        private void UpdatePcOverlayScale()
        {
            if (!isPcMode || panelRoot == null) return;
            float viewW = (canvas != null && canvas.pixelRect.width > 1f) ? canvas.pixelRect.width : Screen.width;
            float viewH = (canvas != null && canvas.pixelRect.height > 1f) ? canvas.pixelRect.height : Screen.height;
            bool hasLeft = IsLeftWingActive();
            bool hasRight = IsRightWingActive();
            float gap = 24f;
            float totalW = CanvasW
                + (hasLeft ? (LeftWingW + gap) : 0f)
                + (hasRight ? (RightWingW + gap) : 0f);
            float sx = (viewW * 0.94f) / totalW;
            if (activeKeyboard != null)
            {
                float sy = (viewH * 0.56f) / CanvasH;
                float scale = Mathf.Clamp(Mathf.Min(sx, sy), 0.30f, 1.05f) * config.GetMenuScale() * currentAnimScale;
                float centerOffset = ((hasLeft ? (LeftWingW + gap) : 0f) - (hasRight ? (RightWingW + gap) : 0f)) * 0.5f * scale;
                panelRoot.localScale = Vector3.one * scale;
                panelRoot.anchoredPosition = new Vector2(centerOffset, viewH * 0.14f);
                panelRoot.sizeDelta = new Vector2(CanvasW, CanvasH);
            }
            else
            {
                float sy = (viewH * 0.88f) / CanvasH;
                float scale = Mathf.Clamp(Mathf.Min(sx, sy), 0.34f, 1.35f) * config.GetMenuScale() * currentAnimScale;
                float centerOffset = ((hasLeft ? (LeftWingW + gap) : 0f) - (hasRight ? (RightWingW + gap) : 0f)) * 0.5f * scale;
                panelRoot.localScale = Vector3.one * scale;
                panelRoot.anchoredPosition = new Vector2(centerOffset, 0f);
                panelRoot.sizeDelta = new Vector2(CanvasW, CanvasH);
            }
            UpdatePcArcWindowsLayout();
        }

        private void SetVisible(bool show)
        {
            if (canvasObj != null) canvasObj.SetActive(show);
            if (!show && keyboardRoot != null) keyboardRoot.SetActive(false);
            bool showBack = show && !isPcMode;
            if (worldBackingCube != null) worldBackingCube.SetActive(showBack);
            SetArcWindowsVisible(show);
            UpdateBacksideVisibility();
        }

        private void UpdateBacksideVisibility()
        {
            if (backsideRoot == null) return;
            bool showBack = !isPcMode && (isOpen || animClosing) && canvasObj != null;
            if (backsideRoot.activeSelf != showBack)
            {
                backsideRoot.SetActive(showBack);
                if (showBack) backsideRoot.transform.SetAsLastSibling();
            }
        }

        private void PlaceInFrontOfPlayer()
        {
            Transform head = GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return;

            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            else fwd.Normalize();

            float pScale = GetVrPlayerScale();
            canvasObj.transform.position = head.position + fwd * (0.78f * pScale) - Vector3.up * (0.06f * pScale);
            canvasObj.transform.rotation = Quaternion.LookRotation(canvasObj.transform.position - head.position, Vector3.up);
            canvasObj.transform.localScale = Vector3.one * (BaseWorldScale * config.GetMenuScale() * currentAnimScale * pScale);
        }

        // UI Construction (Frosted Glass Reference Layout)

        private void BuildCanvas()
        {
            canvasObj = new GameObject("YellowBotMenu_GlassCanvas");
            UnityEngine.Object.DontDestroyOnLoad(canvasObj);
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 500;
            canvasGroup = canvasObj.AddComponent<CanvasGroup>();
            canvasRect = canvasObj.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(CanvasW, CanvasH);
            canvasObj.transform.localScale = Vector3.one * BaseWorldScale;

            // Thick opaque solid core inset behind z=0 UI so sharp corners never poke past rounded borders
            worldBackingCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            worldBackingCube.name = "YellowBotMenu_VRBack";
            worldBackingCube.transform.SetParent(canvasObj.transform, false);
            worldBackingCube.transform.localPosition = new Vector3(0f, 0f, 5.5f);
            worldBackingCube.transform.localScale = new Vector3(CanvasW - 30f, CanvasH - 30f, 5f);
            var col = worldBackingCube.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("GorillaTag/UberShader") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var mr = worldBackingCube.GetComponent<Renderer>();
            if (mr != null && shader != null)
            {
                mr.material = new Material(shader) { color = new Color(0.11f, 0.09f, 0.16f, 1f), renderQueue = 2000 };
            }

            // Styled double-sided rear panel facing outward from back of tablet
            backsideRoot = new GameObject("YellowBotMenu_Backside");
            var backRt = backsideRoot.AddComponent<RectTransform>();
            backRt.SetParent(canvasRect, false);
            backRt.anchorMin = new Vector2(0.5f, 0.5f);
            backRt.anchorMax = new Vector2(0.5f, 0.5f);
            backRt.pivot = new Vector2(0.5f, 0.5f);
            backRt.sizeDelta = new Vector2(CanvasW, CanvasH);
            backRt.localPosition = new Vector3(0f, 0f, 12.5f);
            backRt.localRotation = Quaternion.Euler(0f, 180f, 0f);
            backRt.localScale = Vector3.one;

            backsideBg = backsideRoot.AddComponent<Image>();
            backsideBg.sprite = MenuSprites.GetRoundFill(16);
            backsideBg.type = Image.Type.Sliced;
            backsideBg.raycastTarget = false;

            var bbObj = CreateUiObject("BackBorder", backRt, Vector2.zero, new Vector2(CanvasW, CanvasH));
            backsideBorder = bbObj.AddComponent<Image>();
            backsideBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            backsideBorder.type = Image.Type.Sliced;
            backsideBorder.raycastTarget = false;
            backsideBorder.enabled = false;

            backsideTitle = CreateText("BackTitle", backRt, new Vector2(0f, 42f), new Vector2(560f, 64f), "Banana Botter", 40, FontStyle.Bold, TextAnchor.MiddleCenter);
            var barObj = CreateUiObject("BackAccentBar", backRt, new Vector2(0f, -4f), new Vector2(180f, 4f));
            backsideAccentBar = barObj.AddComponent<Image>();
            backsideAccentBar.sprite = MenuSprites.GetRoundFill(2);
            backsideAccentBar.type = Image.Type.Sliced;
            backsideAccentBar.raycastTarget = false;
            backsideSub = CreateText("BackSub", backRt, new Vector2(0f, -54f), new Vector2(460f, 64f), "by\nBananaBoy/Banana", 19, FontStyle.Normal, TextAnchor.MiddleCenter);
            backsideSub.verticalOverflow = VerticalWrapMode.Overflow;
            backsideRoot.SetActive(false);

            var panelGo = CreateUiObject("PanelRoot", canvasRect, Vector2.zero, new Vector2(CanvasW, CanvasH));
            panelRoot = panelGo.GetComponent<RectTransform>();
            panelRoot.anchorMin = new Vector2(0.5f, 0.5f);
            panelRoot.anchorMax = new Vector2(0.5f, 0.5f);
            panelRoot.pivot = new Vector2(0.5f, 0.5f);
            panelRoot.anchoredPosition = Vector2.zero;
            panelRoot.sizeDelta = new Vector2(CanvasW, CanvasH);
            panelRoot.localScale = Vector3.one;

            windowBg = panelGo.AddComponent<Image>();
            windowBg.sprite = MenuSprites.GetRoundFill(16);
            windowBg.type = Image.Type.Sliced;
            windowBg.raycastTarget = false;

            var backdropObj = CreateUiObject("WindowBackdrop", panelRoot, Vector2.zero, new Vector2(CanvasW, CanvasH));
            windowBackdropImg = backdropObj.AddComponent<Image>();
            windowBackdropImg.type = Image.Type.Simple;
            windowBackdropImg.preserveAspect = false;
            windowBackdropImg.raycastTarget = false;
            windowBackdropImg.enabled = false;

            var sideObj = CreateUiObject("SidebarBg", panelRoot, new Vector2(-CanvasW * 0.5f + 48f, 0f), new Vector2(78f, CanvasH - 28f));
            sidebarBg = sideObj.AddComponent<Image>();
            sidebarBg.sprite = MenuSprites.GetRoundFill(10);
            sidebarBg.type = Image.Type.Sliced;
            sidebarBg.raycastTarget = false;

            var borderObj = CreateUiObject("WindowBorder", panelRoot, Vector2.zero, new Vector2(CanvasW, CanvasH));
            windowBorder = borderObj.AddComponent<Image>();
            windowBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            windowBorder.type = Image.Type.Sliced;
            windowBorder.raycastTarget = false;
            windowBorder.enabled = false;

            footerHintText = CreateText("FooterHint", panelRoot, new Vector2(-124f, -CanvasH * 0.5f + 16f), new Vector2(475f, 20f),
                "Right stick: Scroll  ·  Grip: Move  ·  Trigger: Click  ·  Stick: Drive",
                12, FontStyle.Normal, TextAnchor.MiddleLeft);

            var pguGo = CreateUiObject("ScrollPgUpBtn", panelRoot, new Vector2(CanvasW * 0.5f - 232f, -CanvasH * 0.5f + 16f), new Vector2(56f, 22f));
            scrollPgUpRect = pguGo.GetComponent<RectTransform>();
            scrollPgUpBg = pguGo.AddComponent<Image>();
            scrollPgUpBg.sprite = MenuSprites.GetRoundFill(8);
            scrollPgUpBg.type = Image.Type.Sliced;
            scrollPgUpBg.raycastTarget = false;
            scrollPgUpText = CreateText("Text", scrollPgUpRect, Vector2.zero, new Vector2(50f, 20f), "PgUp", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            var pgdGo = CreateUiObject("ScrollPgDnBtn", panelRoot, new Vector2(CanvasW * 0.5f - 170f, -CanvasH * 0.5f + 16f), new Vector2(56f, 22f));
            scrollPgDnRect = pgdGo.GetComponent<RectTransform>();
            scrollPgDnBg = pgdGo.AddComponent<Image>();
            scrollPgDnBg.sprite = MenuSprites.GetRoundFill(8);
            scrollPgDnBg.type = Image.Type.Sliced;
            scrollPgDnBg.raycastTarget = false;
            scrollPgDnText = CreateText("Text", scrollPgDnRect, Vector2.zero, new Vector2(50f, 20f), "PgDn", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            var topGo = CreateUiObject("ScrollTopBtn", panelRoot, new Vector2(CanvasW * 0.5f - 108f, -CanvasH * 0.5f + 16f), new Vector2(56f, 22f));
            scrollTopRect = topGo.GetComponent<RectTransform>();
            scrollTopBg = topGo.AddComponent<Image>();
            scrollTopBg.sprite = MenuSprites.GetRoundFill(8);
            scrollTopBg.type = Image.Type.Sliced;
            scrollTopBg.raycastTarget = false;
            var topBdr = CreateUiObject("Border", scrollTopRect, Vector2.zero, new Vector2(56f, 22f));
            scrollTopBorder = topBdr.AddComponent<Image>();
            scrollTopBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            scrollTopBorder.type = Image.Type.Sliced;
            scrollTopBorder.raycastTarget = false;
            scrollTopBorder.enabled = false;
            scrollTopText = CreateText("Text", scrollTopRect, Vector2.zero, new Vector2(50f, 20f), "Top", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            var botGo = CreateUiObject("ScrollBotBtn", panelRoot, new Vector2(CanvasW * 0.5f - 42f, -CanvasH * 0.5f + 16f), new Vector2(62f, 22f));
            scrollBotRect = botGo.GetComponent<RectTransform>();
            scrollBotBg = botGo.AddComponent<Image>();
            scrollBotBg.sprite = MenuSprites.GetRoundFill(8);
            scrollBotBg.type = Image.Type.Sliced;
            scrollBotBg.raycastTarget = false;
            var botBdr = CreateUiObject("Border", scrollBotRect, Vector2.zero, new Vector2(62f, 22f));
            scrollBotBorder = botBdr.AddComponent<Image>();
            scrollBotBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            scrollBotBorder.type = Image.Type.Sliced;
            scrollBotBorder.raycastTarget = false;
            scrollBotBorder.enabled = false;
            scrollBotText = CreateText("Text", scrollBotRect, Vector2.zero, new Vector2(56f, 20f), "Bottom", 11, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private void BuildSidebar()
        {
            (SidebarTab tab, string label)[] tabs =
            {
                (SidebarTab.Home, "Home"),
                (SidebarTab.Bots, "Bots"),
                (SidebarTab.Poses, "Poses"),
                (SidebarTab.Players, "Players"),
                (SidebarTab.Emotes, "Emotes"),
                (SidebarTab.Sounds, "Sounds"),
                (SidebarTab.Admin, "Admin"),
                (SidebarTab.Beta, "Beta")
            };

            const float startY = 196f;
            const float stepY = 64f;
            const float x = -CanvasW * 0.5f + 48f;
            sidebarBtns.Clear();

            for (int i = 0; i < tabs.Length; i++)
            {
                var go = CreateUiObject($"SideTab_{tabs[i].label}", panelRoot, new Vector2(x, startY - i * stepY), new Vector2(66f, 54f));
                var rt = go.GetComponent<RectTransform>();
                var bg = go.AddComponent<Image>();
                bg.sprite = MenuSprites.GetRoundFill(8);
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;

                var bdrObj = CreateUiObject("Border", rt, Vector2.zero, new Vector2(66f, 54f));
                var bdr = bdrObj.AddComponent<Image>();
                bdr.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
                bdr.type = Image.Type.Sliced;
                bdr.raycastTarget = false;
                bdr.enabled = false;

                var lbl = CreateText("Text", rt, Vector2.zero, new Vector2(62f, 26f), tabs[i].label, 12, FontStyle.Normal, TextAnchor.MiddleCenter);

                var badgeGo = CreateUiObject("Badge", rt, new Vector2(27f, 19f), new Vector2(17f, 17f));
                var badgeBg = badgeGo.AddComponent<Image>();
                badgeBg.sprite = MenuSprites.Circle;
                badgeBg.raycastTarget = false;
                var badgeTxt = CreateText("BadgeTxt", badgeBg.rectTransform, Vector2.zero, new Vector2(17f, 17f), "", 9, FontStyle.Bold, TextAnchor.MiddleCenter);
                badgeBg.enabled = false;
                badgeTxt.enabled = false;

                sidebarBtns.Add(new SidebarBtnUi
                {
                    Tab = tabs[i].tab,
                    Rect = rt,
                    Bg = bg,
                    Border = bdr,
                    Label = lbl,
                    BadgeBg = badgeBg,
                    BadgeText = badgeTxt
                });
            }
            RefreshSidebarLayout();
        }

        private void RefreshSidebarLayout()
        {
            bool isAdmin = BananaConsole.IsLocalAdmin;
            bool isBeta = BananaConsole.IsLocalBetaUser;
            if ((!isAdmin && activeTab == SidebarTab.Admin) || (!isBeta && activeTab == SidebarTab.Beta))
            {
                activeTab = SidebarTab.Bots;
                activeFilterIdx = 0;
                searchQuery = "";
                RebuildFilteredList(resetScroll: true);
            }
            int visibleCount = 6 + (isAdmin ? 1 : 0) + (isBeta ? 1 : 0);
            float startY = visibleCount >= 8 ? 210f : (visibleCount == 7 ? 196f : 186f);
            float stepY = visibleCount >= 8 ? 59f : (visibleCount == 7 ? 64f : 70f);
            float btnH = visibleCount >= 8 ? 48f : (visibleCount == 7 ? 54f : 58f);
            float x = -CanvasW * 0.5f + 48f;
            int visIdx = 0;
            for (int i = 0; i < sidebarBtns.Count; i++)
            {
                var sb = sidebarBtns[i];
                bool show = (sb.Tab != SidebarTab.Admin || isAdmin) && (sb.Tab != SidebarTab.Beta || isBeta);
                if (sb.Rect.gameObject.activeSelf != show) sb.Rect.gameObject.SetActive(show);
                if (!show) continue;
                sb.Rect.anchoredPosition = new Vector2(x, startY - visIdx * stepY);
                sb.Rect.sizeDelta = new Vector2(66f, btnH);
                sb.Border.rectTransform.sizeDelta = new Vector2(66f, btnH);
                sb.BadgeBg.rectTransform.anchoredPosition = new Vector2(27f, btnH * 0.5f - 6f);
                visIdx++;
            }
        }

        private void BuildHeader()
        {
            var searchGo = CreateUiObject("SearchBar", panelRoot, new Vector2(-131.5f, 240f), new Vector2(437f, 40f));
            searchRect = searchGo.GetComponent<RectTransform>();
            searchBg = searchGo.AddComponent<Image>();
            searchBg.sprite = MenuSprites.GetRoundFill(8);
            searchBg.type = Image.Type.Sliced;
            searchBg.raycastTarget = false;

            var sbObj = CreateUiObject("SearchBorder", searchRect, Vector2.zero, new Vector2(437f, 40f));
            searchBorder = sbObj.AddComponent<Image>();
            searchBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            searchBorder.type = Image.Type.Sliced;
            searchBorder.raycastTarget = false;

            searchText = CreateText("SearchText", searchRect, new Vector2(-14f, 0f), new Vector2(374f, 34f),
                "Search features", 14, FontStyle.Normal, TextAnchor.MiddleLeft);

            var clrGo = CreateUiObject("SearchClear", searchRect, new Vector2(196f, 0f), new Vector2(30f, 30f));
            searchClearRect = clrGo.GetComponent<RectTransform>();
            searchClearText = clrGo.AddComponent<Text>();
            searchClearText.font = uiFont;
            searchClearText.fontSize = 15;
            searchClearText.fontStyle = FontStyle.Normal;
            searchClearText.alignment = TextAnchor.MiddleCenter;
            searchClearText.text = "x";
            searchClearText.raycastTarget = false;

            var popGo = CreateUiObject("PopOutTabBtn", panelRoot, new Vector2(151f, 240f), new Vector2(110f, 40f));
            popOutBtnRect = popGo.GetComponent<RectTransform>();
            popOutBtnBg = popGo.AddComponent<Image>();
            popOutBtnBg.sprite = MenuSprites.GetRoundFill(8);
            popOutBtnBg.type = Image.Type.Sliced;
            popOutBtnBg.raycastTarget = false;

            var popBdrGo = CreateUiObject("Border", popOutBtnRect, Vector2.zero, new Vector2(110f, 40f));
            popOutBtnBorder = popBdrGo.AddComponent<Image>();
            popOutBtnBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            popOutBtnBorder.type = Image.Type.Sliced;
            popOutBtnBorder.raycastTarget = false;
            popOutBtnBorder.enabled = false;

            popOutBtnText = CreateText("PopOutText", popOutBtnRect, Vector2.zero, new Vector2(100f, 32f),
                "Pop Out Tab", 12, FontStyle.Normal, TextAnchor.MiddleCenter);

            var statusGo = CreateUiObject("StatusPill", panelRoot, new Vector2(305f, 240f), new Vector2(180f, 40f));
            statusPillRect = statusGo.GetComponent<RectTransform>();
            statusPillBg = statusGo.AddComponent<Image>();
            statusPillBg.sprite = MenuSprites.GetRoundFill(8);
            statusPillBg.type = Image.Type.Sliced;
            statusPillBg.raycastTarget = false;

            var spBdrGo = CreateUiObject("Border", statusPillRect, Vector2.zero, new Vector2(180f, 40f));
            statusPillBorder = spBdrGo.AddComponent<Image>();
            statusPillBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            statusPillBorder.type = Image.Type.Sliced;
            statusPillBorder.raycastTarget = false;
            statusPillBorder.enabled = false;

            var dotGo = CreateUiObject("StatusDot", statusPillRect, new Vector2(-70f, 0f), new Vector2(8f, 8f));
            statusDot = dotGo.AddComponent<Image>();
            statusDot.sprite = MenuSprites.Circle;
            statusDot.raycastTarget = false;

            statusPillText = CreateText("StatusText", statusPillRect, new Vector2(10f, 0f), new Vector2(144f, 32f),
                "Offline", 13, FontStyle.Normal, TextAnchor.MiddleLeft);

            var gearGo = CreateUiObject("SetupGearBtn", panelRoot, new Vector2(424f, 240f), new Vector2(40f, 40f));
            setupGearRect = gearGo.GetComponent<RectTransform>();
            setupGearBg = gearGo.AddComponent<Image>();
            setupGearBg.sprite = MenuSprites.GetRoundFill(8);
            setupGearBg.type = Image.Type.Sliced;
            setupGearBg.raycastTarget = false;

            var gearBdrGo = CreateUiObject("Border", setupGearRect, Vector2.zero, new Vector2(40f, 40f));
            setupGearBorder = gearBdrGo.AddComponent<Image>();
            setupGearBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            setupGearBorder.type = Image.Type.Sliced;
            setupGearBorder.raycastTarget = false;
            setupGearBorder.enabled = false;

            var gearIcoGo = CreateUiObject("GearIcon", setupGearRect, Vector2.zero, new Vector2(22f, 22f));
            setupGearIcon = gearIcoGo.AddComponent<Image>();
            setupGearIcon.sprite = MenuSprites.Gear;
            setupGearIcon.raycastTarget = false;
        }

        private void BuildChips()
        {
            chipBtns.Clear();
            const float chipH = 28f;
            for (int i = 0; i < MaxChips; i++)
            {
                var go = CreateUiObject($"Chip_{i}", panelRoot, Vector2.zero, new Vector2(92f, chipH));
                var rt = go.GetComponent<RectTransform>();
                var bg = go.AddComponent<Image>();
                bg.sprite = MenuSprites.GetRoundFill(8);
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;

                var cbGo = CreateUiObject("Border", rt, Vector2.zero, new Vector2(92f, chipH));
                var cb = cbGo.AddComponent<Image>();
                cb.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
                cb.type = Image.Type.Sliced;
                cb.raycastTarget = false;
                cb.enabled = false;

                var lbl = CreateText("Text", rt, Vector2.zero, new Vector2(84f, chipH - 2f), "", 12, FontStyle.Normal, TextAnchor.MiddleCenter);
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 9;
                lbl.resizeTextMaxSize = 12;

                chipBtns.Add(new ChipBtnUi { Index = i, Rect = rt, Bg = bg, Border = cb, Label = lbl });
            }
        }

        private void BuildSectionHeader()
        {
            sectionTitleText = CreateText("SectionTitle", panelRoot, new Vector2(-120f, 166f), new Vector2(460f, 24f),
                "All  0 features", 14, FontStyle.Bold, TextAnchor.MiddleLeft);

            var saGo = CreateUiObject("ShowAllPill", panelRoot, new Vector2(362f, 166f), new Vector2(166f, 28f));
            showAllRect = saGo.GetComponent<RectTransform>();
            showAllBg = saGo.AddComponent<Image>();
            showAllBg.sprite = MenuSprites.GetRoundFill(8);
            showAllBg.type = Image.Type.Sliced;
            showAllBg.raycastTarget = false;

            var saBdrGo = CreateUiObject("Border", showAllRect, Vector2.zero, new Vector2(166f, 28f));
            showAllBorder = saBdrGo.AddComponent<Image>();
            showAllBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            showAllBorder.type = Image.Type.Sliced;
            showAllBorder.raycastTarget = false;
            showAllBorder.enabled = false;

            showAllText = CreateText("Text", showAllRect, Vector2.zero, new Vector2(154f, 24f), "Show All", 12, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private void BuildCardViewport()
        {
            cardRows.Clear();
            for (int i = 0; i < VisibleCards; i++)
            {
                var go = CreateUiObject($"Card_{i}", panelRoot, new Vector2(CardStartX, CardFirstY - i * CardStep), new Vector2(CardW, CardH));
                var rt = go.GetComponent<RectTransform>();

                var bg = go.AddComponent<Image>();
                bg.sprite = MenuSprites.GetRoundFill(10);
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;

                var bdrObj = CreateUiObject("Border", rt, Vector2.zero, new Vector2(CardW, CardH));
                var bdr = bdrObj.AddComponent<Image>();
                bdr.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                bdr.type = Image.Type.Sliced;
                bdr.raycastTarget = false;
                bdr.enabled = false;

                var avObj = CreateUiObject("Avatar", rt, new Vector2(-CardW * 0.5f + 24f, 0f), new Vector2(30f, 30f));
                var avBg = avObj.AddComponent<Image>();
                avBg.sprite = MenuSprites.GetRoundFill(8);
                avBg.type = Image.Type.Sliced;
                avBg.raycastTarget = false;
                var avTxt = CreateText("Init", avBg.rectTransform, Vector2.zero, new Vector2(28f, 28f), "B", 13, FontStyle.Bold, TextAnchor.MiddleCenter);
                avTxt.color = Color.white;

                var titleTxt = CreateText("Title", rt, new Vector2(-CardW * 0.5f + 164f, 0f), new Vector2(228f, 30f), "", 14, FontStyle.Bold, TextAnchor.MiddleLeft);
                titleTxt.resizeTextForBestFit = true;
                titleTxt.resizeTextMinSize = 11;
                titleTxt.resizeTextMaxSize = 14;

                var catObj = CreateUiObject("CatPill", rt, new Vector2(-68f, 0f), new Vector2(78f, 20f));
                var catBg = catObj.AddComponent<Image>();
                catBg.sprite = MenuSprites.GetRoundFill(6);
                catBg.type = Image.Type.Sliced;
                catBg.raycastTarget = false;
                var catTxt = CreateText("CatTxt", catBg.rectTransform, Vector2.zero, new Vector2(70f, 18f), "", 10, FontStyle.Normal, TextAnchor.MiddleCenter);
                catTxt.resizeTextForBestFit = true;
                catTxt.resizeTextMinSize = 8;
                catTxt.resizeTextMaxSize = 10;

                var statusTxt = CreateText("Status", rt, new Vector2(86f, 0f), new Vector2(208f, 26f), "", 12, FontStyle.Normal, TextAnchor.MiddleLeft);
                statusTxt.resizeTextForBestFit = true;
                statusTxt.resizeTextMinSize = 9;
                statusTxt.resizeTextMaxSize = 12;

                var starGo = CreateUiObject("StarHit", rt, new Vector2(CardW * 0.5f - 146f, 0f), new Vector2(30f, 34f));
                var starHit = starGo.GetComponent<RectTransform>();
                var starTxt = starGo.AddComponent<Text>();
                starTxt.font = uiFont;
                starTxt.fontSize = 17;
                starTxt.alignment = TextAnchor.MiddleCenter;
                starTxt.text = "★";
                starTxt.raycastTarget = false;

                var optGo = CreateUiObject("OptHit", rt, new Vector2(CardW * 0.5f - 108f, 0f), new Vector2(32f, 34f));
                var optHit = optGo.GetComponent<RectTransform>();
                var optTxt = optGo.AddComponent<Text>();
                optTxt.font = uiFont;
                optTxt.fontSize = 18;
                optTxt.fontStyle = FontStyle.Bold;
                optTxt.alignment = TextAnchor.MiddleCenter;
                optTxt.text = "≡";
                optTxt.raycastTarget = false;

                var togGo = CreateUiObject("ToggleHit", rt, new Vector2(CardW * 0.5f - 44f, 0f), new Vector2(58f, 34f));
                var togHit = togGo.GetComponent<RectTransform>();

                var trkGo = CreateUiObject("ToggleTrack", togHit, Vector2.zero, new Vector2(46f, 24f));
                var trkBg = trkGo.AddComponent<Image>();
                trkBg.sprite = MenuSprites.GetRoundFill(12);
                trkBg.type = Image.Type.Sliced;
                trkBg.raycastTarget = false;

                var knobGo = CreateUiObject("Knob", trkBg.rectTransform, new Vector2(-11f, 0f), new Vector2(18f, 18f));
                var knobImg = knobGo.AddComponent<Image>();
                knobImg.sprite = MenuSprites.Circle;
                knobImg.raycastTarget = false;

                var actTxt = CreateText("ActTxt", trkBg.rectTransform, Vector2.zero, new Vector2(48f, 22f), "", 10, FontStyle.Bold, TextAnchor.MiddleCenter);
                actTxt.resizeTextForBestFit = true;
                actTxt.resizeTextMinSize = 8;
                actTxt.resizeTextMaxSize = 11;

                cardRows.Add(new CardRowUi
                {
                    Root = go,
                    Rect = rt,
                    Bg = bg,
                    Border = bdr,
                    AvatarBg = avBg,
                    AvatarText = avTxt,
                    TitleText = titleTxt,
                    CatBg = catBg,
                    CatText = catTxt,
                    StatusText = statusTxt,
                    StarHit = starHit,
                    StarText = starTxt,
                    OptHit = optHit,
                    OptText = optTxt,
                    ToggleHit = togHit,
                    ToggleTrack = trkBg,
                    ToggleKnob = knobImg,
                    ActionPillText = actTxt
                });
            }

            // Minimal right-edge scroll track
            var trackGo = CreateUiObject("ScrollTrack", panelRoot, new Vector2(CanvasW * 0.5f - 12f, -37f), new Vector2(3f, 376f));
            scrollTrackRect = trackGo.GetComponent<RectTransform>();
            var trackImg = trackGo.AddComponent<Image>();
            trackImg.sprite = MenuSprites.GetRoundFill(2);
            trackImg.color = new Color(0.95f, 0.94f, 0.97f, 0.08f);
            trackImg.raycastTarget = false;

            var thumbGo = CreateUiObject("ScrollThumb", scrollTrackRect, Vector2.zero, new Vector2(3f, 120f));
            scrollThumb = thumbGo.AddComponent<Image>();
            scrollThumb.sprite = MenuSprites.GetRoundFill(2);
            scrollThumb.color = new Color(0.95f, 0.94f, 0.97f, 0.28f);
            scrollThumb.raycastTarget = false;
        }

        private void BuildDropdownOverlay()
        {
            dropdownRoot = CreateUiObject("DropdownOverlay", panelRoot, Vector2.zero, new Vector2(CanvasW, CanvasH));
            var dim = dropdownRoot.AddComponent<Image>();
            dim.sprite = MenuSprites.GetRoundFill(16);
            dim.type = Image.Type.Sliced;
            dim.color = new Color(0.05f, 0.04f, 0.08f, 0.68f);
            dim.raycastTarget = false;

            const float dw = 580f;
            const float dh = 448f;
            var pGo = CreateUiObject("DropdownPanel", dropdownRoot.GetComponent<RectTransform>(), Vector2.zero, new Vector2(dw, dh));
            dropdownPanelRect = pGo.GetComponent<RectTransform>();
            dropdownBg = pGo.AddComponent<Image>();
            dropdownBg.sprite = MenuSprites.GetRoundFill(16);
            dropdownBg.type = Image.Type.Sliced;
            dropdownBg.raycastTarget = false;

            var bdrGo = CreateUiObject("Border", dropdownPanelRect, Vector2.zero, new Vector2(dw, dh));
            dropdownBorder = bdrGo.AddComponent<Image>();
            dropdownBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            dropdownBorder.type = Image.Type.Sliced;
            dropdownBorder.raycastTarget = false;
            dropdownBorder.enabled = false;

            dropdownTitleText = CreateText("Title", dropdownPanelRect, new Vector2(-58f, dh * 0.5f - 28f), new Vector2(420f, 28f),
                "Select option", 16, FontStyle.Bold, TextAnchor.MiddleLeft);

            var cGo = CreateUiObject("CloseBtn", dropdownPanelRect, new Vector2(dw * 0.5f - 56f, dh * 0.5f - 28f), new Vector2(82f, 28f));
            dropdownCloseRect = cGo.GetComponent<RectTransform>();
            dropdownCloseBg = cGo.AddComponent<Image>();
            dropdownCloseBg.sprite = MenuSprites.GetRoundFill(8);
            dropdownCloseBg.type = Image.Type.Sliced;
            dropdownCloseBg.raycastTarget = false;
            dropdownCloseText = CreateText("Text", dropdownCloseRect, Vector2.zero, new Vector2(74f, 24f), "Close", 12, FontStyle.Normal, TextAnchor.MiddleCenter);

            var dtGo = CreateUiObject("DropTopBtn", dropdownPanelRect, new Vector2(dw * 0.5f - 184f, dh * 0.5f - 28f), new Vector2(54f, 28f));
            dropdownTopRect = dtGo.GetComponent<RectTransform>();
            dropdownTopBg = dtGo.AddComponent<Image>();
            dropdownTopBg.sprite = MenuSprites.GetRoundFill(8);
            dropdownTopBg.type = Image.Type.Sliced;
            dropdownTopBg.raycastTarget = false;
            dropdownTopText = CreateText("Text", dropdownTopRect, Vector2.zero, new Vector2(48f, 24f), "Top", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            var dbGo = CreateUiObject("DropBotBtn", dropdownPanelRect, new Vector2(dw * 0.5f - 126f, dh * 0.5f - 28f), new Vector2(54f, 28f));
            dropdownBotRect = dbGo.GetComponent<RectTransform>();
            dropdownBotBg = dbGo.AddComponent<Image>();
            dropdownBotBg.sprite = MenuSprites.GetRoundFill(8);
            dropdownBotBg.type = Image.Type.Sliced;
            dropdownBotBg.raycastTarget = false;
            dropdownBotText = CreateText("Text", dropdownBotRect, Vector2.zero, new Vector2(48f, 24f), "Bot", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            dropdownRows.Clear();
            const float rowW = dw - 32f;
            const float rowH = 40f;
            const float firstY = 148f;
            const float stepY = 44f;
            for (int i = 0; i < VisibleDropSlots; i++)
            {
                var rGo = CreateUiObject($"DropRow_{i}", dropdownPanelRect, new Vector2(0f, firstY - i * stepY), new Vector2(rowW, rowH));
                var rRt = rGo.GetComponent<RectTransform>();
                var rBg = rGo.AddComponent<Image>();
                rBg.sprite = MenuSprites.GetRoundFill(10);
                rBg.type = Image.Type.Sliced;
                rBg.raycastTarget = false;

                var rbGo = CreateUiObject("Bdr", rRt, Vector2.zero, new Vector2(rowW, rowH));
                var rb = rbGo.AddComponent<Image>();
                rb.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
                rb.type = Image.Type.Sliced;
                rb.raycastTarget = false;
                rb.enabled = false;

                var swGo = CreateUiObject("SwatchBg", rRt, new Vector2(-rowW * 0.5f + 22f, 0f), new Vector2(18f, 18f));
                var swBg = swGo.AddComponent<Image>();
                swBg.sprite = MenuSprites.GetRoundFill(5);
                swBg.type = Image.Type.Sliced;
                swBg.raycastTarget = false;
                swGo.SetActive(false);

                var swAccGo = CreateUiObject("SwatchAcc", rRt, new Vector2(-rowW * 0.5f + 35f, 0f), new Vector2(6f, 18f));
                var swAcc = swAccGo.AddComponent<Image>();
                swAcc.sprite = MenuSprites.GetRoundFill(3);
                swAcc.type = Image.Type.Sliced;
                swAcc.raycastTarget = false;
                swAccGo.SetActive(false);

                var rLbl = CreateText("Text", rRt, new Vector2(8f, 0f), new Vector2(rowW - 32f, rowH - 6f), "", 14, FontStyle.Normal, TextAnchor.MiddleLeft);
                rLbl.resizeTextForBestFit = true;
                rLbl.resizeTextMinSize = 10;
                rLbl.resizeTextMaxSize = 14;

                dropdownRows.Add(new DropdownRowUi { Root = rGo, Rect = rRt, Bg = rBg, Border = rb, SwatchBg = swBg, SwatchAccent = swAcc, Label = rLbl });
            }

            dropdownRoot.SetActive(false);
        }

        private void BuildKeyboardOverlay()
        {
            keyboardRoot = new GameObject("YellowBotMenu_KeyboardCanvas");
            UnityEngine.Object.DontDestroyOnLoad(keyboardRoot);
            keyboardCanvas = keyboardRoot.AddComponent<Canvas>();
            keyboardCanvas.renderMode = RenderMode.WorldSpace;
            keyboardCanvas.sortingOrder = 510;
            keyboardCanvasGroup = keyboardRoot.AddComponent<CanvasGroup>();
            keyboardCanvasRect = keyboardRoot.GetComponent<RectTransform>();
            keyboardCanvasRect.sizeDelta = new Vector2(KeyboardW, KeyboardH);
            keyboardRoot.transform.localScale = Vector3.one * (BaseWorldScale * 0.92f);

            // Solid opaque backing tray so the pulled-out VR keyboard cannot be seen through from behind
            keyboardBackCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            keyboardBackCube.name = "YellowBotMenu_KeyboardBack";
            keyboardBackCube.transform.SetParent(keyboardRoot.transform, false);
            keyboardBackCube.transform.localPosition = new Vector3(0f, 0f, 6.5f);
            keyboardBackCube.transform.localScale = new Vector3(KeyboardW - 8f, KeyboardH - 8f, 11f);
            var kbCol = keyboardBackCube.GetComponent<Collider>();
            if (kbCol != null) UnityEngine.Object.Destroy(kbCol);
            var kbShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("GorillaTag/UberShader") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var kbMr = keyboardBackCube.GetComponent<Renderer>();
            if (kbMr != null && kbShader != null)
                kbMr.material = new Material(kbShader) { color = new Color(0.11f, 0.09f, 0.16f, 1f), renderQueue = 2000 };

            const float kw = KeyboardW;
            const float kh = KeyboardH;
            var pGo = CreateUiObject("KeyboardPanel", keyboardCanvasRect, Vector2.zero, new Vector2(kw, kh));
            keyboardPanelRect = pGo.GetComponent<RectTransform>();
            keyboardPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
            keyboardPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
            keyboardPanelRect.pivot = new Vector2(0.5f, 0.5f);
            keyboardBg = pGo.AddComponent<Image>();
            keyboardBg.sprite = MenuSprites.GetRoundFill(16);
            keyboardBg.type = Image.Type.Sliced;
            keyboardBg.raycastTarget = false;

            var bdrGo = CreateUiObject("Border", keyboardPanelRect, Vector2.zero, new Vector2(kw, kh));
            keyboardBorder = bdrGo.AddComponent<Image>();
            keyboardBorder.sprite = MenuSprites.GetRoundBorder(16, 1.0f);
            keyboardBorder.type = Image.Type.Sliced;
            keyboardBorder.raycastTarget = false;
            keyboardBorder.enabled = false;

            // Header
            keyboardTitleText = CreateText("Title", keyboardPanelRect, new Vector2(-100f, 206f), new Vector2(620f, 28f),
                "Voice & TTS keyboard", 16, FontStyle.Bold, TextAnchor.MiddleLeft);

            var cGo = CreateUiObject("CloseBtn", keyboardPanelRect, new Vector2(378f, 206f), new Vector2(84f, 28f));
            keyboardCloseRect = cGo.GetComponent<RectTransform>();
            keyboardCloseBg = cGo.AddComponent<Image>();
            keyboardCloseBg.sprite = MenuSprites.GetRoundFill(8);
            keyboardCloseBg.type = Image.Type.Sliced;
            keyboardCloseBg.raycastTarget = false;
            keyboardCloseText = CreateText("Text", keyboardCloseRect, Vector2.zero, new Vector2(76f, 24f),
                "Close", 12, FontStyle.Normal, TextAnchor.MiddleCenter);

            // Preview box (quiet hairline recessed surface)
            var pvGo = CreateUiObject("PreviewBox", keyboardPanelRect, new Vector2(0f, 152f), new Vector2(840f, 50f));
            var pvRt = pvGo.GetComponent<RectTransform>();
            keyboardPreviewBg = pvGo.AddComponent<Image>();
            keyboardPreviewBg.sprite = MenuSprites.GetRoundFill(8);
            keyboardPreviewBg.type = Image.Type.Sliced;
            keyboardPreviewBg.raycastTarget = false;

            var pvbGo = CreateUiObject("Border", pvRt, Vector2.zero, new Vector2(840f, 50f));
            keyboardPreviewBorder = pvbGo.AddComponent<Image>();
            keyboardPreviewBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            keyboardPreviewBorder.type = Image.Type.Sliced;
            keyboardPreviewBorder.raycastTarget = false;

            keyboardPreviewText = CreateText("PreviewText", keyboardPanelRect, new Vector2(-46f, 152f), new Vector2(724f, 40f),
                "", 17, FontStyle.Normal, TextAnchor.MiddleLeft);
            keyboardPreviewText.resizeTextForBestFit = true;
            keyboardPreviewText.resizeTextMinSize = 12;
            keyboardPreviewText.resizeTextMaxSize = 17;
            keyboardPreviewText.horizontalOverflow = HorizontalWrapMode.Overflow;

            keyboardCountText = CreateText("CountText", keyboardPanelRect, new Vector2(368f, 152f), new Vector2(88f, 36f),
                "0/280", 12, FontStyle.Normal, TextAnchor.MiddleRight);

            keyboardKeys.Clear();

            // Row 0: 1..0 + Del (y = +92)
            string[] r0n = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
            string[] r0s = { "!", "@", "#", "$", "%", "^", "&", "*", "(", ")" };
            for (int i = 0; i < r0n.Length; i++)
                AddKey($"kb_r0_{i}", -420f + 34f + i * 74f, 92f, 68f, 44f, KeyKind.Char, r0n[i], r0s[i], 15);
            AddKey("kb_bksp", 370f, 92f, 100f, 44f, KeyKind.Backspace, "Del", null, 14);

            // Row 1: q..p (y = +40)
            string r1 = "qwertyuiop";
            for (int i = 0; i < r1.Length; i++)
            {
                string lo = r1[i].ToString();
                AddKey($"kb_r1_{lo}", -417f + 39f + i * 84f, 40f, 78f, 44f, KeyKind.Char, lo, lo.ToUpperInvariant(), 16);
            }

            // Row 2: a..l + ' (y = -12)
            string r2 = "asdfghjkl";
            for (int i = 0; i < r2.Length; i++)
            {
                string lo = r2[i].ToString();
                AddKey($"kb_r2_{lo}", -417f + 39f + i * 84f, -12f, 78f, 44f, KeyKind.Char, lo, lo.ToUpperInvariant(), 16);
            }
            AddKey("kb_r2_apos", -417f + 39f + 9 * 84f, -12f, 78f, 44f, KeyKind.Char, "'", "\"", 16);

            // Row 3: Shift + z..m +,. ? (y = -64)
            AddKey("kb_shift", -365f, -64f, 104f, 44f, KeyKind.Shift, "Shift", null, 13);
            string[] r3n = { "z", "x", "c", "v", "b", "n", "m", ",", ".", "?" };
            string[] r3s = { "Z", "X", "C", "V", "B", "N", "M", ":", "-", "!" };
            for (int i = 0; i < r3n.Length; i++)
                AddKey($"kb_r3_{i}", -417f + 110f + 33.5f + i * 73f, -64f, 67f, 44f, KeyKind.Char, r3n[i], r3s[i], 15);

            // Row 4: ! Clear Space Stop TTS Send (y = -118)
            AddKey("kb_bang", -393f, -118f, 54f, 46f, KeyKind.Char, "!", "!", 16);
            AddKey("kb_clr", -319f, -118f, 78f, 46f, KeyKind.Clear, "Clear", null, 13);
            AddKey("kb_space", -93f, -118f, 358f, 46f, KeyKind.Space, "Space", null, 13);
            AddKey("kb_stop", 148f, -118f, 108f, 46f, KeyKind.StopTts, "Stop TTS", null, 12);
            AddKey("kb_submit", 315f, -118f, 210f, 46f, KeyKind.Submit, "Send", null, 15);

            // Row 5: Quick-word chips (y = -176)
            string[] quickWords = { "Hey BananaBot", "Hello", "Follow me", "What's up?", "Wait", "GG" };
            for (int i = 0; i < quickWords.Length; i++)
                AddKey($"kb_qw_{i}", -419f + 66.5f + i * 141f, -176f, 133f, 38f, KeyKind.QuickWord, quickWords[i], null, 12);

            keyboardHintText = CreateText("Hint", keyboardPanelRect, new Vector2(0f, -214f), new Vector2(840f, 22f),
                "VR: Poke keys or trigger  ·  Grip edge to move  ·  PC: Click or type  ·  Enter: Send", 11, FontStyle.Normal, TextAnchor.MiddleCenter);

            keyboardRoot.SetActive(false);
        }

        private void AddKey(string id, float x, float y, float w, float h, KeyKind kind, string normal, string shift = null, int fontSize = 15)
        {
            var kGo = CreateUiObject($"Key_{id}", keyboardPanelRect, new Vector2(x, y), new Vector2(w, h));
            var kRt = kGo.GetComponent<RectTransform>();
            var kBg = kGo.AddComponent<Image>();
            kBg.sprite = MenuSprites.GetRoundFill(8);
            kBg.type = Image.Type.Sliced;
            kBg.raycastTarget = false;

            var kbGo = CreateUiObject("Bdr", kRt, Vector2.zero, new Vector2(w, h));
            var kb = kbGo.AddComponent<Image>();
            kb.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            kb.type = Image.Type.Sliced;
            kb.raycastTarget = false;
            kb.enabled = false;

            var lbl = CreateText("Text", kRt, Vector2.zero, new Vector2(w - 8f, h - 6f), normal, fontSize, kind == KeyKind.Submit ? FontStyle.Bold : FontStyle.Normal, TextAnchor.MiddleCenter);
            lbl.resizeTextForBestFit = true;
            lbl.resizeTextMinSize = 10;
            lbl.resizeTextMaxSize = fontSize;

            keyboardKeys.Add(new KeyBtnUi
            {
                Id = id,
                Root = kGo,
                Rect = kRt,
                Bg = kBg,
                Border = kb,
                Label = lbl,
                Kind = kind,
                NormalText = normal,
                ShiftText = shift
            });
        }

        private void BuildVrPointerVisuals()
        {
            pokeLeft = CreatePointerSphere("YellowBotMenu_PokeL", FingerDotScale);
            pokeRight = CreatePointerSphere("YellowBotMenu_PokeR", FingerDotScale);
            menuLaserDot = CreatePointerSphere("YellowBotMenu_LaserDot", FingerDotScale);

            var lGo = new GameObject("YellowBotMenu_Laser");
            UnityEngine.Object.DontDestroyOnLoad(lGo);
            menuLaserLine = lGo.AddComponent<LineRenderer>();
            menuLaserLine.positionCount = 2;
            menuLaserLine.startWidth = 0.004f;
            menuLaserLine.endWidth = 0.002f;
            menuLaserLine.useWorldSpace = true;
            var shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (shader != null)
            {
                var lineMat = new Material(shader) { renderQueue = 4004 };
                menuLaserLine.material = lineMat;
            }
            menuLaserLine.enabled = false;
            HideVrPointerVisuals();
        }

        private void AttachFingerDot(ref GameObject dot, string name, Transform handTf, Color acc)
        {
            if (handTf == null)
            {
                if (dot != null) dot.SetActive(false);
                return;
            }
            if (dot == null)
                dot = CreatePointerSphere(name, FingerDotScale);
            if (dot.transform.parent != handTf)
                dot.transform.SetParent(handTf, false);
            dot.transform.localPosition = FingerTipLocalOffset;
            dot.transform.localRotation = Quaternion.identity;
            dot.transform.localScale = Vector3.one * FingerDotScale;
            if (!dot.activeSelf) dot.SetActive(true);
            var rr = dot.GetComponent<Renderer>();
            if (rr != null)
            {
                rr.enabled = true;
                if (rr.material != null) rr.material.color = acc;
            }
        }

        private void UpdateVrFingerDots(Transform lTf, Transform rTf, Color acc)
        {
            bool kbOpen = activeKeyboard != null && keyboardRoot != null && keyboardRoot.activeSelf;
            int mount = config.GetEffectiveMountMode();
            bool showLeft = kbOpen || !isOpen || mount != 2;
            bool showRight = kbOpen || !isOpen || mount != 3;
            if (showLeft)
                AttachFingerDot(ref pokeLeft, "YellowBotMenu_PokeL", lTf, acc);
            else if (pokeLeft != null)
                pokeLeft.SetActive(false);

            if (showRight)
                AttachFingerDot(ref pokeRight, "YellowBotMenu_PokeR", rTf, acc);
            else if (pokeRight != null)
                pokeRight.SetActive(false);
        }

        private GameObject CreatePointerSphere(string name, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.localScale = Vector3.one * size;
            UnityEngine.Object.DontDestroyOnLoad(go);
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            var mr = go.GetComponent<Renderer>();
            if (mr != null && shader != null)
            {
                var mat = new Material(shader) { color = config.GetAccentColor(), renderQueue = 4005 };
                mr.material = mat;
            }
            go.SetActive(false);
            return go;
        }

        private void HideVrPointerVisuals()
        {
            if (pokeLeft != null) pokeLeft.SetActive(false);
            if (pokeRight != null) pokeRight.SetActive(false);
            if (menuLaserDot != null) menuLaserDot.SetActive(false);
            if (menuLaserLine != null) menuLaserLine.enabled = false;
            leftKbPokeDown = false;
            rightKbPokeDown = false;
            leftKbHoverId = "";
            rightKbHoverId = "";
        }

        // Frame Tick & Input Routing

        public void Tick()
        {
            radarHud?.Tick(isOpen && isPcMode);
            pipCamera?.Tick(isOpen, isPcMode, canvasObj != null ? canvasObj.transform : null, canvasObj != null ? canvasObj.transform.localScale.x : 0.001f);
            pipCamera?.CaptureDiscordBotGridIfDue(config.DiscordBotCamSync);
            miniHud?.Tick(isOpen);
            cinematicCam?.Tick();
            UpdateVrGestures();
            TickQuickWheel();
            TickVideoControlPanel();
            if (!isOpen && !animClosing)
            {
                TickPinnedRightWindowWhenClosed();
                return;
            }

            StepMenuAnimation();
            UpdateBacksideVisibility();
            if (!isOpen)
            {
                StepArcWindowsLayout();
                return;
            }

            if (isPcMode)
            {
                HookTextInput();
                UpdatePcOverlayScale();
                StepKeyboardAnimation();
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                UpdatePcInput();
            }
            else
            {
                ApplyCurrentScale();
                UpdateVrFollowAndDrag();
                StepKeyboardAnimation();
                StepArcWindowsLayout();
                UpdateBacksideVisibility();
                UpdateVrInput();
            }

            if (activeTab == SidebarTab.Sounds &&
                bridge.ConnectedClientCount > 0 &&
                bridge.GetSoundboardCount() == 0 &&
                Time.realtimeSinceStartup >= nextAutoSoundboardRefreshAt)
            {
                nextAutoSoundboardRefreshAt = Time.realtimeSinceStartup + 3.0f;
                bridge.RefreshSoundboard();
            }

            if (activeTab == SidebarTab.Emotes &&
                bridge.ConnectedClientCount > 0 &&
                bridge.GetTotalEmoteCount() <= BotBridgeClient.DefaultEmotes.Length &&
                Time.realtimeSinceStartup >= nextAutoEmoteRefreshAt)
            {
                nextAutoEmoteRefreshAt = Time.realtimeSinceStartup + 3.0f;
                bridge.RefreshEmotes();
            }

            if (Time.realtimeSinceStartup - lastCatalogRefresh >= 0.45f ||
                bridge.GetTotalEmoteCount() != lastEmoteCount ||
                bridge.EmoteCatalogVersion != lastEmoteCatalogVersion ||
                bridge.SoundboardCatalogVersion != lastSoundboardVersion ||
                GetOtherPlayerCount() != lastPlayerCount)
            {
                RebuildFilteredList(resetScroll: false);
                nextVisualRefreshAt = 0f;
            }

            float now = Time.realtimeSinceStartup;
            bool forceRefresh = config.IsRainbowAnimated ||
                                config.IsOutlineRainbowAnimated ||
                                now >= nextVisualRefreshAt ||
                                !string.Equals(hoveredId, lastRefreshedHoverId, StringComparison.Ordinal) ||
                                (now < lastClickFlashEnd && !string.Equals(lastClickedId, lastRefreshedFlashId, StringComparison.Ordinal)) ||
                                activeKeyboard != null;
            if (!isPcMode && config.VrHapticsEnabled &&
                !string.IsNullOrEmpty(hoveredId) &&
                !string.Equals(hoveredId, lastHapticHoverId, StringComparison.Ordinal))
            {
                try { GorillaTagger.Instance?.StartVibration(config.SwapGunHand, 0.04f, 0.012f); } catch { }
            }
            lastHapticHoverId = hoveredId;
            if (forceRefresh)
            {
                lastRefreshedHoverId = hoveredId;
                lastRefreshedFlashId = now < lastClickFlashEnd ? lastClickedId : "";
                nextVisualRefreshAt = now + (1f / 15f);
                RefreshVisuals();
            }
            else
            {
                // Keep toggle knob slide smooth every frame without rebuilding UI text meshes
                for (int i = 0; i < VisibleCards; i++)
                {
                    var row = cardRows[i];
                    if (row.Bound == null || !row.Root.activeSelf || !row.Bound.IsToggle) continue;
                    bool on = row.Bound.IsOn != null && row.Bound.IsOn();
                    Vector2 targetKnob = new Vector2(on ? 11f : -11f, 0f);
                    row.ToggleKnob.rectTransform.anchoredPosition = Vector2.Lerp(row.ToggleKnob.rectTransform.anchoredPosition, targetKnob, Time.deltaTime * 18f);
                }
            }
        }

        private int GetOtherPlayerCount()
        {
            try { return PhotonNetwork.PlayerListOthers != null ? PhotonNetwork.PlayerListOthers.Length : 0; }
            catch { return 0; }
        }

        private void UpdatePcInput()
        {
            hasPointer = false;
            hasKeyboardPointer = false;
            hasLeftWingPointer = false;
            hasRightWingPointer = false;
            isPointerOverMenu = false;

            if (!BananaKeybinds.IsCapturing && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (activeKeyboard != null) { CloseKeyboard(); return; }
                if (activeDropdown != null) { CloseDropdown(); return; }
                if (ttsInputFocused && !string.IsNullOrEmpty(ttsInputText)) { ttsInputText = ""; return; }
                if (ttsInputFocused) { ttsInputFocused = false; return; }
                if (searchFocused && !string.IsNullOrEmpty(searchQuery)) { searchQuery = ""; RebuildFilteredList(true); return; }
                if (searchFocused) { searchFocused = false; return; }
                CloseMenu();
                return;
            }

            if (!BananaKeybinds.IsCapturing && Keyboard.current != null && !searchFocused && !ttsInputFocused && activeKeyboard == null)
            {
                bool ctrl = Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed;
                if (ctrl && Keyboard.current.fKey.wasPressedThisFrame)
                {
                    searchFocused = true;
                    ttsInputFocused = false;
                }
                else if (activeDropdown == null)
                {
                    int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
                    if (Keyboard.current.pageUpKey.wasPressedThisFrame)
                    {
                        listScrollOffset = Mathf.Clamp(listScrollOffset - VisibleCards, 0, maxOff);
                        if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                    }
                    else if (Keyboard.current.pageDownKey.wasPressedThisFrame)
                    {
                        listScrollOffset = Mathf.Clamp(listScrollOffset + VisibleCards, 0, maxOff);
                        if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                    }
                    else if (Keyboard.current.homeKey.wasPressedThisFrame)
                    {
                        listScrollOffset = 0;
                        if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = 0;
                    }
                    else if (Keyboard.current.endKey.wasPressedThisFrame)
                    {
                        listScrollOffset = maxOff;
                        if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = maxOff;
                    }
                }
            }

            Vector2 mousePos = Vector2.zero;
            bool clicked = false;
            float scrollDelta = 0f;

            if (Mouse.current != null)
            {
                mousePos = Mouse.current.position.ReadValue();
                clicked = Mouse.current.leftButton.wasPressedThisFrame;
                scrollDelta = Mouse.current.scroll.ReadValue().y;
            }
            else
            {
                try
                {
                    mousePos = Input.mousePosition;
                    clicked = Input.GetMouseButtonDown(0);
                    scrollDelta = Input.mouseScrollDelta.y;
                }
                catch { }
            }

            bool mouseHeld = Mouse.current != null ? Mouse.current.leftButton.isPressed : Input.GetMouseButton(0);

            if (activeKeyboard != null && keyboardPanelRect != null && keyboardRoot != null && keyboardRoot.activeSelf &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(keyboardPanelRect, mousePos, null, out Vector2 klp))
            {
                if (Math.Abs(klp.x) <= KeyboardW * 0.5f && Math.Abs(klp.y) <= KeyboardH * 0.5f)
                {
                    hasKeyboardPointer = true;
                    keyboardPointerLocal = klp;
                    isPointerOverMenu = true;
                }
            }

            if (!hasKeyboardPointer && panelRoot != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRoot, mousePos, null, out Vector2 lp))
            {
                if (Math.Abs(lp.x) <= CanvasW * 0.5f && Math.Abs(lp.y) <= CanvasH * 0.5f)
                {
                    hasPointer = true;
                    pointerLocal = lp;
                    isPointerOverMenu = true;
                }
            }

            if (!hasKeyboardPointer && !isPointerOverMenu)
            {
                if (TryHitLeftWingScreen(mousePos))
                {
                    isPointerOverMenu = true;
                }
                else if (TryHitRightWingScreen(mousePos))
                {
                    isPointerOverMenu = true;
                }
            }

            if (Math.Abs(scrollDelta) > 0.01f && isPointerOverMenu)
            {
                int dir = scrollDelta > 0f ? -1 : 1;
                if (hasLeftWingPointer)
                    ScrollLeftWing(dir);
                else if (hasRightWingPointer)
                    ScrollRightWing(dir);
                else if (hasPointer)
                {
                    if (activeDropdown != null)
                        ScrollDropdown(dir);
                    else
                        ScrollList(dir);
                }
            }

            UpdateHoveredId();
            UpdateInlineSliderDrag(mouseHeld);

            if (clicked && Time.realtimeSinceStartup - lastClickTime >= 0.08f)
            {
                if (hasKeyboardPointer)
                {
                    lastClickTime = Time.realtimeSinceStartup;
                    HandleKeyboardClick(keyboardPointerLocal);
                }
                else if (hasLeftWingPointer)
                {
                    lastClickTime = Time.realtimeSinceStartup;
                    HandleLeftWingClick(leftWingPointerLocal);
                }
                else if (hasRightWingPointer)
                {
                    lastClickTime = Time.realtimeSinceStartup;
                    HandleRightWingClick(rightWingPointerLocal);
                }
                else if (hasPointer && isPointerOverMenu)
                {
                    lastClickTime = Time.realtimeSinceStartup;
                    HandlePointerClick(pointerLocal);
                }
            }
        }

        private void UpdateVrFollowAndDrag()
        {
            var poller = ControllerInputPoller.instance;
            Transform head = GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);
            Transform lTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.leftHandTransform : null;
            Transform rTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;

            bool handledKbDrag = false;
            if (poller != null && activeKeyboard != null && keyboardRoot != null && keyboardRoot.activeSelf)
            {
                if (draggingKeyboard)
                {
                    bool held = draggingKeyboardWithLeft ? poller.leftGrab : poller.rightGrab;
                    Transform h = draggingKeyboardWithLeft ? lTf : rTf;
                    if (!held || h == null) draggingKeyboard = false;
                    else
                    {
                        keyboardRoot.transform.position = h.TransformPoint(kbDragLocalPos);
                        keyboardRoot.transform.rotation = h.rotation * kbDragLocalRot;
                        handledKbDrag = true;
                    }
                }
                else if (!draggingMenu && !draggingRightWing)
                {
                    bool kbL = poller.leftGrab && lTf != null && IsNearKeyboardEdge(lTf.position);
                    bool kbR = !kbL && poller.rightGrab && rTf != null && IsNearKeyboardEdge(rTf.position);
                    if (kbL || kbR)
                    {
                        Transform h = kbL ? lTf : rTf;
                        draggingKeyboard = true;
                        keyboardDetached = true;
                        draggingKeyboardWithLeft = kbL;
                        kbDragLocalPos = h.InverseTransformPoint(keyboardRoot.transform.position);
                        kbDragLocalRot = Quaternion.Inverse(h.rotation) * keyboardRoot.transform.rotation;
                        handledKbDrag = true;
                    }
                }
            }

            bool handledRightDrag = TryUpdateRightWingVrDrag(poller, lTf, rTf, handledKbDrag || draggingMenu);
            handledKbDrag = handledKbDrag || handledRightDrag;

            int mount = config.GetEffectiveMountMode();
            float pScale = GetVrPlayerScale();
            if (activeKeyboard != null && kbHasAnchor && (mount == 2 || mount == 3))
            {
                Vector3 kbFwd = kbAnchorRot * Vector3.forward;
                kbFwd.y = 0f;
                if (kbFwd.sqrMagnitude < 0.001f) kbFwd = Vector3.forward;
                else kbFwd.Normalize();
                Vector3 parkPos = kbAnchorPos + kbFwd * (0.34f * pScale) + Vector3.up * (0.20f * pScale);
                Quaternion parkRot = Quaternion.LookRotation(kbFwd, Vector3.up);
                canvasObj.transform.position = Vector3.Lerp(canvasObj.transform.position, parkPos, Time.deltaTime * 10f);
                canvasObj.transform.rotation = Quaternion.Slerp(canvasObj.transform.rotation, parkRot, Time.deltaTime * 10f);
            }
            else if (mount == 2 && lTf != null)
            {
                canvasObj.transform.position = lTf.position + lTf.up * (0.14f * pScale) + lTf.forward * (0.04f * pScale);
                canvasObj.transform.rotation = lTf.rotation * Quaternion.Euler(30f, -90f, 0f);
            }
            else if (mount == 3 && rTf != null)
            {
                canvasObj.transform.position = rTf.position + rTf.up * (0.14f * pScale) + rTf.forward * (0.04f * pScale);
                canvasObj.transform.rotation = rTf.rotation * Quaternion.Euler(30f, 90f, 0f);
            }
            else if (poller != null && !handledKbDrag)
            {
                if (draggingMenu)
                {
                    bool held = draggingWithLeft ? poller.leftGrab : poller.rightGrab;
                    Transform h = draggingWithLeft ? lTf : rTf;
                    if (!held || h == null) draggingMenu = false;
                    else
                    {
                        canvasObj.transform.position = h.TransformPoint(dragLocalPos);
                        canvasObj.transform.rotation = h.rotation * dragLocalRot;
                    }
                }
                else
                {
                    bool tryL = poller.leftGrab && lTf != null && IsNearEdge(lTf.position);
                    bool tryR = !tryL && poller.rightGrab && rTf != null && IsNearEdge(rTf.position);
                    if (tryL || tryR)
                    {
                        Transform h = tryL ? lTf : rTf;
                        draggingMenu = true;
                        draggingWithLeft = tryL;
                        dragLocalPos = h.InverseTransformPoint(canvasObj.transform.position);
                        dragLocalRot = Quaternion.Inverse(h.rotation) * canvasObj.transform.rotation;
                    }
                    else if (mount == 1 && head != null)
                    {
                        Vector3 fwd = head.forward; fwd.y = 0f;
                        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward; else fwd.Normalize();
                        Vector3 tgt = head.position + fwd * (0.78f * pScale) - Vector3.up * (0.06f * pScale);
                        canvasObj.transform.position = Vector3.Lerp(canvasObj.transform.position, tgt, Time.deltaTime * 6f);
                        canvasObj.transform.rotation = Quaternion.Slerp(canvasObj.transform.rotation, Quaternion.LookRotation(canvasObj.transform.position - head.position, Vector3.up), Time.deltaTime * 8f);
                    }
                }
            }
            canvasObj.transform.localScale = Vector3.one * (BaseWorldScale * config.GetMenuScale() * currentAnimScale * pScale);
        }

        private bool IsNearEdge(Vector3 worldPos)
        {
            Vector3 lp = canvasObj.transform.InverseTransformPoint(worldPos);
            return Math.Abs(lp.x) <= CanvasW * 0.56f && Math.Abs(lp.y) <= CanvasH * 0.56f && Math.Abs(lp.z) <= 130f &&
                   (Math.Abs(lp.x) >= CanvasW * 0.42f || Math.Abs(lp.y) >= CanvasH * 0.44f);
        }

        private bool IsNearKeyboardEdge(Vector3 worldPos)
        {
            if (keyboardRoot == null) return false;
            Vector3 lp = keyboardRoot.transform.InverseTransformPoint(worldPos);
            return Math.Abs(lp.x) <= KeyboardW * 0.58f && Math.Abs(lp.y) <= KeyboardH * 0.58f && Math.Abs(lp.z) <= 130f &&
                   (Math.Abs(lp.x) >= KeyboardW * 0.42f || Math.Abs(lp.y) >= KeyboardH * 0.44f);
        }

        private void UpdateVrInput()
        {
            hasPointer = false;
            hasKeyboardPointer = false;
            hasLeftWingPointer = false;
            hasRightWingPointer = false;
            isPointerOverMenu = false;

            var poller = ControllerInputPoller.instance;
            Transform rTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.rightHandTransform : null;
            Transform lTf = GorillaTagger.Instance != null ? GorillaTagger.Instance.leftHandTransform : null;

            Color acc = config.GetAccentColor();
            UpdateVrFingerDots(lTf, rTf, acc);
            UpdateKeyboardFingertipPoke(lTf, true);
            UpdateKeyboardFingertipPoke(rTf, false);

            // Raycast right hand from front of hand / fingertip onto all active WorldSpace planes and pick the closest positive hit
            if (rTf != null && string.IsNullOrEmpty(rightKbHoverId))
            {
                Vector3 origin = rTf.TransformPoint(FingerTipLocalOffset);
                Vector3 dir = -rTf.up;
                int hitPanel = 0; // 1=keyboard, 2=main, 3=leftWing, 4=rightWing
                float bestT = float.MaxValue;
                Vector3 bestHit = Vector3.zero;
                Vector2 bestLocal = Vector2.zero;

                if (activeKeyboard != null && keyboardRoot != null && keyboardRoot.activeSelf &&
                    TryRaycastPlane(origin, dir, keyboardRoot.transform, KeyboardW, KeyboardH, out float kt, out Vector3 khit, out Vector2 klp) &&
                    kt < bestT)
                {
                    bestT = kt; bestHit = khit; bestLocal = klp; hitPanel = 1;
                }
                if (canvasObj != null && canvasObj.activeSelf &&
                    TryRaycastPlane(origin, dir, canvasObj.transform, CanvasW, CanvasH, out float mt, out Vector3 mhit, out Vector2 mlp) &&
                    mt < bestT)
                {
                    bestT = mt; bestHit = mhit; bestLocal = mlp; hitPanel = 2;
                }
                if (leftWingRoot != null && leftWingRoot.activeSelf &&
                    TryRaycastPlane(origin, dir, leftWingRoot.transform, LeftWingW, LeftWingH, out float lt, out Vector3 lhit, out Vector2 llp) &&
                    lt < bestT)
                {
                    bestT = lt; bestHit = lhit; bestLocal = llp; hitPanel = 3;
                }
                if (rightWingRoot != null && rightWingRoot.activeSelf &&
                    TryRaycastPlane(origin, dir, rightWingRoot.transform, RightWingW, RightWingH, out float rt, out Vector3 rhit, out Vector2 rlp) &&
                    rt < bestT)
                {
                    bestT = rt; bestHit = rhit; bestLocal = rlp; hitPanel = 4;
                }

                if (hitPanel != 0)
                {
                    isPointerOverMenu = true;
                    if (hitPanel == 1) { hasKeyboardPointer = true; keyboardPointerLocal = bestLocal; }
                    else if (hitPanel == 2) { hasPointer = true; pointerLocal = bestLocal; }
                    else if (hitPanel == 3) { hasLeftWingPointer = true; leftWingPointerLocal = bestLocal; }
                    else if (hitPanel == 4) { hasRightWingPointer = true; rightWingPointerLocal = bestLocal; }

                    float pScaleLaser = GetVrPlayerScale();
                    Vector3 visHit = bestHit + (origin - bestHit).normalized * (0.008f * pScaleLaser);
                    if (menuLaserLine != null)
                    {
                        menuLaserLine.enabled = true;
                        menuLaserLine.startWidth = 0.004f * pScaleLaser;
                        menuLaserLine.endWidth = 0.002f * pScaleLaser;
                        menuLaserLine.startColor = acc;
                        menuLaserLine.endColor = acc;
                        menuLaserLine.SetPosition(0, origin);
                        menuLaserLine.SetPosition(1, visHit);
                    }
                    if (menuLaserDot != null)
                    {
                        menuLaserDot.SetActive(true);
                        menuLaserDot.transform.position = visHit;
                        menuLaserDot.transform.localScale = Vector3.one * (FingerDotScale * pScaleLaser);
                        var dr = menuLaserDot.GetComponent<Renderer>(); if (dr != null) dr.material.color = acc;
                    }
                }
            }

            if (!isPointerOverMenu)
            {
                if (menuLaserLine != null) menuLaserLine.enabled = false;
                if (menuLaserDot != null) menuLaserDot.SetActive(false);
            }

            // Right thumbstick scrolling routed to hovered panel
            if (poller != null)
            {
                Vector2 stick = poller.rightControllerPrimary2DAxis;
                if (activeDropdown != null && hasPointer)
                {
                    bool click = false;
                    try { poller.rightControllerDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out click); } catch { }
                    bool down = stick.y < -0.55f;
                    bool up = stick.y > 0.55f;
                    float now = Time.realtimeSinceStartup;
                    if ((down && (!prevStickDown || now >= nextStickRepeat)) || (click && !prevStickClick))
                    {
                        StepDropdownSelection(1);
                        nextStickRepeat = now + (prevStickDown ? 0.14f : 0.34f);
                    }
                    else if (up && (!prevStickUp || now >= nextStickRepeat))
                    {
                        StepDropdownSelection(-1);
                        nextStickRepeat = now + (prevStickUp ? 0.14f : 0.34f);
                    }
                    prevStickDown = down;
                    prevStickUp = up;
                    prevStickClick = click;
                }
                else if (activeKeyboard == null && Math.Abs(stick.y) > 0.45f && Time.realtimeSinceStartup >= nextListStickScroll)
                {
                    int dir = stick.y > 0f ? -1 : 1;
                    if (hasLeftWingPointer) ScrollLeftWing(dir);
                    else if (hasRightWingPointer) ScrollRightWing(dir);
                    else ScrollList(dir);
                    nextListStickScroll = Time.realtimeSinceStartup + 0.14f;
                }
            }

            UpdateHoveredId();

            // Right trigger click
            bool trig = poller != null && poller.rightControllerIndexFloat > 0.65f;
            bool trigEdge = trig && !prevTriggerDown;
            prevTriggerDown = trig;
            UpdateInlineSliderDrag(trig);
            float trigCooldown = activeKeyboard != null ? 0.10f : 0.16f;
            float pokeCooldown = activeKeyboard != null ? 0.14f : 0.24f;
            if (trigEdge && isPointerOverMenu && Time.realtimeSinceStartup - lastClickTime >= trigCooldown)
            {
                lastClickTime = Time.realtimeSinceStartup;
                if (hasKeyboardPointer) HandleKeyboardClick(keyboardPointerLocal);
                else if (hasLeftWingPointer) HandleLeftWingClick(leftWingPointerLocal);
                else if (hasRightWingPointer) HandleRightWingClick(rightWingPointerLocal);
                else if (hasPointer) HandlePointerClick(pointerLocal);
                PlayClickFeedback(false);
            }
            else if (Time.realtimeSinceStartup - lastClickTime >= pokeCooldown)
            {
                // Index-finger poke fallback on both hands
                if (TryPokeHit(lTf, true) || TryPokeHit(rTf, false))
                {
                    lastClickTime = Time.realtimeSinceStartup;
                }
            }
        }

        private string FindKeyboardHitId(Vector2 klp)
        {
            if (activeKeyboard == null) return "";
            if (HitRect(keyboardCloseRect, klp)) return "kb_close";
            for (int i = 0; i < keyboardKeys.Count; i++)
            {
                var k = keyboardKeys[i];
                if (k.Root.activeSelf && HitRect(k.Rect, klp)) return k.Id;
            }
            return "";
        }

        private void UpdateKeyboardFingertipPoke(Transform handTf, bool isLeft)
        {
            if (isLeft) leftKbHoverId = "";
            else rightKbHoverId = "";

            if (activeKeyboard == null || keyboardRoot == null || !keyboardRoot.activeSelf || handTf == null)
            {
                if (isLeft) leftKbPokeDown = false;
                else rightKbPokeDown = false;
                return;
            }

            Vector3 tip = handTf.TransformPoint(FingerTipLocalOffset);
            Vector3 klp = keyboardRoot.transform.InverseTransformPoint(tip);
            bool inXY = Math.Abs(klp.x) <= KeyboardW * 0.5f && Math.Abs(klp.y) <= KeyboardH * 0.5f;

            if (inXY && klp.z >= -115f && klp.z <= 55f)
            {
                string hitId = FindKeyboardHitId(new Vector2(klp.x, klp.y));
                if (isLeft) leftKbHoverId = hitId;
                else rightKbHoverId = hitId;
            }

            bool wasDown = isLeft ? leftKbPokeDown : rightKbPokeDown;
            float lastPress = isLeft ? leftKbLastClick : rightKbLastClick;

            if (inXY && klp.z >= -36f && klp.z <= 48f)
            {
                if (!wasDown && Time.realtimeSinceStartup - lastPress >= 0.10f)
                {
                    if (isLeft) { leftKbPokeDown = true; leftKbLastClick = Time.realtimeSinceStartup; }
                    else { rightKbPokeDown = true; rightKbLastClick = Time.realtimeSinceStartup; }
                    HandleKeyboardClick(new Vector2(klp.x, klp.y));
                    PlayClickFeedback(isLeft);
                }
            }
            else if (!inXY || klp.z < -52f || klp.z > 65f)
            {
                if (isLeft) leftKbPokeDown = false;
                else rightKbPokeDown = false;
            }
        }

        private bool TryPokeHit(Transform handTf, bool isLeft)
        {
            if (handTf == null) return false;
            Vector3 tip = handTf.TransformPoint(FingerTipLocalOffset);
            if (TryPokeArcWings(tip, isLeft)) return true;
            Vector3 lp = canvasObj.transform.InverseTransformPoint(tip);
            if (Math.Abs(lp.x) <= CanvasW * 0.5f && Math.Abs(lp.y) <= CanvasH * 0.5f && Math.Abs(lp.z) <= 45f)
            {
                HandlePointerClick(new Vector2(lp.x, lp.y));
                PlayClickFeedback(isLeft);
                return true;
            }
            return false;
        }

        private void PlayClickFeedback(bool leftHand)
        {
            try
            {
                if (config.VrHapticsEnabled)
                    GorillaTagger.Instance?.StartVibration(leftHand, 0.20f, 0.04f);
                int sid = config.GetClickSoundId();
                if (sid > 0) VRRig.LocalRig?.PlayHandTapLocal(sid, leftHand, 0.25f);
            }
            catch { }
        }

        private static bool HitRect(RectTransform rt, Vector2 lp)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            Vector2 rel = lp - rt.anchoredPosition;
            Vector2 h = rt.sizeDelta * 0.5f;
            return rel.x >= -h.x && rel.x <= h.x && rel.y >= -h.y && rel.y <= h.y;
        }

        private static bool HitChildRect(RectTransform parent, RectTransform child, Vector2 lpCanvas)
        {
            if (parent == null || child == null || !child.gameObject.activeInHierarchy) return false;
            Vector2 localInParent = lpCanvas - parent.anchoredPosition;
            Vector2 rel = localInParent - child.anchoredPosition;
            Vector2 h = child.sizeDelta * 0.5f;
            return rel.x >= -h.x && rel.x <= h.x && rel.y >= -h.y && rel.y <= h.y;
        }

        private void UpdateHoveredId()
        {
            hoveredId = "";

            if (hasKeyboardPointer && activeKeyboard != null)
            {
                if (HitRect(keyboardCloseRect, keyboardPointerLocal)) { hoveredId = "kb_close"; return; }
                for (int i = 0; i < keyboardKeys.Count; i++)
                {
                    var k = keyboardKeys[i];
                    if (k.Root.activeSelf && HitRect(k.Rect, keyboardPointerLocal)) { hoveredId = k.Id; return; }
                }
                return;
            }

            if (hasLeftWingPointer)
            {
                UpdateLeftWingHoveredId();
                return;
            }

            if (hasRightWingPointer)
            {
                UpdateRightWingHoveredId();
                return;
            }

            if (!hasPointer) return;

            if (activeDropdown != null)
            {
                if (HitChildRect(dropdownPanelRect, dropdownCloseRect, pointerLocal)) { hoveredId = "drop_close"; return; }
                for (int i = 0; i < dropdownRows.Count; i++)
                {
                    if (HitChildRect(dropdownPanelRect, dropdownRows[i].Rect, pointerLocal)) { hoveredId = $"drop_{i}"; return; }
                }
                return;
            }

            if (HitRect(searchRect, pointerLocal)) { hoveredId = "search"; return; }
            if (HitRect(popOutBtnRect, pointerLocal)) { hoveredId = "popout_btn"; return; }
            if (HitRect(statusPillRect, pointerLocal)) { hoveredId = "status"; return; }
            if (HitRect(setupGearRect, pointerLocal)) { hoveredId = "setup_gear"; return; }
            if (HitRect(showAllRect, pointerLocal)) { hoveredId = "showall"; return; }
            if (HitRect(scrollPgUpRect, pointerLocal)) { hoveredId = "scroll_pgup"; return; }
            if (HitRect(scrollPgDnRect, pointerLocal)) { hoveredId = "scroll_pgdn"; return; }
            if (HitRect(scrollTopRect, pointerLocal)) { hoveredId = "scroll_top"; return; }
            if (HitRect(scrollBotRect, pointerLocal)) { hoveredId = "scroll_bot"; return; }

            for (int i = 0; i < sidebarBtns.Count; i++)
                if (sidebarBtns[i].Rect.gameObject.activeSelf && HitRect(sidebarBtns[i].Rect, pointerLocal)) { hoveredId = $"side_{i}"; return; }

            for (int i = 0; i < chipBtns.Count; i++)
                if (HitRect(chipBtns[i].Rect, pointerLocal)) { hoveredId = $"chip_{i}"; return; }

            if (IsPointOverInlineDrawer(pointerLocal, out string inHov)) { hoveredId = inHov; return; }

            for (int i = 0; i < cardRows.Count; i++)
                if (cardRows[i].Root.activeSelf && cardRows[i].Bound != null && HitRect(cardRows[i].Rect, pointerLocal)) { hoveredId = $"card_{i}"; return; }
        }

        private bool IsFlashing(string id) =>
            !string.IsNullOrEmpty(id) && lastClickedId == id && Time.realtimeSinceStartup < lastClickFlashEnd;

        private void FlashClick(string id)
        {
            lastClickedId = id;
            lastClickFlashEnd = Time.realtimeSinceStartup + 0.18f;
        }

        private void HandleKeyboardClick(Vector2 klp)
        {
            if (activeKeyboard == null) return;
            if (HitRect(keyboardCloseRect, klp)) { FlashClick("kb_close"); CloseKeyboard(); return; }
            for (int i = 0; i < keyboardKeys.Count; i++)
            {
                var k = keyboardKeys[i];
                if (k.Root.activeSelf && HitRect(k.Rect, klp))
                {
                    HandleKeyPress(k);
                    return;
                }
            }
        }

        private void HandlePointerClick(Vector2 lp)
        {
            if (!isPcMode && Time.realtimeSinceStartup - menuOpenedAt < 0.35f) return;
            if (activeDropdown != null)
            {
                if (HitChildRect(dropdownPanelRect, dropdownCloseRect, lp)) { FlashClick("drop_close"); CloseDropdown(); return; }
                if (dropdownTopRect != null && HitChildRect(dropdownPanelRect, dropdownTopRect, lp))
                {
                    FlashClick("drop_top");
                    dropdownScrollOffset = 0;
                    if (!string.IsNullOrEmpty(activeDropdown.Title)) dropdownScrollMemory[activeDropdown.Title] = 0;
                    return;
                }
                if (dropdownBotRect != null && HitChildRect(dropdownPanelRect, dropdownBotRect, lp))
                {
                    FlashClick("drop_bot");
                    string[] dOpts = activeDropdown.GetOptions != null ? activeDropdown.GetOptions() : Array.Empty<string>();
                    dropdownScrollOffset = Math.Max(0, dOpts.Length - VisibleDropSlots);
                    if (!string.IsNullOrEmpty(activeDropdown.Title)) dropdownScrollMemory[activeDropdown.Title] = dropdownScrollOffset;
                    return;
                }
                for (int i = 0; i < dropdownRows.Count; i++)
                {
                    if (HitChildRect(dropdownPanelRect, dropdownRows[i].Rect, lp))
                    {
                        FlashClick($"drop_{i}");
                        int idx = dropdownScrollOffset + i;
                        var spec = activeDropdown;
                        string[] opts = spec.GetOptions != null ? spec.GetOptions() : Array.Empty<string>();
                        if (idx >= 0 && idx < opts.Length)
                        {
                            spec.OnSelectIndex?.Invoke(idx);
                            YellowBotPlugin.MarkConfigDirty();
                            SaveAllConfig();
                            CloseDropdown();
                            RebuildFilteredList(resetScroll: false);
                        }
                        return;
                    }
                }
                if (!HitRect(dropdownPanelRect, lp)) CloseDropdown();
                return;
            }

            if (HitRect(searchRect, lp))
            {
                FlashClick("search");
                if (ttsInputFocused)
                {
                    if (HitChildRect(searchRect, searchClearRect, lp))
                    {
                        ttsInputText = "";
                        ttsInputFocused = false;
                    }
                    return;
                }
                if (!string.IsNullOrEmpty(searchQuery) && HitChildRect(searchRect, searchClearRect, lp))
                {
                    searchQuery = "";
                    RebuildFilteredList(resetScroll: true);
                    return;
                }
                if (!isPcMode)
                {
                    OpenKeyboard(new KeyboardSpec
                    {
                        Title = "Search menu",
                        SubmitLabel = "Done",
                        Placeholder = "Type to filter features, emotes, or sounds...",
                        MaxLength = 40,
                        KeepOpenOnSubmit = false,
                        ShowStopTts = false,
                        OnChanged = q => { searchQuery = q; RebuildFilteredList(true); },
                        OnSubmit = q => { searchQuery = q; RebuildFilteredList(true); }
                    }, searchQuery);
                    return;
                }
                searchFocused = true;
                return;
            }
            searchFocused = false;
            ttsInputFocused = false;

            if (HitRect(popOutBtnRect, lp))
            {
                FlashClick("popout_btn");
                HandlePopOutCurrentTabClick();
                return;
            }

            if (HitRect(statusPillRect, lp))
            {
                FlashClick("status");
                bridge.OpenEngineGuiNow();
                return;
            }

            if (setupGearRect != null && HitRect(setupGearRect, lp))
            {
                FlashClick("setup_gear");
                tabLastFilterMemory[activeTab] = activeFilterIdx;
                if (string.IsNullOrEmpty(searchQuery))
                    tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                if (activeTab != SidebarTab.Setup)
                {
                    lastNonSetupTab = activeTab;
                    activeTab = SidebarTab.Setup;
                }
                else
                {
                    SidebarTab back = lastNonSetupTab;
                    if (back == SidebarTab.Setup ||
                        (back == SidebarTab.Admin && !BananaConsole.IsLocalAdmin) ||
                        (back == SidebarTab.Beta && !BananaConsole.IsLocalBetaUser))
                        back = SidebarTab.Bots;
                    activeTab = back;
                }
                activeFilterIdx = tabLastFilterMemory.TryGetValue(activeTab, out int savedFilter) ? savedFilter : 0;
                searchQuery = "";
                expandedFeatureId = "";
                activeInlineSpec = null;
                draggingInlineSliderIdx = -1;
                RebuildFilteredList(resetScroll: true);
                return;
            }

            if (HitRect(showAllRect, lp))
            {
                FlashClick("showall");
                if (activeTab == SidebarTab.Emotes && bridge.ActiveEmote >= 0)
                {
                    bridge.StopEmote();
                }
                else if (activeTab == SidebarTab.Sounds && !string.IsNullOrEmpty(bridge.SoundboardNowPlaying))
                {
                    bridge.StopSoundboard();
                }
                else
                {
                    activeFilterIdx = 0;
                    searchQuery = "";
                    tabScrollMemory[CurrentScrollKey()] = 0;
                }
                RebuildFilteredList(resetScroll: true);
                return;
            }

            if (scrollPgUpRect != null && HitRect(scrollPgUpRect, lp))
            {
                FlashClick("scroll_pgup");
                int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
                listScrollOffset = Mathf.Clamp(listScrollOffset - VisibleCards, 0, maxOff);
                if (string.IsNullOrEmpty(searchQuery))
                    tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                return;
            }
            if (scrollPgDnRect != null && HitRect(scrollPgDnRect, lp))
            {
                FlashClick("scroll_pgdn");
                int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
                listScrollOffset = Mathf.Clamp(listScrollOffset + VisibleCards, 0, maxOff);
                if (string.IsNullOrEmpty(searchQuery))
                    tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                return;
            }
            if (scrollTopRect != null && HitRect(scrollTopRect, lp))
            {
                FlashClick("scroll_top");
                listScrollOffset = 0;
                if (string.IsNullOrEmpty(searchQuery))
                    tabScrollMemory[CurrentScrollKey()] = 0;
                return;
            }
            if (scrollBotRect != null && HitRect(scrollBotRect, lp))
            {
                FlashClick("scroll_bot");
                int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
                listScrollOffset = maxOff;
                if (string.IsNullOrEmpty(searchQuery))
                    tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                return;
            }

            for (int i = 0; i < sidebarBtns.Count; i++)
            {
                if (sidebarBtns[i].Rect.gameObject.activeSelf && HitRect(sidebarBtns[i].Rect, lp))
                {
                    FlashClick($"side_{i}");
                    tabLastFilterMemory[activeTab] = activeFilterIdx;
                    if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                    activeTab = sidebarBtns[i].Tab;
                    activeFilterIdx = tabLastFilterMemory.TryGetValue(activeTab, out int savedFilter) ? savedFilter : 0;
                    searchQuery = "";
                    expandedFeatureId = "";
                    activeInlineSpec = null;
                    draggingInlineSliderIdx = -1;
                    RebuildFilteredList(resetScroll: true);
                    return;
                }
            }

            for (int i = 0; i < chipBtns.Count; i++)
            {
                if (HitRect(chipBtns[i].Rect, lp))
                {
                    FlashClick($"chip_{i}");
                    if (string.IsNullOrEmpty(searchQuery)) tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
                    activeFilterIdx = i;
                    expandedFeatureId = "";
                    activeInlineSpec = null;
                    RebuildFilteredList(resetScroll: true);
                    return;
                }
            }

            if (HandleInlineDrawerClick(lp)) { SaveAllConfig(); return; }

            for (int i = 0; i < cardRows.Count; i++)
            {
                var row = cardRows[i];
                if (!row.Root.activeSelf || row.Bound == null || !HitRect(row.Rect, lp)) continue;
                var item = row.Bound;
                FlashClick(item.Id);

                if (item.CanFavorite && HitChildRect(row.Rect, row.StarHit, lp))
                {
                    config.ToggleFavorite(item.Id, baseDir);
                    SaveAllConfig();
                    RebuildFilteredList(resetScroll: false);
                    return;
                }
                if ((item.InlineDrawerFactory != null || item.DropdownFactory != null) && HitChildRect(row.Rect, row.OptHit, lp))
                {
                    if (item.InlineDrawerFactory != null)
                        ToggleInlineDrawer(item);
                    else
                        OpenDropdown(item.DropdownFactory());
                    return;
                }
                if (item.OnPrimary != null)
                {
                    RecordRecent(item.Id);
                    item.OnPrimary();
                    YellowBotPlugin.MarkConfigDirty();
                    SaveAllConfig();
                }
                else if (item.DropdownFactory != null)
                {
                    OpenDropdown(item.DropdownFactory());
                }
                RebuildFilteredList(resetScroll: false);
                return;
            }
        }

        private void RecordRecent(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            recentIds.Remove(id);
            recentIds.Insert(0, id);
            if (recentIds.Count > 24) recentIds.RemoveRange(24, recentIds.Count - 24);
        }

        private void OpenDropdown(DropdownSpec spec)
        {
            if (spec == null) return;
            activeDropdown = spec;
            dropdownScrollOffset = 0;
            string[] opts = spec.GetOptions != null ? spec.GetOptions() : Array.Empty<string>();
            int maxDropOff = Math.Max(0, opts.Length - VisibleDropSlots);
            if (!string.IsNullOrEmpty(spec.Title) && dropdownScrollMemory.TryGetValue(spec.Title, out int savedDropOff))
            {
                dropdownScrollOffset = Mathf.Clamp(savedDropOff, 0, maxDropOff);
            }
            else
            {
                int sel = spec.GetSelectedIndex != null ? spec.GetSelectedIndex() : 0;
                if (sel >= VisibleDropSlots)
                    dropdownScrollOffset = Mathf.Clamp(sel - VisibleDropSlots / 2, 0, maxDropOff);
            }
            if (dropdownRoot != null) dropdownRoot.SetActive(true);
        }

        private void CloseDropdown()
        {
            activeDropdown = null;
            if (dropdownRoot != null) dropdownRoot.SetActive(false);
        }

        private void OpenKeyboard(KeyboardSpec spec, string initialText = "")
        {
            if (spec == null) return;
            CloseDropdown();
            searchFocused = false;
            ttsInputFocused = false;
            activeKeyboard = spec;
            keyboardText = initialText ?? "";
            if (keyboardText.Length > spec.MaxLength)
                keyboardText = keyboardText.Substring(0, spec.MaxLength);
            keyboardShift = false;
            keyboardLastSentNote = "";
            keyboardDetached = false;
            draggingKeyboard = false;
            hasKeyboardPointer = false;
            leftKbPokeDown = false;
            rightKbPokeDown = false;
            leftKbHoverId = "";
            rightKbHoverId = "";
            keyboardAnimatingIn = true;
            keyboardAnimElapsed = 0f;
            ConfigureKeyboardRenderMode();
            if (keyboardRoot != null)
            {
                keyboardRoot.SetActive(true);
                if (!isPcMode)
                {
                    GetPulledOutVrPose(out kbAnchorPos, out kbAnchorRot, out float tgtScale);
                    kbHasAnchor = true;
                    Vector3 startPos = (canvasObj != null && canvasObj.activeSelf)
                        ? Vector3.Lerp(canvasObj.transform.position, kbAnchorPos, 0.35f)
                        : (kbAnchorPos + Vector3.up * 0.06f);
                    keyboardRoot.transform.position = startPos;
                    keyboardRoot.transform.rotation = kbAnchorRot;
                    keyboardRoot.transform.localScale = Vector3.one * (tgtScale * 0.15f);
                }
                if (keyboardCanvasGroup != null) keyboardCanvasGroup.alpha = 0f;
            }
            for (int i = 0; i < keyboardKeys.Count; i++)
            {
                var k = keyboardKeys[i];
                if (k.Kind == KeyKind.StopTts)
                    k.Root.SetActive(spec.ShowStopTts);
                else if (k.Kind == KeyKind.Submit)
                    k.Label.text = string.IsNullOrEmpty(spec.SubmitLabel) ? "SEND" : spec.SubmitLabel;
            }
            PlayMenuPopSound(opening: true);
            ApplyThemeColors();
        }

        private void CloseKeyboard()
        {
            activeKeyboard = null;
            keyboardShift = false;
            draggingKeyboard = false;
            keyboardDetached = false;
            hasKeyboardPointer = false;
            kbHasAnchor = false;
            leftKbPokeDown = false;
            rightKbPokeDown = false;
            leftKbHoverId = "";
            rightKbHoverId = "";
            keyboardAnimatingIn = false;
            if (keyboardRoot != null) keyboardRoot.SetActive(false);
        }

        private void AppendKeyboardText(string s)
        {
            if (activeKeyboard == null || string.IsNullOrEmpty(s)) return;
            int rem = activeKeyboard.MaxLength - keyboardText.Length;
            if (rem <= 0) return;
            keyboardText += s.Length > rem ? s.Substring(0, rem) : s;
            activeKeyboard.OnChanged?.Invoke(keyboardText);
        }

        private void BackspaceKeyboard()
        {
            if (activeKeyboard == null || keyboardText.Length == 0) return;
            keyboardText = keyboardText.Substring(0, keyboardText.Length - 1);
            activeKeyboard.OnChanged?.Invoke(keyboardText);
        }

        private void SubmitKeyboard()
        {
            if (activeKeyboard == null) return;
            var spec = activeKeyboard;
            string trimmed = keyboardText.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) || spec.OnChanged != null)
                spec.OnSubmit?.Invoke(trimmed);

            if (spec.KeepOpenOnSubmit)
            {
                if (!string.IsNullOrWhiteSpace(trimmed))
                {
                    keyboardLastSentNote = "Sent!";
                    keyboardLastSentUntil = Time.realtimeSinceStartup + 1.8f;
                }
                keyboardText = "";
                keyboardShift = false;
            }
            else
            {
                CloseKeyboard();
            }
        }

        private void HandleKeyPress(KeyBtnUi key)
        {
            if (key == null || activeKeyboard == null) return;
            FlashClick(key.Id);
            switch (key.Kind)
            {
                case KeyKind.Char:
                    string ch = (keyboardShift && !string.IsNullOrEmpty(key.ShiftText)) ? key.ShiftText : key.NormalText;
                    AppendKeyboardText(ch);
                    if (keyboardShift) keyboardShift = false;
                    break;
                case KeyKind.Backspace:
                    BackspaceKeyboard();
                    break;
                case KeyKind.Shift:
                    keyboardShift = !keyboardShift;
                    break;
                case KeyKind.Space:
                    AppendKeyboardText(" ");
                    break;
                case KeyKind.Clear:
                    keyboardText = "";
                    activeKeyboard.OnChanged?.Invoke("");
                    break;
                case KeyKind.StopTts:
                    bridge.StopTtsFromMenu();
                    keyboardLastSentNote = "Stopped TTS";
                    keyboardLastSentUntil = Time.realtimeSinceStartup + 1.5f;
                    break;
                case KeyKind.Submit:
                    SubmitKeyboard();
                    break;
                case KeyKind.QuickWord:
                    string prefix = (keyboardText.Length > 0 && !keyboardText.EndsWith(" ")) ? " " : "";
                    AppendKeyboardText(prefix + key.NormalText);
                    break;
            }
        }

        private void ScrollDropdown(int delta)
        {
            if (activeDropdown == null) return;
            string[] opts = activeDropdown.GetOptions != null ? activeDropdown.GetOptions() : Array.Empty<string>();
            int maxOff = Math.Max(0, opts.Length - VisibleDropSlots);
            dropdownScrollOffset = Mathf.Clamp(dropdownScrollOffset + delta, 0, maxOff);
            if (!string.IsNullOrEmpty(activeDropdown.Title))
                dropdownScrollMemory[activeDropdown.Title] = dropdownScrollOffset;
        }

        private void StepDropdownSelection(int delta)
        {
            if (activeDropdown == null) return;
            string[] opts = activeDropdown.GetOptions != null ? activeDropdown.GetOptions() : Array.Empty<string>();
            if (opts.Length == 0) return;
            int cur = activeDropdown.GetSelectedIndex != null ? activeDropdown.GetSelectedIndex() : 0;
            int next = (cur + delta) % opts.Length;
            if (next < 0) next += opts.Length;
            activeDropdown.OnSelectIndex?.Invoke(next);
            YellowBotPlugin.MarkConfigDirty();
            if (next < dropdownScrollOffset) dropdownScrollOffset = next;
            else if (next >= dropdownScrollOffset + VisibleDropSlots) dropdownScrollOffset = next - VisibleDropSlots + 1;
        }

        private void ScrollList(int delta)
        {
            int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
            listScrollOffset = Mathf.Clamp(listScrollOffset + delta, 0, maxOff);
            if (string.IsNullOrEmpty(searchQuery))
                tabScrollMemory[CurrentScrollKey()] = listScrollOffset;
        }

        // Feature Catalog Builder (All Features Preserved + 285 Live Emotes)

        private void RebuildFilteredList(bool resetScroll)
        {
            lastCatalogRefresh = Time.realtimeSinceStartup;
            lastEmoteCount = bridge.GetTotalEmoteCount();
            lastEmoteCatalogVersion = bridge.EmoteCatalogVersion;
            lastSoundboardVersion = bridge.SoundboardCatalogVersion;
            lastPlayerCount = GetOtherPlayerCount();

            var allItems = BuildItemsForTab(activeTab, out currentChipLabels);
            activeFilterIdx = Mathf.Clamp(activeFilterIdx, 0, Math.Max(0, currentChipLabels.Length - 1));
            string activeChip = currentChipLabels.Length > 0 ? currentChipLabels[activeFilterIdx] : "All";
            string q = (searchQuery ?? "").Trim().ToLowerInvariant();

            var filtered = new List<FeatureItem>(allItems.Count);
            if (q.Length > 0)
            {
                // #51: Global cross-tab search across all accessible tabs (deduplicated by Id)
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void ScanTab(SidebarTab tab, IReadOnlyList<FeatureItem> tabItems)
                {
                    if (tabItems == null) return;
                    for (int i = 0; i < tabItems.Count; i++)
                    {
                        var it = tabItems[i];
                        if (it == null) continue;
                        string key = string.IsNullOrEmpty(it.Id) ? $"{tab}:{it.Title}" : it.Id;
                        if (seenIds.Contains(key)) continue;
                        bool match = (it.Title ?? "").ToLowerInvariant().Contains(q) ||
                                     (it.Category ?? "").ToLowerInvariant().Contains(q);
                        if (!match) continue;
                        seenIds.Add(key);
                        if (tab == activeTab)
                        {
                            filtered.Add(it);
                        }
                        else
                        {
                            filtered.Add(new FeatureItem
                            {
                                Id = it.Id,
                                Title = $"[{tab}] · {it.Title}",
                                Category = it.Category,
                                Initial = it.Initial,
                                IsToggle = it.IsToggle,
                                IsOn = it.IsOn,
                                StatusText = it.StatusText,
                                ActionLabel = it.ActionLabel,
                                OnPrimary = it.OnPrimary,
                                DropdownFactory = it.DropdownFactory,
                                InlineDrawerFactory = it.InlineDrawerFactory,
                                CanFavorite = it.CanFavorite
                            });
                        }
                    }
                }

                ScanTab(activeTab, allItems);
                SidebarTab[] searchTabs =
                {
                    SidebarTab.Home, SidebarTab.Bots, SidebarTab.Poses, SidebarTab.Players,
                    SidebarTab.Emotes, SidebarTab.Sounds, SidebarTab.Setup,
                    SidebarTab.Admin, SidebarTab.Beta
                };
                for (int t = 0; t < searchTabs.Length; t++)
                {
                    var st = searchTabs[t];
                    if (st == activeTab) continue;
                    if (st == SidebarTab.Admin && !BananaConsole.IsLocalAdmin) continue;
                    if (st == SidebarTab.Beta && !BananaConsole.IsLocalBetaUser) continue;
                    ScanTab(st, BuildItemsForTab(st, out _));
                }
            }
            else
            {
                for (int i = 0; i < allItems.Count; i++)
                {
                    var it = allItems[i];
                    if (!MatchesChip(it, activeChip)) continue;
                    if (activeTab == SidebarTab.Emotes && emoteAlphaFilter > 0 && !MatchesEmoteAlpha(it, emoteAlphaFilter)) continue;
                    filtered.Add(it);
                }
            }
            currentFiltered = filtered;
            int maxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
            if (resetScroll)
                listScrollOffset = (q.Length == 0 && tabScrollMemory.TryGetValue(CurrentScrollKey(), out int saved))
                    ? Mathf.Clamp(saved, 0, maxOff)
                    : 0;
            else
                listScrollOffset = Mathf.Clamp(listScrollOffset, 0, maxOff);
            LayoutFilterChips(allItems);
        }

        private static bool MatchesEmoteAlpha(FeatureItem it, int alphaIdx)
        {
            if (alphaIdx <= 0 || it == null) return true;
            if (string.Equals(it.Category, "ALL", StringComparison.OrdinalIgnoreCase)) return true;
            string t = (it.Title ?? "").Trim();
            if (t.Length == 0) return true;
            char c = char.ToUpperInvariant(t[0]);
            switch (alphaIdx)
            {
                case 1: return c >= 'A' && c <= 'D';
                case 2: return c >= 'E' && c <= 'H';
                case 3: return c >= 'I' && c <= 'L';
                case 4: return c >= 'M' && c <= 'P';
                case 5: return c >= 'Q' && c <= 'T';
                case 6: return c >= 'U' && c <= 'Z';
                default: return true;
            }
        }

        private bool MatchesChip(FeatureItem it, string chip)
        {
            if (string.IsNullOrEmpty(chip) || chip.StartsWith("All")) return true;
            if ((activeTab == SidebarTab.Emotes || activeTab == SidebarTab.Sounds) && string.Equals(it.Category, "ALL", StringComparison.OrdinalIgnoreCase)) return true;
            if (chip.StartsWith("Fav")) return it.CanFavorite && config.IsFavorite(it.Id);
            if (chip.StartsWith("Enabled") || chip == "On" || chip.StartsWith("On (")) return it.IsToggle && it.IsOn != null && it.IsOn();
            if (chip.StartsWith("Recent")) return recentIds.Contains(it.Id);
            string baseName = chip.Split(' ')[0];
            if (string.Equals(baseName, "Commissions", StringComparison.OrdinalIgnoreCase))
                return (it.Category ?? "").StartsWith("COMMISSIONS", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(baseName, "Original", StringComparison.OrdinalIgnoreCase))
                return (it.Category ?? "").StartsWith("ORIGINAL", StringComparison.OrdinalIgnoreCase);
            return (it.Category ?? "").IndexOf(baseName, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void LayoutFilterChips(List<FeatureItem> allItems)
        {
            float x = -CanvasW * 0.5f + 98f;
            const float y = 197f;
            float gap = 6f;
            float availW = CanvasW - 114f;
            int activeCount = Math.Min(chipBtns.Count, currentChipLabels.Length);
            float totalW = 0f;
            float[] widths = new float[activeCount];
            for (int i = 0; i < activeCount; i++)
            {
                string txt = currentChipLabels[i];
                float w = Mathf.Clamp(txt.Length * 6.9f + 16f, 48f, 114f);
                widths[i] = w;
                totalW += w + (i > 0 ? gap : 0f);
            }
            float scale = (totalW > availW && totalW > 0.01f) ? (availW / totalW) : 1f;
            if (scale < 1f) gap = Mathf.Max(3f, gap * scale);

            for (int i = 0; i < chipBtns.Count; i++)
            {
                bool show = i < activeCount;
                chipBtns[i].Rect.gameObject.SetActive(show);
                if (!show) continue;

                string txt = currentChipLabels[i];
                float w = Mathf.Max(36f, widths[i] * scale);
                chipBtns[i].Rect.sizeDelta = new Vector2(w, 28f);
                chipBtns[i].Rect.anchoredPosition = new Vector2(x + w * 0.5f, y);
                if (chipBtns[i].Border != null) chipBtns[i].Border.rectTransform.sizeDelta = new Vector2(w, 28f);
                chipBtns[i].Label.rectTransform.sizeDelta = new Vector2(Mathf.Max(28f, w - 6f), 24f);
                chipBtns[i].Label.fontSize = scale < 0.85f ? 11 : 12;
                chipBtns[i].Label.text = txt;
                x += w + gap;
            }
        }

        private List<FeatureItem> BuildItemsForTab(SidebarTab tab, out string[] chips)
        {
            var list = new List<FeatureItem>();
            switch (tab)
            {
                case SidebarTab.Home:
                    list = BuildHomeItems();
                    chips = new[] { "All", "Status", "Roster", "Logs" };
                    break;
                case SidebarTab.Bots:
                    list = BuildBotsItems();
                    chips = BuildCountChips(list, new[] { "Core", "Vanilla FX", "Tag", "Construct", "Party", "Joystick", "Orbit", "Gun" });
                    break;
                case SidebarTab.Poses:
                    list = BuildPosesItems();
                    chips = BuildCountChips(list, new[] { "Grab", "Body", "Rig", "Legs" });
                    break;
                case SidebarTab.Players:
                    list = BuildPlayersItems();
                    chips = new[] { "All", "Lobby", "Nametags", "Visuals & ESP", "World & Cam", "Per-Bot", "Profile & Stats" };
                    break;
                case SidebarTab.Emotes:
                    list = BuildEmotesItems();
                    int favE = CountFavs(list);
                    chips = new[] { $"All {list.Count}", $"Favorites {favE}", "Medley", "Colossal", "ZlothY", "Atlas", "Original", "New", "Commissions" };
                    break;
                case SidebarTab.Sounds:
                    list = BuildSoundsItems();
                    int favS = CountFavs(list);
                    var sbChips = new List<string> { $"All {list.Count}", $"Favorites {favS}" };
                    var sbCats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < list.Count && sbChips.Count < MaxChips; i++)
                    {
                        string c = list[i].Category;
                        if (string.IsNullOrEmpty(c) || string.Equals(c, "ALL", StringComparison.OrdinalIgnoreCase)) continue;
                        if (sbCats.Add(c)) sbChips.Add(c);
                    }
                    chips = sbChips.ToArray();
                    break;
                case SidebarTab.Setup:
                    list = BuildSetupItems();
                    chips = new[] { "All", "Keybinds", "Theme", "Gun", "Engine" };
                    break;
                case SidebarTab.Admin:
                    if (BananaConsole.IsLocalAdmin)
                    {
                        list = BuildAdminItems();
                        chips = new[] { "All", "Guns", "Items", "Users", "Cross-Menu", "FX", "Events", "Models", "World", "Control", "Server" };
                    }
                    else
                    {
                        chips = new[] { "All" };
                    }
                    break;
                case SidebarTab.Beta:
                    if (BananaConsole.IsLocalBetaUser)
                    {
                        list = BuildBetaItems();
                        chips = new[] { "All", "Modes", "Shrink", "FX Spam", "World FX", "Band & Stage", "Ghost & SI", "Toys & Props", "Hoverboard", "Emotes", "Access" };
                    }
                    else
                    {
                        chips = new[] { "All" };
                    }
                    break;
                default:
                    chips = new[] { "All" };
                    break;
            }
            return list;
        }

        private int CountFavs(List<FeatureItem> items)
        {
            int c = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].CanFavorite && config.IsFavorite(items[i].Id)) c++;
            return c;
        }

        private string[] BuildCountChips(List<FeatureItem> items, string[] cats)
        {
            int fav = CountFavs(items);
            int en = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].IsToggle && items[i].IsOn != null && items[i].IsOn()) en++;
            if (cats.Length >= 5)
            {
                var compact = new List<string>(4 + cats.Length) { "All", "Fav", en > 0 ? $"On ({en})" : "On", "Recent" };
                for (int i = 0; i < cats.Length; i++) compact.Add(cats[i]);
                return compact.ToArray();
            }
            var res = new List<string>(4 + cats.Length) { "All", $"Favorites {fav}", $"Enabled {en}", "Recent" };
            foreach (var c in cats)
            {
                int cnt = 0;
                for (int i = 0; i < items.Count; i++) if ((items[i].Category ?? "").IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0) cnt++;
                res.Add($"{c} {cnt}");
            }
            return res.ToArray();
        }

        private List<FeatureItem> BuildHomeItems()
        {
            var list = new List<FeatureItem>
            {
                new FeatureItem { Id = "home_summon", Title = "Summon BananaBots", Category = "Status", Initial = "S", IsToggle = true, IsOn = () => bridge.Summoned, StatusText = () => bridge.ConnectedClientCount > 0 ? $"Linked {bridge.EngineJoinedCount}/{bridge.EngineTotalBots}" : "Waiting - Needs Engine", OnPrimary = () => { if (bridge.Summoned) bridge.DisconnectBots(); else bridge.SummonBots(); }, CanFavorite = false },
                new FeatureItem
                {
                    Id = "home_open",
                    Title = "BotEngine Link",
                    Category = "Status",
                    Initial = "E",
                    IsToggle = false,
                    ActionLabel = () => bridge.ConnectedClientCount > 0 ? "Linked" : "Launch",
                    StatusText = () => bridge.ConnectedClientCount > 0 ? $"Port {BotBridgeClient.Port}" : bridge.StatusMessage,
                    OnPrimary = () => bridge.OpenEngineGuiNow(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BotEngine launch & link",
                        GetOptions = () => new[]
                        {
                            "Launch / Link BotEngine.exe",
                            "Auto-Detect BotEngine.exe",
                            "Set Custom BotEngine.exe Path",
                            $"Auto-Launch On Start: {(config.AutoLaunchBotEngine ? "ON" : "OFF")}"
                        },
                        GetSelectedIndex = () => 0,
                        OnSelectIndex = choice =>
                        {
                            if (choice == 0) bridge.OpenEngineGuiNow();
                            else if (choice == 1) { bridge.RedetectEnginePath(); SaveAllConfig(); }
                            else if (choice == 2) OpenKeyboard(new KeyboardSpec { Title = "BotEngine path", SubmitLabel = "Save", Placeholder = "Full path to BotEngine.exe", MaxLength = 240, OnSubmit = txt => { bridge.SetCustomEnginePath(txt); SaveAllConfig(); } }, config.BotEnginePath ?? "");
                            else if (choice == 3) { config.AutoLaunchBotEngine = !config.AutoLaunchBotEngine; SaveAllConfig(); }
                        }
                    },
                    CanFavorite = false
                },
                new FeatureItem { Id = "home_tp", Title = "Teleport Bots To Me", Category = "Status", Initial = "T", IsToggle = false, ActionLabel = () => "TP", StatusText = () => PhotonNetwork.InRoom ? PhotonNetwork.CurrentRoom.Name : "Not in room", OnPrimary = () => bridge.TeleportBotsToMe(), CanFavorite = false },
                new FeatureItem { Id = "home_undo", Title = "Undo Last Action", Category = "Status", Initial = "Z", IsToggle = false, ActionLabel = () => "Undo", StatusText = () => undoStack.Count > 0 ? $"{undoStack.Count}/10 steps · Last: {undoStack.Peek().Label}" : "No recent mode change", OnPrimary = () => PerformUndo(), CanFavorite = false },
                new FeatureItem { Id = "home_panic", Title = "Panic Reset All", Category = "Status", Initial = "!", IsToggle = false, ActionLabel = () => "Reset", StatusText = () => "Recall + stop audio/TTS + reset scale", OnPrimary = () => bridge.PanicResetAll(), CanFavorite = false },
                new FeatureItem { Id = "home_radar", Title = "Mini-Map Bot Radar", Category = "Status", Initial = "R", IsToggle = true, IsOn = () => bridge.RadarEnabled, StatusText = () => bridge.RadarEnabled ? $"Wrist (VR) / Corner (PC) • {BotBridgeClient.RadarRangeLabels[Mathf.Clamp(bridge.RadarRangeIdx, 0, BotBridgeClient.RadarRangeLabels.Length - 1)]}" : "Off", OnPrimary = () => { bridge.RadarEnabled = !bridge.RadarEnabled; SaveAllConfig(); }, DropdownFactory = () => new DropdownSpec { Title = "RADAR RANGE", GetOptions = () => BotBridgeClient.RadarRangeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.RadarRangeIdx, 0, BotBridgeClient.RadarRangeLabels.Length - 1), OnSelectIndex = idx => { bridge.RadarRangeIdx = Mathf.Clamp(idx, 0, BotBridgeClient.RadarRangeLabels.Length - 1); bridge.RadarEnabled = true; SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "home_ai_log_gui", Title = "AI Logging GUI (F7)", Category = "Status", Initial = "L", IsToggle = true, IsOn = () => config != null && config.AiLoggingGuiEnabled, StatusText = () => (config != null && config.AiLoggingGuiEnabled) ? "Live chat, POV, minimap & path overlay ON" : "Off — press F7 or toggle to open", OnPrimary = () => { if (config != null) { config.AiLoggingGuiEnabled = !config.AiLoggingGuiEnabled; SaveAllConfig(); } }, CanFavorite = true },
                new FeatureItem { Id = "home_radar_range", Title = "Radar Range", Category = "Status", Initial = "M", IsToggle = false, ActionLabel = () => $"{bridge.GetRadarRangeMeters():0}m", StatusText = () => BotBridgeClient.RadarRangeLabels[Mathf.Clamp(bridge.RadarRangeIdx, 0, BotBridgeClient.RadarRangeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "RADAR RANGE", GetOptions = () => BotBridgeClient.RadarRangeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.RadarRangeIdx, 0, BotBridgeClient.RadarRangeLabels.Length - 1), OnSelectIndex = idx => { bridge.RadarRangeIdx = Mathf.Clamp(idx, 0, BotBridgeClient.RadarRangeLabels.Length - 1); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "home_pip_cam", Title = "Menu PiP Camera", Category = "Status", Initial = "P", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => PipCameraPanel.ModeLabels[Mathf.Clamp(config.PipCameraMode, 0, PipCameraPanel.ModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Menu PiP camera", GetOptions = () => PipCameraPanel.ModeLabels, GetSelectedIndex = () => Mathf.Clamp(config.PipCameraMode, 0, PipCameraPanel.ModeLabels.Length - 1), OnSelectIndex = idx => { config.PipCameraMode = Mathf.Clamp(idx, 0, PipCameraPanel.ModeLabels.Length - 1); config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "home_minihud", Title = "Mini-HUD Bar (Closed)", Category = "Status", Initial = "H", IsToggle = true, IsOn = () => config.MiniHudEnabled, StatusText = () => config.MiniHudEnabled ? "Shown when menu is closed" : "Hidden", OnPrimary = () => { config.MiniHudEnabled = !config.MiniHudEnabled; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "home_cine_add", Title = "Cinematic Cam: Add Keyframe", Category = "Status", Initial = "K", IsToggle = false, ActionLabel = () => "Add", StatusText = () => cinematicCam != null ? cinematicCam.StatusLabel : "0/8 keyframes", OnPrimary = () => { if (cinematicCam != null && cinematicCam.AddKeyframe()) console?.ShowToast($"Added keyframe {cinematicCam.KeyframeCount}/8", 1.5f); else console?.ShowToast("Max 8 keyframes reached", 1.5f); }, CanFavorite = false },
                new FeatureItem { Id = "home_cine_play", Title = "Cinematic Cam: Play / Stop", Category = "Status", Initial = "C", IsToggle = true, IsOn = () => cinematicCam != null && cinematicCam.IsPlaying, StatusText = () => cinematicCam != null ? cinematicCam.StatusLabel : "Need 2+ keyframes", OnPrimary = () => { if (cinematicCam == null) return; if (cinematicCam.IsPlaying) cinematicCam.StopPlayback(); else if (!cinematicCam.StartPlayback()) console?.ShowToast("Add at least 2 keyframes first", 2.0f); }, CanFavorite = false },
                new FeatureItem { Id = "home_cine_speed", Title = "Cinematic Cam: Speed", Category = "Status", Initial = "V", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => CinematicCameraController.SpeedLabels[Mathf.Clamp(cinematicCam?.SpeedIndex ?? 1, 0, 2)], DropdownFactory = () => new DropdownSpec { Title = "Cinematic cam speed", GetOptions = () => CinematicCameraController.SpeedLabels, GetSelectedIndex = () => Mathf.Clamp(cinematicCam?.SpeedIndex ?? 1, 0, 2), OnSelectIndex = idx => { if (cinematicCam != null) cinematicCam.SpeedIndex = Mathf.Clamp(idx, 0, 2); } }, CanFavorite = false },
                new FeatureItem { Id = "home_cine_loop", Title = "Cinematic Cam: Loop", Category = "Status", Initial = "L", IsToggle = true, IsOn = () => cinematicCam != null && cinematicCam.Loop, StatusText = () => (cinematicCam != null && cinematicCam.Loop) ? "Seamless spline loop" : "Single pass", OnPrimary = () => { if (cinematicCam != null) cinematicCam.Loop = !cinematicCam.Loop; }, CanFavorite = false },
                new FeatureItem { Id = "home_cine_clear", Title = "Cinematic Cam: Clear", Category = "Status", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => "Remove all keyframes", OnPrimary = () => cinematicCam?.ClearKeyframes(), CanFavorite = false },
                new FeatureItem { Id = "home_clearlogs", Title = "Clear Bridge Logs", Category = "Logs", Initial = "C", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => bridge.LatestLogLine, OnPrimary = () => bridge.ClearLogs(), CanFavorite = false },
                new FeatureItem { Id = "preset_save", Title = "Save Current Scene Preset", Category = "Presets", Initial = "+", IsToggle = false, ActionLabel = () => "Save", StatusText = () => $"{(config.ScenePresets?.Count ?? 0)} saved scenes", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Save scene preset", SubmitLabel = "Save", Placeholder = "Scene name", MaxLength = 32, OnSubmit = name => { string clean = (name ?? "").Trim(); if (clean.Length == 0) return; config.EnsureDefaultPresets(); config.ScenePresets.Add(CaptureScenePreset(clean)); config.Save(baseDir); RebuildFilteredList(resetScroll: false); } }), CanFavorite = false }
            };
            config.EnsureDefaultPresets();
            for (int p = 0; p < config.ScenePresets.Count; p++)
            {
                int presetIdx = p;
                var sp = config.ScenePresets[p];
                list.Add(new FeatureItem
                {
                    Id = $"preset_apply_{p}",
                    Title = sp.Name,
                    Category = "Presets",
                    Initial = "★",
                    IsToggle = false,
                    ActionLabel = () => "Load",
                    StatusText = () => $"Mode {sp.Mode} · R={sp.Radius} · {(sp.ControlMode == 1 ? "Stick" : "Follow")}{(sp.Visualizer >= 2 ? " · VisRing" : "")}",
                    OnPrimary = () => ApplyScenePreset(presetIdx),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = $"PRESET: {sp.Name}",
                        GetOptions = () => new[] { "Apply Preset", "Overwrite With Current", "Rename Preset", "Delete Preset" },
                        GetSelectedIndex = () => 0,
                        OnSelectIndex = choice =>
                        {
                            if (choice == 0) ApplyScenePreset(presetIdx);
                            else if (choice == 1 && presetIdx >= 0 && presetIdx < config.ScenePresets.Count)
                            {
                                config.ScenePresets[presetIdx] = CaptureScenePreset(config.ScenePresets[presetIdx].Name);
                                config.Save(baseDir);
                                console?.ShowToast($"Updated preset '{config.ScenePresets[presetIdx].Name}'", 2.0f);
                                RebuildFilteredList(resetScroll: false);
                            }
                            else if (choice == 2 && presetIdx >= 0 && presetIdx < config.ScenePresets.Count)
                            {
                                OpenKeyboard(new KeyboardSpec
                                {
                                    Title = "Rename scene preset",
                                    SubmitLabel = "Save",
                                    Placeholder = "New preset name...",
                                    MaxLength = 32,
                                    OnSubmit = newName =>
                                    {
                                        string clean = (newName ?? "").Trim();
                                        if (clean.Length > 0 && presetIdx >= 0 && presetIdx < config.ScenePresets.Count)
                                        {
                                            config.ScenePresets[presetIdx].Name = clean;
                                            config.Save(baseDir);
                                            RebuildFilteredList(resetScroll: false);
                                        }
                                    }
                                }, config.ScenePresets[presetIdx].Name);
                            }
                            else if (choice == 3 && presetIdx >= 0 && presetIdx < config.ScenePresets.Count)
                            {
                                config.ScenePresets.RemoveAt(presetIdx);
                                config.Save(baseDir);
                                RebuildFilteredList(resetScroll: false);
                            }
                        }
                    },
                    CanFavorite = false
                });
            }
            var bots = bridge.GetBotStatusSnapshot();
            for (int i = 0; i < bots.Length; i++)
            {
                string[] parts = bots[i].Split('|');
                string nick = parts.Length > 1 ? parts[1] : $"Bot #{i}";
                string st = parts.Length > 2 ? parts[2] : "Joined";
                list.Add(new FeatureItem { Id = $"roster_{i}", Title = $"#{i} {nick}", Category = "Roster", Initial = nick.Length > 0 ? nick.Substring(0, 1).ToUpper() : "B", IsToggle = false, ActionLabel = () => "Bot", StatusText = () => st, CanFavorite = false });
            }
            var logs = bridge.GetRecentLogsSnapshot();
            for (int i = logs.Length - 1; i >= 0 && i >= logs.Length - 12; i--)
            {
                string line = logs[i];
                list.Add(new FeatureItem { Id = $"log_{i}", Title = line.Length > 42 ? line.Substring(0, 42) + "..." : line, Category = "Logs", Initial = "L", IsToggle = false, ActionLabel = () => "Log", StatusText = () => "", CanFavorite = false });
            }
            return list;
        }

        private List<FeatureItem> BuildBotsItems()
        {
            var list = new List<FeatureItem>
            {
                new FeatureItem { Id = "bot_summon", Title = "Summon Bots", Category = "Core", Initial = "S", IsToggle = true, IsOn = () => bridge.Summoned, StatusText = () => $"{bridge.EngineJoinedCount}/{bridge.BotCount} active", OnPrimary = () => { if (bridge.Summoned) bridge.DisconnectBots(); else bridge.SummonBots(); } },
                new FeatureItem { Id = "bot_count", Title = "Bot Count", Category = "Core", Initial = "B", IsToggle = false, ActionLabel = () => $"{bridge.BotCount}", StatusText = () => $"{bridge.BotCount} BananaBots (saved)", DropdownFactory = () => new DropdownSpec { Title = "BOT COUNT", GetOptions = () => { var a = new string[20]; for (int i = 0; i < 20; i++) a[i] = i == 0 ? "1 Bot" : $"{i + 1} Bots"; return a; }, GetSelectedIndex = () => Mathf.Clamp(bridge.BotCount - 1, 0, 19), OnSelectIndex = idx => { bridge.BotCount = Mathf.Clamp(idx + 1, 1, 20); SaveAllConfig(); } } },
                new FeatureItem { Id = "bot_name", Title = "Bot Name", Category = "Core", Initial = "N", IsToggle = false, ActionLabel = () => "Edit", StatusText = () => $"{bridge.Nickname} (saved)", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Bot nickname", SubmitLabel = "Save", Placeholder = "BananaBot", MaxLength = 24, OnSubmit = txt => { string nm = (txt ?? "").Trim(); if (nm.Length == 0) nm = "BananaBot"; bridge.Nickname = nm; bridge.RefreshAppearanceNow(); SaveAllConfig(); } }, bridge.Nickname) },
                new FeatureItem
                {
                    Id = "bot_color_pick",
                    Title = "Bot Color",
                    Category = "Core",
                    Initial = "C",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => bridge.ColorMode == 0 ? $"Custom {MenuConfig.ToHexRgb(bridge.CustomBotColor)}" : $"{BotBridgeClient.ColorModeLabels[Mathf.Clamp(bridge.ColorMode, 0, BotBridgeClient.ColorModeLabels.Length - 1)]}",
                    OnPrimary = () => ToggleInlineDrawerById("bot_color_pick"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => bridge.CustomBotColor,
                        c => { bridge.CustomBotColor = c; config.BotColorR = c.r; config.BotColorG = c.g; config.BotColorB = c.b; bridge.ColorMode = 0; bridge.RefreshAppearanceNow(); },
                        "Match Accent",
                        () => config.GetAccentColor(),
                        () => new DropdownSpec
                        {
                            Title = "Bot color presets",
                            GetOptions = () => MenuConfig.BotColorPresetNames,
                            GetSelectedIndex = () => Mathf.Clamp(config.BotColorPresetIndex, 0, MenuConfig.BotColorPresetNames.Length - 1),
                            OnSelectIndex = idx => { config.ApplyBotColorPreset(idx); bridge.CustomBotColor = config.GetCustomBotColor(); bridge.ColorMode = 0; bridge.RefreshAppearanceNow(); SaveAllConfig(); }
                        },
                        () => { config.ApplyBotColorPreset(0); bridge.CustomBotColor = config.GetCustomBotColor(); bridge.ColorMode = 0; bridge.RefreshAppearanceNow(); })
                },
                new FeatureItem { Id = "bot_mirror", Title = "Mirror Target", Category = "Core", Initial = "M", IsToggle = true, IsOn = () => bridge.CopyMovement, StatusText = () => bridge.CopyMovement ? BotBridgeClient.MirrorDelayPresetLabels[Mathf.Clamp(bridge.MirrorDelayPreset, 0, BotBridgeClient.MirrorDelayPresetLabels.Length - 1)] : "Off", OnPrimary = () => { bool enable = !bridge.CopyMovement; if (enable) { bridge.ClearConflictingMovementForModeSwitch(); bridge.CopyMovement = true; bridge.ApplyMirrorDelayPreset(bridge.MirrorDelayPreset); } else { bridge.CopyMovement = false; } bridge.PushStateImmediate(); }, DropdownFactory = CreateMirrorDelayDropdownSpec },
                new FeatureItem { Id = "bot_mirror_preset", Title = "Mirror Delay Preset", Category = "Core", Initial = "D", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.MirrorDelayPresetLabels[Mathf.Clamp(bridge.MirrorDelayPreset, 0, BotBridgeClient.MirrorDelayPresetLabels.Length - 1)], DropdownFactory = CreateMirrorDelayDropdownSpec },
                new FeatureItem { Id = "bot_freeze", Title = "Freeze Bots", Category = "Core", Initial = "F", IsToggle = true, IsOn = () => bridge.FreezeBots, StatusText = () => bridge.FreezeBots ? "Frozen in place" : "Moving", OnPrimary = () => bridge.FreezeBots = !bridge.FreezeBots },
                new FeatureItem { Id = "bot_tp", Title = "TP Bots To Me", Category = "Core", Initial = "T", IsToggle = false, ActionLabel = () => "TP", StatusText = () => $"Target: {bridge.TargetLabel}", OnPrimary = () => bridge.TeleportBotsToMe() },
                new FeatureItem { Id = "bot_follow", Title = "Walk Sim Follow", Category = "Core", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 5 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Tight front-row follow", OnPrimary = () => SetMode(5), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() },
                new FeatureItem { Id = "bot_follow_spacing", Title = "Follow Spacing", Category = "Core", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.FollowSpacing:0.00}m", StatusText = () => BotBridgeClient.FollowSpacingLabels[Mathf.Clamp(bridge.GetFollowSpacingPresetIndex(), 0, BotBridgeClient.FollowSpacingLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "FOLLOW SPACING (IN FRONT)", GetOptions = () => BotBridgeClient.FollowSpacingLabels, GetSelectedIndex = () => bridge.GetFollowSpacingPresetIndex(), OnSelectIndex = idx => { bridge.FollowSpacing = BotBridgeClient.FollowSpacingPresets[Mathf.Clamp(idx, 0, BotBridgeClient.FollowSpacingPresets.Length - 1)]; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "bot_joyfly", Title = "Joystick Fly", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 11 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "VR thumbstick 3D flight", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(11); } },
                new FeatureItem { Id = "bot_joywalk", Title = "Joystick WalkSim", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 12 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Drive knuckle-walk", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(12); } },
                new FeatureItem { Id = "bot_flee", Title = "WalkSim Away", Category = "Core", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 13 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Walk away from target", OnPrimary = () => SetMode(13) },
                new FeatureItem { Id = "ai_mode_roam", Title = "AI Roam & Talk (Local LLM)", Category = "AI", Initial = "A", IsToggle = true, IsOn = () => bridge.Mode == 30 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => bridge.AiModelWarm ? $"{bridge.AiActiveModel} ({bridge.AiLastLatencyMs}ms) · A* pathing" : "Fast local Ollama + real-time A* pathing", OnPrimary = () => { if (bridge.Mode == 30) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Roam & Talk", config, bridge, console, () => { bridge.AiListenEnabled = true; SetMode(30); bridge.WarmupAiModel(); SaveAllConfig(); }); }, CanFavorite = true },
                new FeatureItem { Id = "ai_mode_bipedal_ai", Title = "AI Bipedal Monke (Local LLM)", Category = "AI", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 79 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "2-bot legged AI walk + live local LLM voice", OnPrimary = () => { if (bridge.Mode == 79) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Bipedal Monke", config, bridge, console, () => { bridge.AiListenEnabled = true; SetMode(79); bridge.WarmupAiModel(); SaveAllConfig(); }); }, CanFavorite = true },
                new FeatureItem { Id = "ai_mode_stand", Title = "AI Stand Still & Talk", Category = "AI", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 45 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Stationary local LLM speaker with gestures", OnPrimary = () => { if (bridge.Mode == 45) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Stand Still & Talk", config, bridge, console, () => { bridge.AiListenEnabled = true; SetMode(45); bridge.WarmupAiModel(); SaveAllConfig(); }); }, CanFavorite = true },
                new FeatureItem { Id = "ai_listen_toggle", Title = "AI Voice Listening", Category = "AI", Initial = "V", IsToggle = true, IsOn = () => bridge.AiListenEnabled, StatusText = () => bridge.AiListenEnabled ? (bridge.AiIsSpeaking ? "Speaking reply..." : bridge.AiIsThinking ? "Thinking (local LLM)..." : "Listening to lobby voice") : "OFF", OnPrimary = () => { if (bridge.AiListenEnabled) { bridge.AiListenEnabled = false; bridge.PushStateImmediate(); SaveAllConfig(); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Voice Listening", config, bridge, console, () => { bridge.AiListenEnabled = true; bridge.WarmupAiModel(); bridge.PushStateImmediate(); SaveAllConfig(); }); }, CanFavorite = true },
                new FeatureItem { Id = "ai_ask_prompt", Title = "Ask AI (Type / Quick)", Category = "AI", Initial = "Q", IsToggle = false, ActionLabel = () => "Ask", StatusText = () => string.IsNullOrEmpty(bridge.AiActiveModel) ? "Fast local Ollama instant answer" : $"Model: {bridge.AiActiveModel} ({bridge.AiLastLatencyMs}ms)", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Ask BananaBot AI", SubmitLabel = "Ask", Placeholder = "Ask anything or say hi...", MaxLength = 200, KeepOpenOnSubmit = false, ShowStopTts = true, OnSubmit = txt => AiLoggingGui.RequestEnableAiWithWarning("Ask AI", config, bridge, console, () => bridge.AskAiFromMenu(txt)) }), DropdownFactory = () => new DropdownSpec { Title = "QUICK AI PROMPTS", GetOptions = () => BotBridgeClient.AiQuickPrompts, GetSelectedIndex = () => 0, OnSelectIndex = idx => AiLoggingGui.RequestEnableAiWithWarning("Ask AI", config, bridge, console, () => bridge.AskAiFromMenu(BotBridgeClient.AiQuickPrompts[Mathf.Clamp(idx, 0, BotBridgeClient.AiQuickPrompts.Length - 1)])) }, CanFavorite = true },
                new FeatureItem { Id = "ai_local_model", Title = "Local AI Model", Category = "AI", Initial = "M", IsToggle = false, ActionLabel = () => string.IsNullOrEmpty(bridge.AiActiveModel) ? "Auto" : bridge.AiActiveModel, StatusText = () => bridge.AiIsPulling ? bridge.AiPullStatus : (bridge.AiModelWarm ? $"Warm · {bridge.AiLastLatencyMs}ms last reply" : "Pick small fast model for instant replies"), DropdownFactory = () => new DropdownSpec { Title = "LOCAL OLLAMA MODEL", GetOptions = () => new[] { "Auto Fastest", "qwen2.5:0.5b", "llama3.2:1b", "llama3.2:latest" }, GetSelectedIndex = () => { string m = config?.AiLocalModelName ?? ""; return m == "qwen2.5:0.5b" ? 1 : m == "llama3.2:1b" ? 2 : m == "llama3.2:latest" ? 3 : 0; }, OnSelectIndex = idx => { string chosen = idx == 1 ? "qwen2.5:0.5b" : idx == 2 ? "llama3.2:1b" : idx == 3 ? "llama3.2:latest" : ""; if (config != null) config.AiLocalModelName = chosen; bridge.SetAiLocalModel(chosen); SaveAllConfig(); } }, CanFavorite = true },
                new FeatureItem { Id = "ai_log_gui", Title = "AI Logging GUI (F7)", Category = "AI", Initial = "L", IsToggle = true, IsOn = () => config != null && config.AiLoggingGuiEnabled, StatusText = () => (config != null && config.AiLoggingGuiEnabled) ? "ON — Live chat, bot POV, minimap & path" : "OFF — Press F7 to toggle anytime", OnPrimary = () => { if (config != null) { config.AiLoggingGuiEnabled = !config.AiLoggingGuiEnabled; SaveAllConfig(); } }, CanFavorite = true },
                new FeatureItem { Id = "bot_parkour", Title = "Wall-Climb Parkour", Category = "Core", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 101 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Follows 3D climb & ledge trail", OnPrimary = () => SetMode(101) },
                new FeatureItem { Id = "bot_punch_mod", Title = "Punch Mod (Ragdoll)", Category = "Core", Initial = "P", IsToggle = true, IsOn = () => bridge.Mode == 102 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"Swing hands to fling ({bridge.PunchStrength:0.##}x)", OnPrimary = () => SetMode(102) },
                new FeatureItem { Id = "bot_punch_str", Title = "Punch Strength", Category = "Core", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.PunchStrength:0.##}x", StatusText = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.PunchStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.PunchStrength - MenuConfig.PunchStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return MenuConfig.PunchStrengthLabels[best]; }, DropdownFactory = () => new DropdownSpec { Title = "PUNCH STRENGTH", GetOptions = () => MenuConfig.PunchStrengthLabels, GetSelectedIndex = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.PunchStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.PunchStrength - MenuConfig.PunchStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return best; }, OnSelectIndex = idx => { bridge.PunchStrength = MenuConfig.PunchStrengthPresets[Mathf.Clamp(idx, 0, MenuConfig.PunchStrengthPresets.Length - 1)]; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "bot_pc_punch", Title = "PC Punch Nearest Bot", Category = "Core", Initial = "F", IsToggle = false, ActionLabel = () => "Punch", StatusText = () => $"Fling bot within 5m ({bridge.PunchStrength:0.##}x)", OnPrimary = () => { bridge.PunchNearestBotFromPc(); }, CanFavorite = false },
                new FeatureItem { Id = "bot_panic_reset", Title = "Panic Reset All", Category = "Core", Initial = "!", IsToggle = false, ActionLabel = () => "Reset", StatusText = () => "Recall + stop audio/TTS + reset scale", OnPrimary = () => bridge.PanicResetAll(), CanFavorite = false },
                new FeatureItem { Id = "tts_say", Title = "Type & Say (TTS)", Category = "Core", Initial = "T", IsToggle = false, ActionLabel = () => "Keyboard", StatusText = () => bridge.TtsWaitForTarget ? "In-game keyboard (waits target)" : "In-game keyboard (instant TTS)", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = bridge.TtsWaitForTarget ? "TTS keyboard (waits for target)" : "TTS keyboard", SubmitLabel = "Send", Placeholder = "Type what bots should say", MaxLength = 280, KeepOpenOnSubmit = true, ShowStopTts = true, OnSubmit = txt => bridge.SpeakTtsFromMenu(txt) }), DropdownFactory = () => new DropdownSpec { Title = "Quick TTS phrases", GetOptions = () => QuickTtsPhrases, GetSelectedIndex = () => 0, OnSelectIndex = idx => bridge.SpeakTtsFromMenu(QuickTtsPhrases[Mathf.Clamp(idx, 0, QuickTtsPhrases.Length - 1)]) } },
                new FeatureItem { Id = "tts_wait_target", Title = "TTS Wait Target", Category = "Core", Initial = "W", IsToggle = true, IsOn = () => bridge.TtsWaitForTarget, StatusText = () => bridge.TtsWaitForTarget ? "Waits for target to stop" : "Speaks immediately", OnPrimary = () => { bridge.TtsWaitForTarget = !bridge.TtsWaitForTarget; SaveAllConfig(); } },
                new FeatureItem { Id = "tts_stop", Title = "Stop TTS", Category = "Core", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => "Cancel queued/active TTS", OnPrimary = () => bridge.StopTtsFromMenu(), CanFavorite = false },
                new FeatureItem { Id = "party_conga", Title = "Conga Line", Category = "Party", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 31 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "WalkSim trail + ripple", OnPrimary = () => SetMode(31) },
                new FeatureItem { Id = "party_rlgl", Title = "Red Light Green Light", Category = "Party", Initial = "R", IsToggle = true, IsOn = () => bridge.Mode == 32 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "TTS host + catches movers", OnPrimary = () => SetMode(32) },
                new FeatureItem { Id = "party_simon", Title = "AI Simon Says", Category = "Party", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 47 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Host calls actions + trick rounds", OnPrimary = () => { if (bridge.Mode == 47) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Simon Says", config, bridge, console, () => { SetMode(47); bridge.WarmupAiModel(); }); } },
                new FeatureItem { Id = "party_trivia", Title = "AI Trivia & Quiz Host", Category = "Party", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 53 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "TTS quiz + voice scoring", OnPrimary = () => { if (bridge.Mode == 53) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Trivia Host", config, bridge, console, () => { SetMode(53); bridge.WarmupAiModel(); }); } },
                new FeatureItem { Id = "party_narrator", Title = "AI Lobby Narrator", Category = "Party", Initial = "N", IsToggle = true, IsOn = () => bridge.Mode == 54 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Live sports commentary", OnPrimary = () => { if (bridge.Mode == 54) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Lobby Narrator", config, bridge, console, () => { SetMode(54); bridge.WarmupAiModel(); }); } },
                new FeatureItem { Id = "party_hero", Title = "Sync Hero / Cheer Squad", Category = "Party", Initial = "H", IsToggle = true, IsOn = () => bridge.Mode == 55 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "6 routines + wave ripple", OnPrimary = () => SetMode(55) },
                new FeatureItem { Id = "party_domino", Title = "Domino / Mexican Wave", Category = "Party", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 66 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Staggered stadium ripple", OnPrimary = () => SetMode(66) },
                new FeatureItem { Id = "party_flips", Title = "Backflip / Cartwheel Troupe", Category = "Party", Initial = "F", IsToggle = true, IsOn = () => bridge.Mode == 67 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Airborne flips & cartwheels", OnPrimary = () => SetMode(67) },
                new FeatureItem { Id = "party_break", Title = "Breakdance Crew", Category = "Party", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 68 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "180° grounded headspins", OnPrimary = () => SetMode(68) },
                new FeatureItem { Id = "party_hconga", Title = "Hand-Holding Conga Chain", Category = "Party", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 69 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Dual grabbable linked hands", OnPrimary = () => SetMode(69) },
                new FeatureItem { Id = "party_matrix", Title = "Zero-G Moonwalk / Matrix", Category = "Party", Initial = "Z", IsToggle = true, IsOn = () => bridge.Mode == 70 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Slow-mo -62° lean-back", OnPrimary = () => SetMode(70) },
                new FeatureItem { Id = "party_highfive", Title = "High-Five / Fist-Bump", Category = "Party", Initial = "H", IsToggle = true, IsOn = () => bridge.Mode == 33 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Raise hand near bot", OnPrimary = () => SetMode(33) },
                new FeatureItem { Id = "party_vip", Title = "VIP Bodyguards", Category = "Party", Initial = "V", IsToggle = true, IsOn = () => bridge.Mode == 34 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "V-formation escort", OnPrimary = () => SetMode(34) },
                new FeatureItem { Id = "party_boombox", Title = "Boombox Concert Circle", Category = "Party", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 94 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Bass-reactive pulsing music ring", OnPrimary = () => SetMode(94) },
                new FeatureItem { Id = "party_ghost_persona", Title = "Ghost Persona Pack", Category = "Party", Initial = "G", IsToggle = true, IsOn = () => bridge.Mode == 95 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => MenuConfig.GhostPersonaLabels[Mathf.Clamp(bridge.GhostPersona, 0, MenuConfig.GhostPersonaLabels.Length - 1)], OnPrimary = () => SetMode(95), DropdownFactory = () => new DropdownSpec { Title = "GHOST PERSONA", GetOptions = () => MenuConfig.GhostPersonaLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.GhostPersona, 0, MenuConfig.GhostPersonaLabels.Length - 1), OnSelectIndex = idx => { bridge.GhostPersona = Mathf.Clamp(idx, 0, MenuConfig.GhostPersonaLabels.Length - 1); SaveAllConfig(); SetMode(95); } } },
                new FeatureItem { Id = "party_echo_ghost", Title = "Echo Ghost (Voice Parrot)", Category = "Party", Initial = "E", IsToggle = true, IsOn = () => bridge.Mode == 96 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Repeats nearby voice w/ eerie echo", OnPrimary = () => SetMode(96) },
                new FeatureItem { Id = "party_ghost_seq", Title = "Ghost Event Sequencer", Category = "Party", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 97 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "6-stage scare choreography", OnPrimary = () => { if (bridge.Mode == 97) SetMode(0); else bridge.TriggerGhostSequence(); } },
                new FeatureItem { Id = "party_ghost_seq_restart", Title = "Restart Ghost Sequence", Category = "Party", Initial = "R", IsToggle = false, ActionLabel = () => "Start", StatusText = () => "Re-run from Stage 0 (Perch)", OnPrimary = () => bridge.TriggerGhostSequence(), CanFavorite = false },
                new FeatureItem { Id = "party_cheer", Title = "Cheerleader Squad", Category = "Party", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 35 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Jump/sprint TTS hype", OnPrimary = () => SetMode(35) },
                new FeatureItem { Id = "party_parkour", Title = "Parkour 3D Trail", Category = "Party", Initial = "P", IsToggle = true, IsOn = () => bridge.Mode == 36 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Replays your 3D path", OnPrimary = () => SetMode(36) },
                new FeatureItem { Id = "party_freeze", Title = "Musical Freeze-Dance", Category = "Party", Initial = "M", IsToggle = true, IsOn = () => bridge.Mode == 37 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Freezes on music pause", OnPrimary = () => SetMode(37) },
                new FeatureItem { Id = "party_tour", Title = "AI Tour Guide", Category = "Party", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 38 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"Stop: {BotBridgeClient.TourStopLabels[Mathf.Clamp(bridge.TourStopIndex, 0, BotBridgeClient.TourStopLabels.Length - 1)]}", OnPrimary = () => { if (bridge.Mode == 38) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Tour Guide", config, bridge, console, () => { SetMode(38); bridge.WarmupAiModel(); }); }, DropdownFactory = () => new DropdownSpec { Title = "TOUR LANDMARK", GetOptions = () => BotBridgeClient.TourStopLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.TourStopIndex, 0, BotBridgeClient.TourStopLabels.Length - 1), OnSelectIndex = idx => { bridge.TourStopIndex = Mathf.Clamp(idx, 0, BotBridgeClient.TourStopLabels.Length - 1); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "party_sky", Title = "3D Sky Shapes", Category = "Party", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 39 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => BotBridgeClient.SkyShapeLabels[Mathf.Clamp(bridge.SkyShapeMode, 0, BotBridgeClient.SkyShapeLabels.Length - 1)], OnPrimary = () => SetMode(39), DropdownFactory = () => new DropdownSpec { Title = "3D SKY SHAPE", GetOptions = () => BotBridgeClient.SkyShapeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.SkyShapeMode, 0, BotBridgeClient.SkyShapeLabels.Length - 1), OnSelectIndex = idx => { bridge.SkyShapeMode = Mathf.Clamp(idx, 0, BotBridgeClient.SkyShapeLabels.Length - 1); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "party_gesture", Title = "Gesture Companion", Category = "Party", Initial = "G", IsToggle = true, IsOn = () => bridge.Mode == 40 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Waves, nods & points back", OnPrimary = () => SetMode(40) },
                new FeatureItem { Id = "party_wallcling", Title = "Wall-Cling Climb", Category = "Party", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 41 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Spider-Man crawls walls/trees", OnPrimary = () => SetMode(41) },
                new FeatureItem { Id = "party_tramp", Title = "Trampoline Bounce", Category = "Party", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 42 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Higher hops + mid-air flips", OnPrimary = () => SetMode(42) },
                new FeatureItem { Id = "party_invmirror", Title = "Inverted Mirror", Category = "Party", Initial = "I", IsToggle = true, IsOn = () => bridge.Mode == 43 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Upside-down swapped limbs", OnPrimary = () => SetMode(43) },
                new FeatureItem { Id = "party_coaster", Title = "Roller Coaster", Category = "Construct", Initial = "R", IsToggle = true, IsOn = () => bridge.Mode == 44 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => bridge.FormationControlMode == 1 ? "Joystick loop-the-loop" : "Auto 3D loop-the-loop", OnPrimary = () => SetMode(44), DropdownFactory = CreateHeightDropdownSpec },
                new FeatureItem { Id = "bot_shadows", Title = "Shadow Clones", Category = "Core", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 6 && !bridge.CopyMovement && !bridge.FreezeBots, OnPrimary = () => SetMode(6) },
                new FeatureItem { Id = "bot_angel", Title = "Weeping Angel", Category = "Core", Initial = "A", IsToggle = true, IsOn = () => bridge.Mode == 7 && !bridge.CopyMovement && !bridge.FreezeBots, OnPrimary = () => SetMode(7) },
                new FeatureItem
                {
                    Id = "bot_head_totem",
                    Title = "Head-Stack Totem (On Me)",
                    Category = "Core",
                    Initial = "T",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 123 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Bots stack & balance on your head",
                    OnPrimary = () =>
                    {
                        if (bridge.Mode == 123 && !bridge.CopyMovement && !bridge.FreezeBots)
                        {
                            SetMode(0);
                        }
                        else
                        {
                            bridge.TargetMode = 0;
                            bridge.FormationControlMode = 0;
                            SetMode(123);
                        }
                    },
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer(),
                    CanFavorite = true
                },
                new FeatureItem { Id = "bot_piggy", Title = "Piggyback Totem", Category = "Core", Initial = "P", IsToggle = true, IsOn = () => bridge.Mode == 8 && !bridge.CopyMovement && !bridge.FreezeBots, OnPrimary = () => SetMode(8) },
                new FeatureItem
                {
                    Id = "bot_bees",
                    Title = "BEES Hive Swarm",
                    Category = "Core",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 9 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => $"{BotBridgeClient.BeeStyleLabels[Mathf.Clamp(bridge.BeeStyle, 0, BotBridgeClient.BeeStyleLabels.Length - 1)]} | {BotBridgeClient.BeeTeleportDelayLabels[Mathf.Clamp(bridge.BeeTeleportDelayIdx, 0, BotBridgeClient.BeeTeleportDelayLabels.Length - 1)]}",
                    OnPrimary = () => SetMode(9),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BEES STYLE",
                        GetOptions = () => BotBridgeClient.BeeStyleLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BeeStyle, 0, BotBridgeClient.BeeStyleLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.BeeStyle = Mathf.Clamp(idx, 0, BotBridgeClient.BeeStyleLabels.Length - 1); bridge.PushStateImmediate(); }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_bees_tp_delay",
                    Title = "Bees TP Delay",
                    Category = "Core",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => BotBridgeClient.BeeTeleportDelayLabels[Mathf.Clamp(bridge.BeeTeleportDelayIdx, 0, BotBridgeClient.BeeTeleportDelayLabels.Length - 1)],
                    StatusText = () => "Time between teleports (0.777s = ii exact)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BEES TELEPORT DELAY",
                        GetOptions = () => BotBridgeClient.BeeTeleportDelayLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BeeTeleportDelayIdx, 0, BotBridgeClient.BeeTeleportDelayLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.BeeTeleportDelayIdx = Mathf.Clamp(idx, 0, BotBridgeClient.BeeTeleportDelayLabels.Length - 1); bridge.PushStateImmediate(); }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_bees_tp_height",
                    Title = "Bees TP Height",
                    Category = "Core",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => BotBridgeClient.BeeTeleportHeightLabels[Mathf.Clamp(bridge.BeeTeleportHeightIdx, 0, BotBridgeClient.BeeTeleportHeightLabels.Length - 1)],
                    StatusText = () => "Height above target (1.0m = ii exact)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BEES TELEPORT HEIGHT",
                        GetOptions = () => BotBridgeClient.BeeTeleportHeightLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BeeTeleportHeightIdx, 0, BotBridgeClient.BeeTeleportHeightLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.BeeTeleportHeightIdx = Mathf.Clamp(idx, 0, BotBridgeClient.BeeTeleportHeightLabels.Length - 1); bridge.PushStateImmediate(); }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_bees_sync",
                    Title = "Bees Sync All Bots",
                    Category = "Core",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => bridge.BeeSyncAll,
                    StatusText = () => bridge.BeeSyncAll ? "Synced Swarm (same target)" : "Independent Chaos",
                    OnPrimary = () => { bridge.BeeSyncAll = !bridge.BeeSyncAll; bridge.PushStateImmediate(); },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_bees_include_me",
                    Title = "Bees Include Me",
                    Category = "Core",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => bridge.BeeIncludeMe,
                    StatusText = () => bridge.BeeIncludeMe ? "Includes menu user" : "Other players only",
                    OnPrimary = () => { bridge.BeeIncludeMe = !bridge.BeeIncludeMe; bridge.PushStateImmediate(); },
                    CanFavorite = true
                },
                new FeatureItem { Id = "bot_bees_ghost_preset", Title = "Fake Ghost BEES Preset", Category = "Core", Initial = "B", IsToggle = false, ActionLabel = () => "Spawn", StatusText = () => "Mode 9 + Bright Yellow + Name 'BEE'", OnPrimary = () => bridge.ActivateFakeGhostBeesPreset(), CanFavorite = true },
                new FeatureItem
                {
                    Id = "bot_ghost_blink",
                    Title = "Ghost Blink Teleport",
                    Category = "Core",
                    Initial = "G",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 122 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => $"Blink step: {BotBridgeClient.GhostBlinkSpeedLabels[Mathf.Clamp(bridge.GhostBlinkSpeedIdx, 0, BotBridgeClient.GhostBlinkSpeedLabels.Length - 1)]}",
                    OnPrimary = () => SetMode(122),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "GHOST BLINK SPEED",
                        GetOptions = () => BotBridgeClient.GhostBlinkSpeedLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.GhostBlinkSpeedIdx, 0, BotBridgeClient.GhostBlinkSpeedLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.GhostBlinkSpeedIdx = Mathf.Clamp(idx, 0, BotBridgeClient.GhostBlinkSpeedLabels.Length - 1); bridge.PushStateImmediate(); }
                    },
                    CanFavorite = true
                },
                new FeatureItem { Id = "bot_jumpscare", Title = "Jumpscare", Category = "Core", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 10 && !bridge.CopyMovement && !bridge.FreezeBots, OnPrimary = () => SetMode(10) },
                new FeatureItem { Id = "bot_blind", Title = "Block Vision", Category = "Core", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 4 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "0.75m in front", OnPrimary = () => SetMode(4) },
                new FeatureItem { Id = "bot_orbit", Title = "Orbit Target", Category = "Orbit", Initial = "O", IsToggle = true, IsOn = () => bridge.Mode == 2 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => BotBridgeClient.OrbitStyleNames[Mathf.Clamp(bridge.OrbitStyle, 0, BotBridgeClient.OrbitStyleNames.Length - 1)], OnPrimary = () => SetMode(2), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() },
                new FeatureItem { Id = "orb_style", Title = "Orbit Style", Category = "Orbit", Initial = "O", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.OrbitStyleNames[Mathf.Clamp(bridge.OrbitStyle, 0, BotBridgeClient.OrbitStyleNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "CIRCLE / ORBIT STYLE", GetOptions = () => BotBridgeClient.OrbitStyleNames, GetSelectedIndex = () => Mathf.Clamp(bridge.OrbitStyle, 0, BotBridgeClient.OrbitStyleNames.Length - 1), OnSelectIndex = idx => bridge.OrbitStyle = Mathf.Clamp(idx, 0, BotBridgeClient.OrbitStyleNames.Length - 1) } },
                new FeatureItem { Id = "orb_radius", Title = "Orbit Radius", Category = "Orbit", Initial = "R", IsToggle = false, ActionLabel = () => $"{bridge.Radius}m", StatusText = () => "Auto-scales by count", DropdownFactory = () => new DropdownSpec { Title = "ORBIT RADIUS", GetOptions = () => new[] { "1m", "2m", "3m", "4m", "5m", "6m", "7m", "8m" }, GetSelectedIndex = () => Mathf.Clamp(bridge.Radius - 1, 0, 7), OnSelectIndex = idx => bridge.Radius = Mathf.Clamp(idx + 1, 1, 8) } },
                new FeatureItem { Id = "orb_speed", Title = "Orbit Speed", Category = "Orbit", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.OrbitSpeed}", DropdownFactory = () => new DropdownSpec { Title = "ORBIT SPEED", GetOptions = () => new[] { "2 (Slow)", "6 (Normal)", "10 (Fast)", "14 (Turbo)", "18 (Max)" }, GetSelectedIndex = () => bridge.OrbitSpeed <= 4 ? 0 : bridge.OrbitSpeed <= 8 ? 1 : bridge.OrbitSpeed <= 12 ? 2 : bridge.OrbitSpeed <= 16 ? 3 : 4, OnSelectIndex = idx => { int[] v = { 2, 6, 10, 14, 18 }; bridge.OrbitSpeed = v[Mathf.Clamp(idx, 0, 4)]; } } },
                new FeatureItem { Id = "orb_height", Title = "Orbit Height", Category = "Orbit", Initial = "H", IsToggle = false, ActionLabel = () => $"{bridge.OrbitYOffset:+0.0;-0.0;0}m", StatusText = () => "Orbit mode only", DropdownFactory = CreateHeightDropdownSpec },
                new FeatureItem { Id = "orb_walkspd", Title = "Walk Speed", Category = "Orbit", Initial = "W", IsToggle = false, ActionLabel = () => $"{bridge.WalkSpeed}", DropdownFactory = () => new DropdownSpec { Title = "WALK SPEED", GetOptions = () => new[] { "3 (Walk)", "6 (Jog)", "9 (Run)", "12 (Sprint)", "15 (Fast)", "18 (Max)" }, GetSelectedIndex = () => Mathf.Clamp((bridge.WalkSpeed - 1) / 3, 0, 5), OnSelectIndex = idx => { int[] v = { 3, 6, 9, 12, 15, 18 }; bridge.WalkSpeed = v[Mathf.Clamp(idx, 0, 5)]; } } },
                new FeatureItem { Id = "orb_autodance", Title = "Orbit Auto-Dance", Category = "Orbit", Initial = "D", IsToggle = true, IsOn = () => bridge.OrbitAutoDance, StatusText = () => bridge.OrbitAutoDance ? "Cycles dances every 12s" : "Off", OnPrimary = () => { bridge.OrbitAutoDance = !bridge.OrbitAutoDance; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "construct_colortheme", Title = "Formation Color Themes", Category = "Construct", Initial = "C", IsToggle = true, IsOn = () => bridge.FormationColorTheme, StatusText = () => bridge.FormationColorTheme ? "Auto per-formation palette" : "Off", OnPrimary = () => { bridge.FormationColorTheme = !bridge.FormationColorTheme; bridge.PushStateImmediate(); } }
            };

            // All 16 Multi-Bot Constructs (Modes 14..29) - separate Follow Target vs Joystick Only cards
            string[] constructShort = {
                "Centipede", "Combined Helicopter", "Sky Dragon", "Giant Mech", "Fighter Jet",
                "Rolling Wheel", "Spider / Scorpion", "Tank Treads", "Spinning UFO", "Inchworm",
                "Human Pyramid", "Conveyor Belt", "Tornado Vortex", "Domino Chain", "Stadium Wave", "Boxing Spar"
            };
            for (int i = 0; i < constructShort.Length; i++)
            {
                int modeIdx = 14 + i;
                string title = constructShort[i];
                bool hasHeight = modeIdx == 15 || modeIdx == 16 || modeIdx == 18 || modeIdx == 22 || modeIdx == 25 || modeIdx == 26;
                if (modeIdx == 29)
                {
                    list.Add(new FeatureItem
                    {
                        Id = $"construct_{modeIdx}",
                        Title = title,
                        Category = "Construct",
                        Initial = "B",
                        IsToggle = true,
                        IsOn = () => bridge.Mode == modeIdx && !bridge.CopyMovement && !bridge.FreezeBots,
                        StatusText = () => "Bob, weave & punch",
                        OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(modeIdx); }
                    });
                    continue;
                }

                // Follow Target card
                list.Add(new FeatureItem
                {
                    Id = $"construct_follow_{modeIdx}",
                    Title = $"{title} (Follow)",
                    Category = "Construct",
                    Initial = title.Substring(0, 1),
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => hasHeight ? $"Follow · Height {bridge.OrbitYOffset:+0.0;-0.0;0}m" : "Follows target only",
                    OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(modeIdx); },
                    DropdownFactory = hasHeight ? (Func<DropdownSpec>)CreateHeightDropdownSpec : null,
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });

                // Joystick Only card
                list.Add(new FeatureItem
                {
                    Id = $"construct_joy_{modeIdx}",
                    Title = $"{title} (Joystick)",
                    Category = "Joystick",
                    Initial = "J",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => modeIdx == 15
                        ? $"L-Stick Move · R-Stick Alt/Yaw · {bridge.OrbitYOffset:+0.0;-0.0;0}m"
                        : (hasHeight ? $"Stick only · Height {bridge.OrbitYOffset:+0.0;-0.0;0}m" : "Joystick only (stays put)"),
                    OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(modeIdx); },
                    DropdownFactory = hasHeight ? (Func<DropdownSpec>)CreateHeightDropdownSpec : null,
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });
            }

            // All 5 New Multi-Bot Combinations (Modes 48..52) - Follow & Joystick cards
            string[] newConstructShort = { "Pirate Ship", "Gorilla Train", "Cobra / Hydra", "Monster Truck", "Ferris Wheel" };
            for (int i = 0; i < newConstructShort.Length; i++)
            {
                int modeIdx = 48 + i;
                string title = newConstructShort[i];
                list.Add(new FeatureItem
                {
                    Id = $"construct_follow_{modeIdx}",
                    Title = $"{title} (Follow)",
                    Category = "Construct",
                    Initial = title.Substring(0, 1),
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Follows target only",
                    OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(modeIdx); },
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });
                list.Add(new FeatureItem
                {
                    Id = $"construct_joy_{modeIdx}",
                    Title = $"{title} (Joystick)",
                    Category = "Joystick",
                    Initial = "J",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Joystick only (stays put)",
                    OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(modeIdx); },
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });
            }

            // All 10 Approved Vehicles & Giant Combinations (Modes 56..65) - Follow & Joystick cards
            string[] v2Short =
            {
                "Rocket Ship", "Hot Air Balloon", "Submarine", "Speedboat", "Giant Tarantula",
                "Giant T-Rex", "Party Bus", "Giant Windmill", "Magic Carpet", "Boxing Godzilla"
            };
            bool[] v2Air = { true, true, true, false, false, false, false, false, true, false };
            for (int i = 0; i < v2Short.Length; i++)
            {
                int modeIdx = 56 + i;
                string title = v2Short[i];
                bool isAir = v2Air[i];
                list.Add(new FeatureItem
                {
                    Id = $"construct_follow_{modeIdx}",
                    Title = $"{title} (Follow)",
                    Category = "Construct",
                    Initial = title.Substring(0, 1),
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => isAir ? $"Air rideable · {bridge.OrbitYOffset:+0.0;-0.0;0}m" : "Grounded · Rideable seat",
                    OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(modeIdx); },
                    DropdownFactory = isAir ? (Func<DropdownSpec>)CreateHeightDropdownSpec : null,
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });
                list.Add(new FeatureItem
                {
                    Id = $"construct_joy_{modeIdx}",
                    Title = $"{title} (Joystick)",
                    Category = "Joystick",
                    Initial = "J",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == modeIdx && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => isAir ? $"Stick fly · {bridge.OrbitYOffset:+0.0;-0.0;0}m" : "Joystick only (stays put)",
                    OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(modeIdx); },
                    DropdownFactory = isAir ? (Func<DropdownSpec>)CreateHeightDropdownSpec : null,
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer()
                });
            }

            // Gun & Pin features
            list.Add(new FeatureItem { Id = "bot_mech_suit", Title = "Rideable Mech Suit", Category = "Construct", Initial = "M", IsToggle = true, IsOn = () => bridge.Mode == 71 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Exoskeleton around your body", OnPrimary = () => { if (bridge.Mode == 71 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(71); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_sky_bridge", Title = "Sky Bridge / Stairs", Category = "Construct", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 72 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => bridge.BridgeSlope <= 0.02f ? "Flat Suspension Bridge" : "Rising Sky Stairs", OnPrimary = () => { if (bridge.Mode == 72 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(72); }, DropdownFactory = () => new DropdownSpec { Title = "BRIDGE / STAIRS SLOPE", GetOptions = () => MenuConfig.BridgeSlopeLabels, GetSelectedIndex = () => bridge.BridgeSlope <= 0.02f ? 0 : (bridge.BridgeSlope >= 0.40f ? 2 : 1), OnSelectIndex = idx => { bridge.BridgeSlope = MenuConfig.BridgeSlopeValues[Mathf.Clamp(idx, 0, MenuConfig.BridgeSlopeValues.Length - 1)]; SaveAllConfig(); bridge.PushStateImmediate(); } }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer(includeBridgeSlope: true) });
            list.Add(new FeatureItem { Id = "bot_ufo_beam", Title = "UFO Tractor Beam", Category = "Construct", Initial = "U", IsToggle = true, IsOn = () => bridge.Mode == 73 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Hovering saucer + rideable lift bot", OnPrimary = () => { if (bridge.Mode == 73 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(73); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_catapult", Title = "Catapult / Trebuchet", Category = "Construct", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 74 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grounded frame + rideable arm", OnPrimary = () => { if (bridge.Mode == 74 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(74); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_catapult_fire", Title = "Fire Catapult Launch", Category = "Construct", Initial = "F", IsToggle = false, ActionLabel = () => "Launch", StatusText = () => "Swings catapult arm forward", OnPrimary = () => bridge.FireCatapult(), CanFavorite = false });
            list.Add(new FeatureItem { Id = "bot_clock", Title = "Giant Analog Clock", Category = "Construct", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 75 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Live hour/min hands (Orbit >=9 turbo)", OnPrimary = () => { if (bridge.Mode == 75 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(75); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_custom_form", Title = "Custom Formation", Category = "Construct", Initial = "F", IsToggle = true, IsOn = () => bridge.Mode == 76 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"{(bridge.CustomFormationOffsets?.Count ?? 0)} saved slot offsets", OnPrimary = () => { if (bridge.Mode == 76 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(76); } });
            list.Add(new FeatureItem { Id = "bot_tag_evader", Title = "Tag Evader AI", Category = "Core", Initial = "E", IsToggle = true, IsOn = () => bridge.Mode == 77 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Sprints, jukes & taunts pursuers", OnPrimary = () => { if (bridge.Mode == 77 && !bridge.CopyMovement && !bridge.FreezeBots) SetMode(0); else SetMode(77); } });
            list.Add(new FeatureItem { Id = "bot_bipedal_follow", Title = "Bipedal Monke (Follow)", Category = "Construct", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 78 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "2-bot linked legs + walk anim", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(78); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_joy", Title = "Bipedal Monke (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 78 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "2-bot linked legs + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(78); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_scaled_follow", Title = "Scaled Bipedal Monke (Follow)", Category = "Construct", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 85 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "All bots scale into 1 giant monke", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(85); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_scaled_joy", Title = "Scaled Bipedal Monke (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 85 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Count-scaled giant + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(85); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_kingkong_follow", Title = "Rideable King Kong (Follow)", Category = "Construct", Initial = "K", IsToggle = true, IsOn = () => bridge.Mode == 86 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Scaled giant + shoulder ride seat", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(86); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_kingkong_joy", Title = "Rideable King Kong (Joystick)", Category = "Joystick", Initial = "K", IsToggle = true, IsOn = () => bridge.Mode == 86 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Ride & steer giant gorilla", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(86); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_jetwings_fly", Title = "Flying Wing / Jet Pack (BarkFly)", Category = "Joystick", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 87 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Left stick move, Right stick up/down", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(87); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_scaled_spider_follow", Title = "Scaled Spider / Hydra (Follow)", Category = "Construct", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 88 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Legs & heads scale with bot count", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(88); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_scaled_spider_joy", Title = "Scaled Spider / Hydra (Joystick)", Category = "Joystick", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 88 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Count-scaled spider + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(88); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_throne_follow", Title = "Monke Throne / Chariot (Follow)", Category = "Construct", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 89 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Hovering seat + royal escort guards", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(89); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_throne_joy", Title = "Monke Throne / Chariot (Joystick)", Category = "Joystick", Initial = "T", IsToggle = true, IsOn = () => bridge.Mode == 89 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Drive floating royal chariot", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(89); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_mount_seat", Title = "Mount / Dismount Construct Seat", Category = "Construct", Initial = "R", IsToggle = true, IsOn = () => bridge.IsRidingConstruct, StatusText = () => "Ride King Kong shoulder / Monke Throne", OnPrimary = () => { if (bridge.Mode == 86 || bridge.Mode == 89) bridge.IsRidingConstruct = !bridge.IsRidingConstruct; }, CanFavorite = false });
            list.Add(new FeatureItem { Id = "bot_trampoline", Title = "Bot Trampoline / Launch Pad", Category = "Construct", Initial = "L", IsToggle = true, IsOn = () => bridge.Mode == 90 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Step on bot pad for high bounce launch", OnPrimary = () => SetMode(90), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_boxing", Title = "Bipedal Fight Club", Category = "Construct", Initial = "F", IsToggle = true, IsOn = () => bridge.Mode == 91 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Two 2-bot bipedal monkes box + crowd", OnPrimary = () => SetMode(91), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_squad_follow", Title = "Bipedal Squad Sync (Follow)", Category = "Construct", Initial = "V", IsToggle = true, IsOn = () => bridge.Mode == 92 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Synced V-formation bipedal squad", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(92); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_squad_joy", Title = "Bipedal Squad Sync (Joystick)", Category = "Joystick", Initial = "V", IsToggle = true, IsOn = () => bridge.Mode == 92 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Drive V-formation bipedal squad", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(92); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_grabbable", Title = "Grabbable Linked Bipedal", Category = "Construct", Initial = "G", IsToggle = true, IsOn = () => bridge.Mode == 93 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grab & orient 2-bot bipedal + pose limbs", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(93); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_gatling_gun", Title = "Bot Gatling Gun (Minigun)", Category = "Combat", Initial = "G", IsToggle = true, IsOn = () => bridge.Mode == 128 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Spinning rotary barrel firing rapid bots", OnPrimary = () => SetMode(bridge.Mode == 128 ? 0 : 128), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_cannon", Title = "Bot Cannon", Category = "Combat", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 127 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Stacked cylinder cannon attached to hand", OnPrimary = () => SetMode(bridge.Mode == 127 ? 0 : 127), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_fling", Title = "Bot Fling (Punch & Throw)", Category = "Combat", Initial = "F", IsToggle = true, IsOn = () => bridge.Mode == 129 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Punch or flick to fling bots across map", OnPrimary = () => SetMode(bridge.Mode == 129 ? 0 : 129), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_monkey_gun", Title = "Monkey Gun", Category = "Combat", Initial = "M", IsToggle = true, IsOn = () => bridge.Mode == 132 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Compact hand gun shooting bot rounds", OnPrimary = () => SetMode(bridge.Mode == 132 ? 0 : 132), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_fullbox", Title = "Fullbox", Category = "Construct", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 131 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "3D enclosing box cage around target", OnPrimary = () => SetMode(bridge.Mode == 131 ? 0 : 131), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_eagle", Title = "Eagle", Category = "Construct", Initial = "E", IsToggle = true, IsOn = () => bridge.Mode == 133 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Giant V-winged eagle circling overhead", OnPrimary = () => SetMode(bridge.Mode == 133 ? 0 : 133), CanFavorite = true });
            list.Add(new FeatureItem { Id = "bot_orbit_wave", Title = "Orbit Wave", Category = "Core", Initial = "O", IsToggle = true, IsOn = () => bridge.Mode == 134 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "3D sine-wave orbital ring around target", OnPrimary = () => SetMode(bridge.Mode == 134 ? 0 : 134), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_line_up", Title = "Line Up", Category = "Core", Initial = "L", IsToggle = true, IsOn = () => bridge.Mode == 135 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Straight squad salute line facing target", OnPrimary = () => SetMode(bridge.Mode == 135 ? 0 : 135) });
            list.Add(new FeatureItem { Id = "bot_circle", Title = "Circle", Category = "Core", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 136 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grounded circle surrounding target", OnPrimary = () => SetMode(bridge.Mode == 136 ? 0 : 136), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_mode_escalator", Title = "Bot Escalator / Staircase", Category = "Construct", Initial = "E", IsToggle = true, IsOn = () => bridge.Mode == 106 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Rising diagonal stepping bots", OnPrimary = () => SetMode(106), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_mode_cubecage", Title = "3D Rotating Cube Cage", Category = "Construct", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 107 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Tesseract corner cage around target", OnPrimary = () => SetMode(107), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_mode_swarmwings", Title = "Bot Swarm Wings", Category = "Construct", Initial = "W", IsToggle = true, IsOn = () => bridge.Mode == 108 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Flapping angel wings behind target", OnPrimary = () => SetMode(108), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_mode_gianthand", Title = "Massive Floating Gorilla Hand", Category = "Construct", Initial = "H", IsToggle = true, IsOn = () => bridge.Mode == 109 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"{BotBridgeClient.GiantHandSideLabels[Mathf.Clamp(bridge.GiantHandSide, 0, 2)]} | Scale {bridge.GiantHandScale:0.0}x | Air {bridge.GiantHandHeight:0.0}m", OnPrimary = () => SetMode(109), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_giant_avatar", Title = "Giant Gorilla Avatar (Full Body)", Category = "Construct", Initial = "G", IsToggle = true, IsOn = () => bridge.Mode == 121 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"Head + torso + dual live hands | Scale {bridge.GiantHandScale:0.0}x | Air {bridge.GiantHandHeight:0.0}m", OnPrimary = () => SetMode(121), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer(), CanFavorite = true });
            list.Add(new FeatureItem
            {
                Id = "bot_gianthand_side",
                Title = "Giant Hand Side",
                Category = "Construct",
                Initial = "H",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.GiantHandSideLabels[Mathf.Clamp(bridge.GiantHandSide, 0, 2)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "GIANT HAND SIDE",
                    GetOptions = () => BotBridgeClient.GiantHandSideLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.GiantHandSide, 0, 2),
                    OnSelectIndex = idx => bridge.SetGiantHandSide(idx)
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "bot_gianthand_scale",
                Title = "Giant Hand Scale",
                Category = "Construct",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => $"{bridge.GiantHandScale:0.0}x",
                StatusText = () => "Cycle size 0.5x to 2.5x",
                OnPrimary = () => bridge.AdjustGiantHandScale(bridge.GiantHandScale >= 2.4f ? -2.0f : 0.25f),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "bot_gianthand_height",
                Title = "Giant Hand Air Height",
                Category = "Construct",
                Initial = "A",
                IsToggle = false,
                ActionLabel = () => $"{bridge.GiantHandHeight:0.0}m",
                StatusText = () => "Cycle floating air height 1.0m to 5.5m",
                OnPrimary = () => bridge.AdjustGiantHandHeight(bridge.GiantHandHeight >= 5.2f ? -4.2f : 0.6f),
                CanFavorite = true
            });
            list.Add(new FeatureItem { Id = "bot_ai_bipedal", Title = "AI Bipedal Monke (Voice + Walk)", Category = "Core", Initial = "A", IsToggle = true, IsOn = () => bridge.Mode == 79 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => bridge.AiListenEnabled ? $"{BotBridgeClient.AiListenModeLabels[Mathf.Clamp(bridge.AiListenMode, 0, 2)]} | 2-Bot AI Legs" : "2-Bot linked AI walk", OnPrimary = () => { if (bridge.Mode == 79) { SetMode(0); return; } AiLoggingGui.RequestEnableAiWithWarning("AI Bipedal Monke", config, bridge, console, () => { bridge.AiListenEnabled = true; SetMode(79); bridge.WarmupAiModel(); SaveAllConfig(); }); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem
            {
                Id = "bot_bipedal_gait",
                Title = "Bipedal Gait / Stance",
                Category = "Construct",
                Initial = "G",
                IsToggle = false,
                ActionLabel = () => MenuConfig.BipedalGaitLabels[Mathf.Clamp(bridge.BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1)],
                StatusText = () => "Walk, Jog, Sprint, Stomp, Crouch, Sit, Hop",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "Bipedal gait & stance",
                    GetOptions = () => MenuConfig.BipedalGaitLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.BipedalGait = Mathf.Clamp(idx, 0, MenuConfig.BipedalGaitLabels.Length - 1); SaveAllConfig(); bridge.PushStateImmediate(); }
                }
            });
            list.Add(new FeatureItem { Id = "bot_slender_follow", Title = "Giant Slenderman (Follow)", Category = "Construct", Initial = "S", IsToggle = true, IsOn = () => bridge.Mode == 80 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "3-bot tall stalker + stilts", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(80); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_slender_joy", Title = "Giant Slenderman (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 80 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "3-bot stalker + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(80); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_centaur_follow", Title = "4-Bot Centaur (Follow)", Category = "Construct", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 81 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "4 walking legs + rider torso", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(81); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_centaur_joy", Title = "4-Bot Centaur (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 81 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "4-bot centaur + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(81); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_dance_follow", Title = "Bipedal Emote Dancer (Follow)", Category = "Construct", Initial = "D", IsToggle = true, IsOn = () => bridge.Mode == 82 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grounded legs + Fortnite emotes", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(82); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_dance_joy", Title = "Bipedal Emote Dancer (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 82 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Emoting upper + stick walk", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(82); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_mirror_follow", Title = "Bipedal Mirror Clone (Follow)", Category = "Construct", Initial = "M", IsToggle = true, IsOn = () => bridge.Mode == 83 && bridge.FormationControlMode == 0 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "2-bot legs + mirrors your arms", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(83); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_mirror_joy", Title = "Bipedal Mirror Clone (Joystick)", Category = "Joystick", Initial = "J", IsToggle = true, IsOn = () => bridge.Mode == 83 && bridge.FormationControlMode == 1 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Mirrors upper + stick drive", OnPrimary = () => { bridge.FormationControlMode = 1; SetMode(83); }, InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            list.Add(new FeatureItem { Id = "bot_bipedal_tag", Title = "Linked Bipedal Tag Evader", Category = "Core", Initial = "E", IsToggle = true, IsOn = () => bridge.Mode == 84 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "2-bot legs sprint & juke away", OnPrimary = () => SetMode(84), InlineDrawerFactory = () => CreateOrbitRigInlineDrawer() });
            // Bot Tag Mods (automated RPC_ReportTag + 1-frame snap)
            list.Add(new FeatureItem { Id = "tag_gun", Title = "Bot Tag Gun", Category = "Tag", Initial = "T", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.BotTagGun, StatusText = () => string.IsNullOrEmpty(bridge.TagGunTargetName) ? "Shoot player to snap-tag" : $"Last: {bridge.TagGunTargetName}", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.BotTagGun ? GunMode.Off : GunMode.BotTagGun });
            list.Add(new FeatureItem { Id = "tag_all", Title = "Bot Tag All", Category = "Tag", Initial = "A", IsToggle = true, IsOn = () => bridge.TagAll, StatusText = () => "Infected bots sweep & tag lobby", OnPrimary = () => { bridge.TagAll = !bridge.TagAll; bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "tag_aura", Title = "Bot Tag Aura", Category = "Tag", Initial = "R", IsToggle = true, IsOn = () => bridge.TagAura, StatusText = () => $"Auto-tag within {bridge.TagAuraRadius:0.0} m", OnPrimary = () => { bridge.TagAura = !bridge.TagAura; bridge.PushStateImmediate(); }, InlineDrawerFactory = () => CreateTagAuraInlineDrawer() });
            list.Add(new FeatureItem { Id = "tag_target", Title = "Bot Tag Target / Nearest", Category = "Tag", Initial = "N", IsToggle = true, IsOn = () => bridge.TagTarget, StatusText = () => "Hunt selected or nearest untagged", OnPrimary = () => { bridge.TagTarget = !bridge.TagTarget; bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "tag_flick", Title = "Bot Flick Tag", Category = "Tag", Initial = "F", IsToggle = true, IsOn = () => bridge.FlickTag, StatusText = () => "Reach hand up to 4.8m (no warp)", OnPrimary = () => { bridge.FlickTag = !bridge.FlickTag; bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "tag_autoinfect", Title = "Bot Auto-Infect (Tag Self)", Category = "Tag", Initial = "I", IsToggle = true, IsOn = () => bridge.AutoInfectBots, StatusText = () => "Snap untagged bots to lava monke", OnPrimary = () => { bridge.AutoInfectBots = !bridge.AutoInfectBots; bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "tag_neverme", Title = "Never Tag Me (Safe)", Category = "Tag", Initial = "S", IsToggle = true, IsOn = () => bridge.TagNeverMe, StatusText = () => "Protect self from auto tag mods", OnPrimary = () => { bridge.TagNeverMe = !bridge.TagNeverMe; config.TagNeverMe = bridge.TagNeverMe; SaveAllConfig(); bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "gun_choreo", Title = "Choreographer Gun", Category = "Gun", Initial = "C", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.RecordFormation, StatusText = () => $"Tap spots ({bridge.CustomFormationOffsets?.Count ?? 0}/{bridge.BotCount})", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.RecordFormation ? GunMode.Off : GunMode.RecordFormation });
            list.Add(new FeatureItem { Id = "gun_choreo_clr", Title = "Clear Custom Formation", Category = "Gun", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => "Reset saved 3D offsets", OnPrimary = () => { bridge.CustomFormationOffsets?.Clear(); SaveAllConfig(); bridge.PushStateImmediate(); }, CanFavorite = false });
            list.Add(new FeatureItem { Id = "gun_lineup", Title = "Line-Up Gun", Category = "Gun", Initial = "L", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.LineUpBots, StatusText = () => $"{YellowGunLib.LineUpSpacingLabels[Mathf.Clamp(gun.GetLineUpSpacingPresetIndex(), 0, YellowGunLib.LineUpSpacingLabels.Length - 1)]} · Tap or drag", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.LineUpBots ? GunMode.Off : GunMode.LineUpBots, DropdownFactory = () => new DropdownSpec { Title = "LINE-UP SPACING", GetOptions = () => YellowGunLib.LineUpSpacingLabels, GetSelectedIndex = () => gun.GetLineUpSpacingPresetIndex(), OnSelectIndex = idx => { gun.LineUpSpacing = YellowGunLib.LineUpSpacingPresets[Mathf.Clamp(idx, 0, YellowGunLib.LineUpSpacingPresets.Length - 1)]; SaveAllConfig(); } } });
            list.Add(new FeatureItem { Id = "gun_pinall", Title = "Pin All Gun", Category = "Gun", Initial = "P", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.PlacePinAll, StatusText = () => YellowGunLib.FormationLabels[Mathf.Clamp(gun.FormationIndex, 0, YellowGunLib.FormationLabels.Length - 1)], OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.PlacePinAll ? GunMode.Off : GunMode.PlacePinAll, DropdownFactory = () => new DropdownSpec { Title = "PIN FORMATION", GetOptions = () => YellowGunLib.FormationLabels, GetSelectedIndex = () => Mathf.Clamp(gun.FormationIndex, 0, YellowGunLib.FormationLabels.Length - 1), OnSelectIndex = idx => { gun.FormationIndex = Mathf.Clamp(idx, 0, YellowGunLib.FormationLabels.Length - 1); SaveAllConfig(); } } });
            list.Add(new FeatureItem { Id = "gun_pinsingle", Title = "Pin Single Gun", Category = "Gun", Initial = "1", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.PlacePinSingle, StatusText = () => $"Next Slot #{gun.NextPinSlot}", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.PlacePinSingle ? GunMode.Off : GunMode.PlacePinSingle });
            list.Add(new FeatureItem { Id = "gun_drag", Title = "Drag Bots Gun", Category = "Gun", Initial = "D", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.DragBots, OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.DragBots ? GunMode.Off : GunMode.DragBots });
            list.Add(new FeatureItem { Id = "gun_target", Title = "Target Select Gun", Category = "Gun", Initial = "T", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.SelectTarget, OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.SelectTarget ? GunMode.Off : GunMode.SelectTarget });
            list.Add(new FeatureItem { Id = "gun_stare", Title = "Stare At Gun", Category = "Gun", Initial = "E", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.StareAtPoint, StatusText = () => gun.ActiveMode == GunMode.StareAtPoint ? "Hold trigger to aim eyes" : "Aim point stare", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.StareAtPoint ? GunMode.Off : GunMode.StareAtPoint });
            list.Add(new FeatureItem { Id = "gun_pinme", Title = "Pin Formation At Me", Category = "Gun", Initial = "F", IsToggle = false, ActionLabel = () => "Pin", OnPrimary = () => gun.PinAtPlayer() });
            list.Add(new FeatureItem { Id = "gun_clear", Title = "Clear All Pins", Category = "Gun", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", OnPrimary = () => { bridge.SlotTargets.Clear(); bridge.SlotRotations.Clear(); bridge.FreezeBots = false; bridge.PushStateImmediate(); } });

            // Unmodded-visible (Vanilla FX - non-spam items only; Hoverboard & FX Spam moved to Beta tab)
            list.Add(new FeatureItem { Id = "vfx_bot_br", Title = "Bot Friendship Bracelet (SS)", Category = "Vanilla FX", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => bridge.BotBraceletMode == 4 ? "Particle Spam [BETA]" : BotBridgeClient.SafeBraceletModeLabels[Mathf.Clamp(bridge.BotBraceletMode, 0, BotBridgeClient.SafeBraceletModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT BRACELET", GetOptions = () => BotBridgeClient.SafeBraceletModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotBraceletMode, 0, BotBridgeClient.SafeBraceletModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotBraceletMode = idx; bridge.PushStateImmediate(); } } });
            list.Add(new FeatureItem { Id = "vfx_bot_watch", Title = "Bot Builder Watch & Shelves", Category = "Vanilla FX", Initial = "W", IsToggle = true, IsOn = () => bridge.BotBuilderWatch, StatusText = () => "Sci-fi forearm gear anywhere", OnPrimary = () => { bridge.BotBuilderWatch = !bridge.BotBuilderWatch; bridge.PushStateImmediate(); } });
            list.Add(new FeatureItem { Id = "vfx_bot_face", Title = "Bot Monke Face / Chatter", Category = "Vanilla FX", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.MonkeFaceModeLabels[Mathf.Clamp(bridge.BotMonkeFaceMode, 0, BotBridgeClient.MonkeFaceModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT MONKE FACE", GetOptions = () => BotBridgeClient.MonkeFaceModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotMonkeFaceMode, 0, BotBridgeClient.MonkeFaceModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotMonkeFaceMode = idx; bridge.PushStateImmediate(); } } });
            list.Add(new FeatureItem { Id = "vfx_bot_ik", Title = "Bot Expressive Elbow IK", Category = "Vanilla FX", Initial = "I", IsToggle = true, IsOn = () => bridge.BotExpressiveIk, StatusText = () => "Torso sway & animated elbows", OnPrimary = () => { bridge.BotExpressiveIk = !bridge.BotExpressiveIk; bridge.PushStateImmediate(); } });

            // Local Menu User (Self SS) non-spam Vanilla FX
            list.Add(new FeatureItem { Id = "vfx_me_br", Title = "My Friendship Bracelet (SS)", Category = "Vanilla FX", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => bridge.LocalBraceletMode == 4 ? "Particle Spam [BETA]" : BotBridgeClient.SafeBraceletModeLabels[Mathf.Clamp(bridge.LocalBraceletMode, 0, BotBridgeClient.SafeBraceletModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY BRACELET", GetOptions = () => BotBridgeClient.SafeBraceletModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalBraceletMode, 0, BotBridgeClient.SafeBraceletModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalBraceletMode = idx } });
            list.Add(new FeatureItem { Id = "vfx_me_watch", Title = "My Builder Watch & Shelves", Category = "Vanilla FX", Initial = "W", IsToggle = true, IsOn = () => bridge.LocalBuilderWatch, StatusText = () => "Wear Blocks gear anywhere", OnPrimary = () => bridge.LocalBuilderWatch = !bridge.LocalBuilderWatch });
            list.Add(new FeatureItem { Id = "vfx_me_face", Title = "My Monke Face / Chatter", Category = "Vanilla FX", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.LocalMonkeFaceLabels[Mathf.Clamp(bridge.LocalMonkeFaceMode, 0, BotBridgeClient.LocalMonkeFaceLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY MONKE FACE", GetOptions = () => BotBridgeClient.LocalMonkeFaceLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalMonkeFaceMode, 0, BotBridgeClient.LocalMonkeFaceLabels.Length - 1), OnSelectIndex = idx => bridge.LocalMonkeFaceMode = idx } });

            return list;
        }

        private List<FeatureItem> BuildPosesItems()
        {
            return new List<FeatureItem>
            {
                new FeatureItem { Id = "pose_grab", Title = "Grab Bots", Category = "Grab", Initial = "G", IsToggle = true, IsOn = () => bridge.GrabBots, OnPrimary = () => { bridge.GrabBots = !bridge.GrabBots; if (bridge.GrabBots && gun != null && gun.ActiveMode != GunMode.Off) gun.ActiveMode = GunMode.Off; } },
                new FeatureItem { Id = "bot_bipedal_grabbable_grab", Title = "Grabbable Linked Bipedal (Pose)", Category = "Grab", Initial = "B", IsToggle = true, IsOn = () => bridge.Mode == 93 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grab body/limbs in 6-DOF linked bipedal", OnPrimary = () => { bridge.FormationControlMode = 0; SetMode(93); } },
                new FeatureItem { Id = "pose_others", Title = "Others Can Grab", Category = "Grab", Initial = "O", IsToggle = true, IsOn = () => bridge.AllowOthersGrab, OnPrimary = () => bridge.AllowOthersGrab = !bridge.AllowOthersGrab },
                new FeatureItem { Id = "pose_limbs", Title = "Grab Hands & Head", Category = "Grab", Initial = "H", IsToggle = true, IsOn = () => bridge.GrabHands || bridge.GrabHead, OnPrimary = () => { bool n = !(bridge.GrabHands || bridge.GrabHead); bridge.GrabHands = n; bridge.GrabHead = n; if (n && gun != null && gun.ActiveMode != GunMode.Off) gun.ActiveMode = GunMode.Off; } },
                new FeatureItem { Id = "pose_throw", Title = "Throw Physics", Category = "Grab", Initial = "T", IsToggle = true, IsOn = () => bridge.ThrowPhysics, OnPrimary = () => bridge.ThrowPhysics = !bridge.ThrowPhysics },
                new FeatureItem { Id = "pose_throw_str", Title = "Throw Strength", Category = "Grab", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.ThrowStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.ThrowStrength - MenuConfig.ThrowStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return MenuConfig.ThrowStrengthLabels[best]; }, DropdownFactory = () => new DropdownSpec { Title = "THROW STRENGTH", GetOptions = () => MenuConfig.ThrowStrengthLabels, GetSelectedIndex = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.ThrowStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.ThrowStrength - MenuConfig.ThrowStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return best; }, OnSelectIndex = idx => { bridge.ThrowStrength = MenuConfig.ThrowStrengthPresets[Mathf.Clamp(idx, 0, MenuConfig.ThrowStrengthPresets.Length - 1)]; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "pose_punch_mod", Title = "Punch Mod (Ragdoll)", Category = "Grab", Initial = "P", IsToggle = true, IsOn = () => bridge.Mode == 102 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => $"Ragdoll fling ({bridge.PunchStrength:0.##}x)", OnPrimary = () => SetMode(102) },
                new FeatureItem { Id = "pose_punch_str", Title = "Punch Strength", Category = "Grab", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.PunchStrength:0.##}x", StatusText = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.PunchStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.PunchStrength - MenuConfig.PunchStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return MenuConfig.PunchStrengthLabels[best]; }, DropdownFactory = () => new DropdownSpec { Title = "PUNCH STRENGTH", GetOptions = () => MenuConfig.PunchStrengthLabels, GetSelectedIndex = () => { int best = 0; float bestD = float.MaxValue; for (int i = 0; i < MenuConfig.PunchStrengthPresets.Length; i++) { float d = Mathf.Abs(bridge.PunchStrength - MenuConfig.PunchStrengthPresets[i]); if (d < bestD) { bestD = d; best = i; } } return best; }, OnSelectIndex = idx => { bridge.PunchStrength = MenuConfig.PunchStrengthPresets[Mathf.Clamp(idx, 0, MenuConfig.PunchStrengthPresets.Length - 1)]; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "pose_pc_punch", Title = "PC Punch Nearest Bot", Category = "Grab", Initial = "F", IsToggle = false, ActionLabel = () => "Punch", StatusText = () => "Fling nearest bot within 5m", OnPrimary = () => { bridge.PunchNearestBotFromPc(); }, CanFavorite = false },
                new FeatureItem { Id = "pose_rope_swing", Title = "Rope Swing (Real Physics)", Category = "Rig", Initial = "R", IsToggle = true, IsOn = () => bridge.Mode == 103 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Grab & swing nearest map rope", OnPrimary = () => SetMode(103) },
                new FeatureItem { Id = "pose_platform_ride", Title = "Moving Platform Ride", Category = "Rig", Initial = "M", IsToggle = true, IsOn = () => bridge.Mode == 104 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Zero-jitter lock to nearest surface", OnPrimary = () => SetMode(104) },
                new FeatureItem { Id = "pose_gravity", Title = "Gravity", Category = "Grab", Initial = "G", IsToggle = true, IsOn = () => bridge.GravityEnabled, OnPrimary = () => bridge.GravityEnabled = !bridge.GravityEnabled },
                new FeatureItem { Id = "pose_body", Title = "Body Pose", Category = "Body", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.BodyPoseLabels[Mathf.Clamp(bridge.BodyPoseMode, 0, BotBridgeClient.BodyPoseLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BODY POSE", GetOptions = () => BotBridgeClient.BodyPoseLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BodyPoseMode, 0, BotBridgeClient.BodyPoseLabels.Length - 1), OnSelectIndex = idx => bridge.BodyPoseMode = Mathf.Clamp(idx, 0, BotBridgeClient.BodyPoseLabels.Length - 1) } },
                new FeatureItem { Id = "pose_head", Title = "Head Pose / Spaz", Category = "Body", Initial = "H", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HeadPoseLabels[Mathf.Clamp(bridge.HeadPoseMode, 0, BotBridgeClient.HeadPoseLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "HEAD POSE / SPAZ", GetOptions = () => BotBridgeClient.HeadPoseLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.HeadPoseMode, 0, BotBridgeClient.HeadPoseLabels.Length - 1), OnSelectIndex = idx => bridge.HeadPoseMode = Mathf.Clamp(idx, 0, BotBridgeClient.HeadPoseLabels.Length - 1) } },
                new FeatureItem { Id = "pose_spaz", Title = "Spaz Whole Body", Category = "Body", Initial = "S", IsToggle = true, IsOn = () => bridge.BodyPoseMode == 6, OnPrimary = () => bridge.BodyPoseMode = bridge.BodyPoseMode == 6 ? 0 : 6 },
                new FeatureItem { Id = "pose_snap", Title = "Snap Bot Neck (180)", Category = "Body", Initial = "N", IsToggle = true, IsOn = () => bridge.NeckSnapped, OnPrimary = () => bridge.ToggleSnapNeck() },
                new FeatureItem { Id = "pose_rig", Title = "Rig Pose Preset", Category = "Rig", Initial = "R", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.RigPoseLabels[Mathf.Clamp(bridge.RigPosePreset, 0, BotBridgeClient.RigPoseLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "RIG POSE PRESET", GetOptions = () => BotBridgeClient.RigPoseLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.RigPosePreset, 0, BotBridgeClient.RigPoseLabels.Length - 1), OnSelectIndex = idx => bridge.RigPosePreset = Mathf.Clamp(idx, 0, BotBridgeClient.RigPoseLabels.Length - 1) } },
                new FeatureItem { Id = "pose_flip", Title = "Flip Trick (360°)", Category = "Rig", Initial = "F", IsToggle = false, ActionLabel = () => "Flip!", StatusText = () => BotBridgeClient.FlipStyleLabels[Mathf.Clamp(bridge.FlipStyle, 0, BotBridgeClient.FlipStyleLabels.Length - 1)], OnPrimary = () => bridge.TriggerFlip(), DropdownFactory = () => new DropdownSpec { Title = "FLIP STYLE", GetOptions = () => BotBridgeClient.FlipStyleLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.FlipStyle, 0, BotBridgeClient.FlipStyleLabels.Length - 1), OnSelectIndex = idx => bridge.FlipStyle = Mathf.Clamp(idx, 0, BotBridgeClient.FlipStyleLabels.Length - 1) } },
                new FeatureItem { Id = "pose_joytilt", Title = "Joystick Body Tilt", Category = "Body", Initial = "J", IsToggle = true, IsOn = () => bridge.BodyPoseMode == 12, StatusText = () => "Tilt pitch/roll w/ stick", OnPrimary = () => bridge.BodyPoseMode = bridge.BodyPoseMode == 12 ? 0 : 12 },
                new FeatureItem { Id = "pose_rec", Title = "Rig Anim Recorder", Category = "Rig", Initial = "R", IsToggle = true, IsOn = () => bridge.RigRecMode == 1, StatusText = () => bridge.GetRigRecStatusText(), OnPrimary = () => bridge.ToggleRigRecord() },
                new FeatureItem { Id = "pose_rec_play", Title = "Rig Anim Playback", Category = "Rig", Initial = "P", IsToggle = true, IsOn = () => bridge.RigRecMode == 2, StatusText = () => bridge.GetRigRecStatusText(), OnPrimary = () => bridge.ToggleRigPlayback() },
                new FeatureItem { Id = "pose_rec_stag", Title = "Rec Playback Stagger", Category = "Rig", Initial = "S", IsToggle = true, IsOn = () => bridge.RigRecStagger, OnPrimary = () => bridge.RigRecStagger = !bridge.RigRecStagger },
                new FeatureItem { Id = "pose_gesture", Title = "Hand Gesture", Category = "Rig", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.GestureLabels[Mathf.Clamp(bridge.HandGesture, 0, BotBridgeClient.GestureLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "HAND GESTURE", GetOptions = () => BotBridgeClient.GestureLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.HandGesture, 0, BotBridgeClient.GestureLabels.Length - 1), OnSelectIndex = idx => bridge.HandGesture = Mathf.Clamp(idx, 0, BotBridgeClient.GestureLabels.Length - 1) } },
                new FeatureItem { Id = "pose_owl", Title = "Owl Stare Mode", Category = "Rig", Initial = "O", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.OwlStareLabels[Mathf.Clamp(bridge.OwlStareMode, 0, BotBridgeClient.OwlStareLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "OWL STARE MODE", GetOptions = () => BotBridgeClient.OwlStareLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.OwlStareMode, 0, BotBridgeClient.OwlStareLabels.Length - 1), OnSelectIndex = idx => bridge.OwlStareMode = Mathf.Clamp(idx, 0, BotBridgeClient.OwlStareLabels.Length - 1) } },
                new FeatureItem { Id = "pose_fx", Title = "Rig FX", Category = "Rig", Initial = "X", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.RigFxLabels[Mathf.Clamp(bridge.RigFxMode, 0, BotBridgeClient.RigFxLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "RIG FX", GetOptions = () => BotBridgeClient.RigFxLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.RigFxMode, 0, BotBridgeClient.RigFxLabels.Length - 1), OnSelectIndex = idx => bridge.RigFxMode = Mathf.Clamp(idx, 0, BotBridgeClient.RigFxLabels.Length - 1) } },
                new FeatureItem { Id = "pose_decap", Title = "Decapitate Head", Category = "Rig", Initial = "D", IsToggle = true, IsOn = () => bridge.RigPosePreset == 8, OnPrimary = () => bridge.RigPosePreset = bridge.RigPosePreset == 8 ? 0 : 8 },
                new FeatureItem { Id = "pose_color", Title = "Bot Color Mode", Category = "Rig", Initial = "C", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.ColorModeLabels[Mathf.Clamp(bridge.ColorMode, 0, BotBridgeClient.ColorModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT COLOR MODE", GetOptions = () => BotBridgeClient.ColorModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.ColorMode, 0, BotBridgeClient.ColorModeLabels.Length - 1), OnSelectIndex = idx => { bridge.ColorMode = Mathf.Clamp(idx, 0, BotBridgeClient.ColorModeLabels.Length - 1); SaveAllConfig(); bridge.RefreshAppearanceNow(); } } },
                new FeatureItem { Id = "pose_nick", Title = "Copy Target Name", Category = "Rig", Initial = "N", IsToggle = true, IsOn = () => bridge.CopyTargetName, OnPrimary = () => { bridge.CopyTargetName = !bridge.CopyTargetName; SaveAllConfig(); bridge.RefreshAppearanceNow(); } },
                new FeatureItem { Id = "pose_vis", Title = "Audio Visualizer Mode", Category = "Rig", Initial = "V", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => $"{BotBridgeClient.VisualizerModeLabels[Mathf.Clamp(bridge.VisualizerMode, 0, 2)]} · Str {bridge.VisualizerStrength}", DropdownFactory = () => new DropdownSpec { Title = "AUDIO VISUALIZER MODE", GetOptions = () => BotBridgeClient.VisualizerModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.VisualizerMode, 0, 2), OnSelectIndex = idx => { bridge.VisualizerMode = Mathf.Clamp(idx, 0, 2); bridge.VisualizerEnabled = bridge.VisualizerMode > 0; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "pose_vis_str", Title = "Visualizer Strength", Category = "Rig", Initial = "S", IsToggle = false, ActionLabel = () => $"x{bridge.VisualizerStrength}", StatusText = () => "1 (Subtle) to 5 (Extreme)", DropdownFactory = () => new DropdownSpec { Title = "VISUALIZER STRENGTH", GetOptions = () => new[] { "1 (Subtle)", "2 (Light)", "3 (Normal)", "4 (Strong)", "5 (Extreme)" }, GetSelectedIndex = () => Mathf.Clamp(bridge.VisualizerStrength - 1, 0, 4), OnSelectIndex = idx => { bridge.VisualizerStrength = Mathf.Clamp(idx + 1, 1, 5); SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "pose_reset", Title = "Reset All Poses", Category = "Rig", Initial = "R", IsToggle = false, ActionLabel = () => "Reset", OnPrimary = () => bridge.ResetAllPoses() },

                // Legs (All Users - 1:1 Reference Bot Legs, Mode 124 Fused Pair, 2-Bot Puppet Avatar Ride & WalkSim)
                new FeatureItem
                {
                    Id = "bot_my_legs",
                    Title = "My Legs (Bot Legs + WalkSim)",
                    Category = "Legs",
                    Initial = "L",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 120 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => $"Holds you up on bot legs + WalkSim | Gait: {MenuConfig.BipedalGaitLabels[Mathf.Clamp(bridge.BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1)]}",
                    OnPrimary = () =>
                    {
                        if (bridge.Mode == 120 && !bridge.CopyMovement && !bridge.FreezeBots)
                        {
                            BananaLegsWalkSim.SetBotLegsWalkSim(false);
                            SetMode(0);
                        }
                        else
                        {
                            bridge.NemesisPuppetRide = false;
                            if (BananaLegsWalkSim.PuppetWalkSimEnabled)
                                BananaLegsWalkSim.SetPuppetWalkSim(false);
                            bridge.TargetMode = 0;
                            bridge.FormationControlMode = 0;
                            if (!QuestFullBodyTracker.Enabled)
                                BananaLegsWalkSim.SetBotLegsWalkSim(true);
                            SetMode(120);
                        }
                    },
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "MY LEGS GAIT / STANCE",
                        GetOptions = () => MenuConfig.BipedalGaitLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BipedalGait, 0, MenuConfig.BipedalGaitLabels.Length - 1),
                        OnSelectIndex = idx =>
                        {
                            bridge.BipedalGait = Mathf.Clamp(idx, 0, MenuConfig.BipedalGaitLabels.Length - 1);
                            SaveAllConfig();
                            bridge.PushStateImmediate();
                        }
                    },
                    InlineDrawerFactory = () => CreateOrbitRigInlineDrawer(),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_nemesis_fused_pair",
                    Title = "Legged Puppet (2 Bots)",
                    Category = "Legs",
                    Initial = "L",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 124 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "2 bots (upper + lower) from 1 tick loop = 0ms remote separation",
                    OnPrimary = () =>
                    {
                        if (bridge.Mode == 124 && !bridge.CopyMovement && !bridge.FreezeBots)
                        {
                            bridge.NemesisPuppetRide = false;
                            BananaLegsWalkSim.SetPuppetWalkSim(false);
                            SaveAllConfig();
                            SetMode(0);
                        }
                        else
                        {
                            if (QuestFullBodyTracker.Enabled)
                            {
                                QuestFullBodyTracker.Enabled = false;
                                config.QuestFullBodyLegs = false;
                                QuestFullBodyTracker.OnDisabledCleanup();
                            }
                            bridge.TargetMode = 0;
                            bridge.FormationControlMode = 0;
                            if (BananaLegsWalkSim.BotLegsWalkSimEnabled)
                                BananaLegsWalkSim.SetBotLegsWalkSim(false);
                            SetMode(124);
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_nemesis_puppet_ride",
                    Title = "2-Bot Puppet Avatar Ride (0ms)",
                    Category = "Legs",
                    Initial = "P",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 124 && bridge.NemesisPuppetRide,
                    StatusText = () => bridge.NemesisPuppetRide ? "RShift+> Main | Mic->Top, Emotes->Legs, Real Me Muted On Ground" : "RShift+> Switch | Mic->Top, Emotes->Legs, Real Me Muted On Ground",
                    OnPrimary = () =>
                    {
                        BananaLegsWalkSim.ActiveConsole = console;
                        BananaLegsWalkSim.TogglePuppetRideHotkey(console);
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_puppet_walksim_vr_safe",
                    Title = "Puppet WalkSim + Spider (WASD, VR-Safe)",
                    Category = "Legs",
                    Initial = "W",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.IsPuppetWalkSimActive,
                    StatusText = () => BananaLegsWalkSim.IsPuppetWalkSimActive
                        ? "WASD Move | Arrows/RMB Turn | I Spider | VR Movement Untouched"
                        : "Control 2-Bot Puppet w/ WASD + Spider without affecting VR",
                    OnPrimary = () =>
                    {
                        BananaLegsWalkSim.ActiveConsole = console;
                        BananaLegsWalkSim.SetPuppetWalkSim(!BananaLegsWalkSim.IsPuppetWalkSimActive, console);
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_legged_6bot_mech",
                    Title = "Puppet: 6-Bot Mech Armor",
                    Category = "Legs",
                    Initial = "M",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.PuppetMechMode,
                    StatusText = () => (bridge != null && bridge.PuppetMechMode)
                        ? "ON · 6-bot mech armor on Legged Puppet (Idea: v30n666_alt2)"
                        : "OFF · Add 6-bot mech armor to Legged Puppet (Idea: v30n666_alt2)",
                    OnPrimary = () =>
                    {
                        if (bridge == null) return;
                        bridge.PuppetMechMode = !bridge.PuppetMechMode;
                        if (bridge.PuppetMechMode)
                        {
                            if (BananaLegsWalkSim.IsFirstPerson)
                                BananaLegsWalkSim.SetFirstPersonViewPublic(false);
                            if (bridge.Mode != 124 || bridge.CopyMovement || bridge.FreezeBots)
                            {
                                bridge.TargetMode = 0;
                                bridge.FormationControlMode = 0;
                                SetMode(124);
                            }
                        }
                        SaveAllConfig();
                        bridge.PushStateImmediate();
                        console?.ShowToast(bridge.PuppetMechMode ? "Puppet 6-Bot Mech: ON (6 bots)" : "Puppet 6-Bot Mech: OFF", 1.8f);
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_puppet_camera_view",
                    Title = "Puppet / WalkSim 1st Person (V)",
                    Category = "Legs",
                    Initial = "V",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.IsFirstPerson,
                    StatusText = () => BananaLegsWalkSim.IsFirstPerson
                        ? "1st Person · Press V or click for 3rd Person"
                        : "3rd Person · Press V or click for 1st Person",
                    OnPrimary = () =>
                    {
                        BananaLegsWalkSim.SetFirstPersonViewPublic(!BananaLegsWalkSim.IsFirstPerson);
                        console?.ShowToast(BananaLegsWalkSim.IsFirstPerson ? "Camera: 1st Person" : "Camera: 3rd Person", 1.5f);
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_creature_snake",
                    Title = "Snake Mode (L)",
                    Category = "Legs",
                    Initial = "S",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.IsSnakeModeActive,
                    StatusText = () => BananaLegsWalkSim.IsSnakeModeActive
                        ? $"Prone slither active · Toggle: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSnake)}"
                        : $"Prone S-curve slithering snake · Key: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSnake)}",
                    OnPrimary = () => BananaLegsWalkSim.ToggleSnakeMode(console),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_creature_dog",
                    Title = "Dog 4-Leg Mode (J)",
                    Category = "Legs",
                    Initial = "D",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.IsDogModeActive,
                    StatusText = () => BananaLegsWalkSim.IsDogModeActive
                        ? $"4-leg trot/gallop active · Toggle: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimDog)}"
                        : $"Quadruped dog trot & Shift gallop · Key: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimDog)}",
                    OnPrimary = () => BananaLegsWalkSim.ToggleDogMode(console),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_creature_bird",
                    Title = "Bird Mode (O)",
                    Category = "Legs",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.IsBirdModeActive,
                    StatusText = () => BananaLegsWalkSim.IsBirdModeActive
                        ? $"Hold Space to flap & glide · Toggle: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimBird)}"
                        : $"Flapping wings & gentle glide flight · Key: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimBird)}",
                    OnPrimary = () => BananaLegsWalkSim.ToggleBirdMode(console),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_legged_punchable",
                    Title = "Legged Punchable Ragdoll (2-Bot)",
                    Category = "Legs",
                    Initial = "P",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.Mode == 125 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Punch any 2-bot legged gorilla to launch as tumbling ragdoll",
                    OnPrimary = () => SetMode(bridge.Mode == 125 ? 0 : 125),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_legged_beatdown",
                    Title = "Legged Punch Beatdown (2-Bot)",
                    Category = "Legs",
                    Initial = "H",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.Mode == 126 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "2-bot attacker winds up haymakers launching rival into ragdoll",
                    OnPrimary = () => SetMode(bridge.Mode == 126 ? 0 : 126),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_tall_spider",
                    Title = "Tall Spider (2-Bot)",
                    Category = "Legs",
                    Initial = "T",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.Mode == 130 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Towering lanky stilt spider stalking target",
                    OnPrimary = () => SetMode(bridge.Mode == 130 ? 0 : 130),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_legged_puppet_punchable",
                    Title = "Punchable Ragdoll on Legged Puppet",
                    Category = "Legs",
                    Initial = "R",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.LeggedPunchable,
                    StatusText = () => (bridge != null && bridge.LeggedPunchable)
                        ? "ON: Players can punch your Mode 124 Legged Puppet into ragdoll"
                        : "OFF: Mode 124 Legged Puppet ignores punches",
                    OnPrimary = () =>
                    {
                        if (bridge == null) return;
                        bridge.LeggedPunchable = !bridge.LeggedPunchable;
                        bridge.PushStateImmediate();
                        console?.ShowToast(bridge.LeggedPunchable ? "Puppet Punch Ragdoll: ON" : "Puppet Punch Ragdoll: OFF", 1.8f);
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "bot_legged_emotes_at_spawn",
                    Title = "Legged Emotes at Spawn Spot",
                    Category = "Legs",
                    Initial = "E",
                    IsToggle = true,
                    IsOn = () => bridge != null && bridge.LeggedEmotesAnchorAtSpawn,
                    StatusText = () => (bridge != null && bridge.LeggedEmotesAnchorAtSpawn)
                        ? "ON: Emotes switch bots to Legged & stay at trigger spot (like Travis Event)"
                        : "OFF: Only concert events anchor at your trigger spot",
                    OnPrimary = () =>
                    {
                        if (bridge == null) return;
                        bool next = !bridge.LeggedEmotesAnchorAtSpawn;
                        bridge.LeggedEmotesAnchorAtSpawn = next;
                        config.LeggedEmotesAnchorAtSpawn = next;
                        if (next && bridge.ActiveEmote >= 0)
                        {
                            bridge.CaptureConcertAnchor();
                            if (bridge.EngineJoinedCount >= 2 && bridge.Mode != 124)
                            {
                                bridge.TargetMode = 0;
                                bridge.FormationControlMode = 0;
                                SetMode(124);
                            }
                        }
                        else if (!next && !bridge.IsConcertEmoteIndex(bridge.ActiveEmote))
                        {
                            bridge.ClearConcertAnchor();
                        }
                        SaveAllConfig();
                        bridge.PushStateImmediate();
                        console?.ShowToast(next ? "Legged Emotes at Spawn: ON" : "Legged Emotes at Spawn: OFF", 1.8f);
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "beta_leg_ref_tune",
                    Title = "1:1 Reference Proportions & Sync",
                    Category = "Legs",
                    Initial = "T",
                    IsToggle = false,
                    ActionLabel = () => "Tune",
                    StatusText = () => $"Gap {BananaLegsWalkSim.LegTorsoGap:0.00}m  Knee {BananaLegsWalkSim.LegKneeBend:0.00}m",
                    OnPrimary = () => ToggleInlineDrawerById("beta_leg_ref_tune"),
                    InlineDrawerFactory = () => new InlineDrawerSpec
                    {
                        Sliders = new[]
                        {
                            new InlineSliderDef
                            {
                                Label = "Torso Gap",
                                Min = 0.24f,
                                Max = 0.52f,
                                Step = 0.01f,
                                Get = () => BananaLegsWalkSim.LegTorsoGap,
                                Set = v => { BananaLegsWalkSim.LegTorsoGap = Mathf.Clamp(v, 0.24f, 0.52f); config.LegTorsoGap = BananaLegsWalkSim.LegTorsoGap; SaveAllConfig(); bridge.PushStateImmediate(); },
                                Format = v => $"{v:0.00}m"
                            },
                            new InlineSliderDef
                            {
                                Label = "Knee Bend",
                                Min = 0.00f,
                                Max = 0.16f,
                                Step = 0.01f,
                                Get = () => BananaLegsWalkSim.LegKneeBend,
                                Set = v => { BananaLegsWalkSim.LegKneeBend = Mathf.Clamp(v, 0.00f, 0.16f); config.LegKneeBend = BananaLegsWalkSim.LegKneeBend; SaveAllConfig(); bridge.PushStateImmediate(); },
                                Format = v => $"{v:0.00}m"
                            }
                        },
                        Pills = new[]
                        {
                            new InlineSubPillDef
                            {
                                Label = "Fused 1:1",
                                IsOn = () => Mathf.Abs(BananaLegsWalkSim.LegTorsoGap - 0.34f) < 0.01f && Mathf.Abs(BananaLegsWalkSim.LegKneeBend - 0.00f) < 0.01f,
                                OnClick = () => { BananaLegsWalkSim.LegTorsoGap = 0.34f; BananaLegsWalkSim.LegKneeBend = 0.00f; BananaLegsWalkSim.LegHeadRotX = 165f; BananaLegsWalkSim.LegHeadRotY = 95f; BananaLegsWalkSim.LegHeadRotZ = -5f; config.LegTorsoGap = 0.34f; config.LegKneeBend = 0.00f; config.LegHeadRotX = 165f; config.LegHeadRotY = 95f; config.LegHeadRotZ = -5f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Tall Athletic",
                                IsOn = () => Mathf.Abs(BananaLegsWalkSim.LegTorsoGap - 0.42f) < 0.01f && Mathf.Abs(BananaLegsWalkSim.LegKneeBend - 0.00f) < 0.01f,
                                OnClick = () => { BananaLegsWalkSim.LegTorsoGap = 0.42f; BananaLegsWalkSim.LegKneeBend = 0.00f; BananaLegsWalkSim.LegHeadRotX = 165f; BananaLegsWalkSim.LegHeadRotY = 95f; BananaLegsWalkSim.LegHeadRotZ = -5f; config.LegTorsoGap = 0.42f; config.LegKneeBend = 0.00f; config.LegHeadRotX = 165f; config.LegHeadRotY = 95f; config.LegHeadRotZ = -5f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Chibi Compact",
                                IsOn = () => Mathf.Abs(BananaLegsWalkSim.LegTorsoGap - 0.28f) < 0.01f && Mathf.Abs(BananaLegsWalkSim.LegKneeBend - 0.06f) < 0.01f,
                                OnClick = () => { BananaLegsWalkSim.LegTorsoGap = 0.28f; BananaLegsWalkSim.LegKneeBend = 0.06f; BananaLegsWalkSim.LegHeadRotX = 165f; BananaLegsWalkSim.LegHeadRotY = 95f; BananaLegsWalkSim.LegHeadRotZ = -5f; config.LegTorsoGap = 0.28f; config.LegKneeBend = 0.06f; config.LegHeadRotX = 165f; config.LegHeadRotY = 95f; config.LegHeadRotZ = -5f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            }
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_walksim_gestures_help",
                    Title = "WalkSim Gestures & Hotkeys",
                    Category = "Legs",
                    Initial = "G",
                    IsToggle = false,
                    ActionLabel = () => "Keys",
                    StatusText = () => "R Wave | T Sit | Z Lie | G Point | F Salute | C Clap | H HandsUp | 1/2 Nod/Shake | 2xSpace/X Flip | RShift+> Puppet",
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "rig_wasd_bot_legs_walksim",
                    Title = "WASD Bot-Legs WalkSim (All Players See)",
                    Category = "Legs",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.BotLegsWalkSimEnabled,
                    StatusText = () => bridge.EngineJoinedCount > 0 ? "Bot legs under you (Mode 120) | Walk, Sprint, Crouch, Slide, Jump" : "Summon 1+ bot for all-player visible bot legs",
                    OnPrimary = () =>
                    {
                        bool next = !BananaLegsWalkSim.BotLegsWalkSimEnabled;
                        BananaLegsWalkSim.SetBotLegsWalkSim(next);
                        if (next)
                        {
                            bridge.TargetMode = 0;
                            bridge.FormationControlMode = 0;
                            if (bridge.Mode != 120) SetMode(120);
                        }
                        else if (bridge.Mode == 120)
                        {
                            SetMode(0);
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem { Id = "rig_wasd_legs_walksim", Title = "WASD Legs WalkSim (Networked)", Category = "Legs", Initial = "W", IsToggle = true, IsOn = () => BananaLegsWalkSim.NetworkedWalkSimEnabled, StatusText = () => "Networked LegsNotArms | Shift sprint | Ctrl crouch | Shift+Ctrl slide | Space jump", OnPrimary = () => { BananaLegsWalkSim.SetNetworkedWalkSimLegs(!BananaLegsWalkSim.NetworkedWalkSimEnabled); SaveAllConfig(); }, CanFavorite = true },
                new FeatureItem { Id = "rig_legs_not_arms", Title = "Legs Not Arms (Networked)", Category = "Legs", Initial = "L", IsToggle = true, IsOn = () => BananaLegsWalkSim.LegsNotArmsEnabled, StatusText = () => "Networked LegsNotArms prop visible to compatible menus", OnPrimary = () => { BananaLegsWalkSim.SetLegsNotArms(!BananaLegsWalkSim.LegsNotArmsEnabled); SaveAllConfig(); }, CanFavorite = true },
                new FeatureItem { Id = "rig_wasd_legs_speed", Title = "Legs WalkSim Speed", Category = "Legs", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaLegsWalkSim.SpeedLabels[Mathf.Clamp(BananaLegsWalkSim.SpeedPresetIndex, 0, BananaLegsWalkSim.SpeedLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "LEGS WALKSIM SPEED", GetOptions = () => BananaLegsWalkSim.SpeedLabels, GetSelectedIndex = () => Mathf.Clamp(BananaLegsWalkSim.SpeedPresetIndex, 0, BananaLegsWalkSim.SpeedLabels.Length - 1), OnSelectIndex = idx => { BananaLegsWalkSim.SpeedPresetIndex = Mathf.Clamp(idx, 0, BananaLegsWalkSim.SpeedLabels.Length - 1); SaveAllConfig(); } }, CanFavorite = true },
                new FeatureItem { Id = "rig_wasd_legs_stepsfx", Title = "Legs Footstep & Slide SFX", Category = "Legs", Initial = "A", IsToggle = true, IsOn = () => BananaLegsWalkSim.FootstepSfxEnabled, StatusText = () => "Footstep taps & slide scrape audio", OnPrimary = () => { BananaLegsWalkSim.FootstepSfxEnabled = !BananaLegsWalkSim.FootstepSfxEnabled; SaveAllConfig(); }, CanFavorite = true },
                new FeatureItem
                {
                    Id = "rig_spider_wall_climb",
                    Title = "Spider Wall-Climb & Surface IK",
                    Category = "Legs",
                    Initial = "S",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.SpiderWallClimbEnabled,
                    StatusText = () => "Climb walls, ceilings upside-down & adjust each foot on uneven ground",
                    OnPrimary = () =>
                    {
                        BananaLegsWalkSim.SpiderWallClimbEnabled = !BananaLegsWalkSim.SpiderWallClimbEnabled;
                        config.SpiderWallClimb = BananaLegsWalkSim.SpiderWallClimbEnabled;
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_spider_skitter_sfx",
                    Title = "Spider Skitter Footstep SFX",
                    Category = "Legs",
                    Initial = "K",
                    IsToggle = true,
                    IsOn = () => BananaLegsWalkSim.SpiderSkitterSfxEnabled,
                    StatusText = () => "Vanilla hand-tap skitter audio audible to lobby players",
                    OnPrimary = () =>
                    {
                        BananaLegsWalkSim.SpiderSkitterSfxEnabled = !BananaLegsWalkSim.SpiderSkitterSfxEnabled;
                        config.SpiderSkitterSfx = BananaLegsWalkSim.SpiderSkitterSfxEnabled;
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_spider_pounce_action",
                    Title = "Spider Pounce / Lunge",
                    Category = "Legs",
                    Initial = "P",
                    IsToggle = false,
                    ActionLabel = () => "Trigger",
                    StatusText = () => $"Hotkey: {BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSpiderPounce)} (crouch wind-up & lunge)",
                    OnPrimary = () => BananaLegsWalkSim.TriggerSpiderPounce(console),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_legs",
                    Title = "Quest 3S Full-Body Legs",
                    Category = "Legs",
                    Initial = "F",
                    IsToggle = true,
                    IsOn = () => QuestFullBodyTracker.Enabled,
                    StatusText = () => QuestFullBodyTracker.Enabled
                        ? QuestFullBodyTracker.StatusSummary
                        : "Quest 3/3S IOBT + Generative Legs / SteamVR FBT / OSC -> Leg Rig",
                    OnPrimary = () =>
                    {
                        bool next = !QuestFullBodyTracker.Enabled;
                        QuestFullBodyTracker.Enabled = next;
                        config.QuestFullBodyLegs = next;
                        if (next)
                        {
                            // Put user directly inside their gorilla like VRChat (1st-person, Mode 120 server-sided, zero CS overrides)
                            bridge.NemesisPuppetRide = false;
                            QuestFullBodyTracker.VrChatMoveEnabled = true;
                            config.QuestFullBodyVrChatMove = true;
                            BananaLegsWalkSim.SetLegsNotArms(false);
                            BananaLegsWalkSim.SetBotLegsWalkSim(false);
                            BananaLegsWalkSim.SetNetworkedWalkSimLegs(false);
                            if (VRRig.LocalRig != null && !BananaEmoteWheel.IsLocalSoloEmoteActive && !BananaLegsWalkSim.IsLocalEmotePlaying)
                                VRRig.LocalRig.enabled = true;
                            if (bridge.Mode != 120)
                            {
                                bridge.TargetMode = 0;
                                bridge.FormationControlMode = 0;
                                SetMode(120);
                            }
                            console?.ShowToast("Quest 3S FBT ON — In-Body VRChat Mode (Mode 120, server-sided)", 2.4f);
                        }
                        else
                        {
                            QuestFullBodyTracker.OnDisabledCleanup();
                            if (bridge.Mode == 120)
                                SetMode(0);
                            console?.ShowToast("Quest 3S FBT OFF — Gorilla Tag native tracking restored", 2.0f);
                        }
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_vrchat_move",
                    Title = "FBT VRChat Joystick Move",
                    Category = "Legs",
                    Initial = "V",
                    IsToggle = true,
                    IsOn = () => QuestFullBodyTracker.VrChatMoveEnabled,
                    StatusText = () => "Left stick: walk/strafe (click sprint), Right stick: smooth turn",
                    OnPrimary = () =>
                    {
                        bool next = !QuestFullBodyTracker.VrChatMoveEnabled;
                        QuestFullBodyTracker.VrChatMoveEnabled = next;
                        config.QuestFullBodyVrChatMove = next;
                        if (!next)
                            QuestFullBodyTracker.ReleaseVrChatTurnOverride();
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_source",
                    Title = "FBT Tracking Source",
                    Category = "Legs",
                    Initial = "S",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => QuestFullBodyTracker.SourceLabels[Mathf.Clamp(QuestFullBodyTracker.SourceMode, 0, QuestFullBodyTracker.SourceLabels.Length - 1)],
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "FBT TRACKING SOURCE",
                        GetOptions = () => QuestFullBodyTracker.SourceLabels,
                        GetSelectedIndex = () => Mathf.Clamp(QuestFullBodyTracker.SourceMode, 0, QuestFullBodyTracker.SourceLabels.Length - 1),
                        OnSelectIndex = idx =>
                        {
                            QuestFullBodyTracker.SourceMode = Mathf.Clamp(idx, 0, QuestFullBodyTracker.SourceLabels.Length - 1);
                            config.QuestFullBodySource = QuestFullBodyTracker.SourceMode;
                            SaveAllConfig();
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_hip_offset",
                    Title = "FBT Hip Height Offset",
                    Category = "Legs",
                    Initial = "H",
                    IsToggle = false,
                    ActionLabel = () => "Tune",
                    StatusText = () => $"Offset: {QuestFullBodyTracker.HipHeightOffset:+0.00;-0.00;0.00}m",
                    OnPrimary = () => ToggleInlineDrawerById("rig_quest_fbt_hip_offset"),
                    InlineDrawerFactory = () => new InlineDrawerSpec
                    {
                        Sliders = new[]
                        {
                            new InlineSliderDef
                            {
                                Label = "Hip Offset",
                                Min = -0.25f,
                                Max = 0.25f,
                                Step = 0.01f,
                                Get = () => QuestFullBodyTracker.HipHeightOffset,
                                Set = v =>
                                {
                                    QuestFullBodyTracker.HipHeightOffset = Mathf.Clamp(v, -0.25f, 0.25f);
                                    config.QuestFullBodyHipOffset = QuestFullBodyTracker.HipHeightOffset;
                                    SaveAllConfig();
                                },
                                Format = v => $"{v:+0.00;-0.00;0.00}m"
                            }
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_floor_clamp",
                    Title = "FBT Floor Anti-Clip",
                    Category = "Legs",
                    Initial = "C",
                    IsToggle = true,
                    IsOn = () => QuestFullBodyTracker.FloorAntiClip,
                    StatusText = () => "Keep tracked feet from clipping below the Gorilla Tag floor",
                    OnPrimary = () =>
                    {
                        QuestFullBodyTracker.FloorAntiClip = !QuestFullBodyTracker.FloorAntiClip;
                        config.QuestFullBodyFloorClamp = QuestFullBodyTracker.FloorAntiClip;
                        SaveAllConfig();
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_recal",
                    Title = "FBT T-Pose Calibrate (Scan Body)",
                    Category = "Legs",
                    Initial = "T",
                    IsToggle = false,
                    ActionLabel = () => QuestFullBodyTracker.IsTPoseCalibrating ? "Cancel" : "T-Pose",
                    StatusText = () => QuestFullBodyTracker.TPoseStatusText,
                    OnPrimary = () =>
                    {
                        if (QuestFullBodyTracker.IsTPoseCalibrating)
                        {
                            QuestFullBodyTracker.CancelTPoseCalibration(console);
                            return;
                        }
                        if (!QuestFullBodyTracker.Enabled)
                        {
                            QuestFullBodyTracker.Enabled = true;
                            config.QuestFullBodyLegs = true;
                            QuestFullBodyTracker.VrChatMoveEnabled = true;
                            config.QuestFullBodyVrChatMove = true;
                            bridge.NemesisPuppetRide = false;
                            BananaLegsWalkSim.SetLegsNotArms(false);
                            BananaLegsWalkSim.SetBotLegsWalkSim(false);
                            BananaLegsWalkSim.SetNetworkedWalkSimLegs(false);
                            if (VRRig.LocalRig != null && !BananaEmoteWheel.IsLocalSoloEmoteActive && !BananaLegsWalkSim.IsLocalEmotePlaying)
                                VRRig.LocalRig.enabled = true;
                            if (bridge.Mode != 120)
                            {
                                bridge.TargetMode = 0;
                                bridge.FormationControlMode = 0;
                                SetMode(120);
                            }
                            SaveAllConfig();
                        }
                        QuestFullBodyTracker.StartTPoseCalibration(console, () => SaveAllConfig());
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_quick_align",
                    Title = "FBT Quick Pose Align",
                    Category = "Legs",
                    Initial = "R",
                    IsToggle = false,
                    ActionLabel = () => "Align",
                    StatusText = () => "Stand facing forward to quick-align hip & foot rotations",
                    OnPrimary = () => QuestFullBodyTracker.Recalibrate(console, () => SaveAllConfig()),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "rig_quest_fbt_clear_cal",
                    Title = "Clear Saved FBT Cal",
                    Category = "Legs",
                    Initial = "X",
                    IsToggle = false,
                    ActionLabel = () => "Clear",
                    StatusText = () => QuestFullBodyTracker.SavedCalibrationSummary,
                    OnPrimary = () => QuestFullBodyTracker.ClearSavedCalibration(console, () => SaveAllConfig()),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "beta_leg_head_pos",
                    Title = "Leg Head Position (X / Y / Z)",
                    Category = "Legs",
                    Initial = "P",
                    IsToggle = false,
                    ActionLabel = () => "Tune",
                    StatusText = () => $"X {BananaLegsWalkSim.LegHeadPosX:+0.00;-0.00;0.00}  Y {BananaLegsWalkSim.LegHeadPosY:+0.00;-0.00;0.00}  Z {BananaLegsWalkSim.LegHeadPosZ:+0.00;-0.00;0.00}",
                    OnPrimary = () => ToggleInlineDrawerById("beta_leg_head_pos"),
                    InlineDrawerFactory = () => new InlineDrawerSpec
                    {
                        Sliders = new[]
                        {
                            new InlineSliderDef
                            {
                                Label = "Pos X",
                                Min = -0.45f,
                                Max = 0.45f,
                                Step = 0.01f,
                                Get = () => BananaLegsWalkSim.LegHeadPosX,
                                Set = v => { BananaLegsWalkSim.LegHeadPosX = Mathf.Clamp(v, -0.45f, 0.45f); config.LegHeadPosX = BananaLegsWalkSim.LegHeadPosX; SaveAllConfig(); },
                                Format = v => $"{v:+0.00;-0.00;0.00}m"
                            },
                            new InlineSliderDef
                            {
                                Label = "Pos Y",
                                Min = -0.45f,
                                Max = 0.45f,
                                Step = 0.01f,
                                Get = () => BananaLegsWalkSim.LegHeadPosY,
                                Set = v => { BananaLegsWalkSim.LegHeadPosY = Mathf.Clamp(v, -0.45f, 0.45f); config.LegHeadPosY = BananaLegsWalkSim.LegHeadPosY; SaveAllConfig(); },
                                Format = v => $"{v:+0.00;-0.00;0.00}m"
                            },
                            new InlineSliderDef
                            {
                                Label = "Pos Z",
                                Min = -0.45f,
                                Max = 0.45f,
                                Step = 0.01f,
                                Get = () => BananaLegsWalkSim.LegHeadPosZ,
                                Set = v => { BananaLegsWalkSim.LegHeadPosZ = Mathf.Clamp(v, -0.45f, 0.45f); config.LegHeadPosZ = BananaLegsWalkSim.LegHeadPosZ; SaveAllConfig(); },
                                Format = v => $"{v:+0.00;-0.00;0.00}m"
                            }
                        },
                        Pills = new[]
                        {
                            new InlineSubPillDef
                            {
                                Label = "Reset",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadPosX = 0.00f; BananaLegsWalkSim.LegHeadPosY = -0.18f; BananaLegsWalkSim.LegHeadPosZ = 0.02f; config.LegHeadPosX = 0.00f; config.LegHeadPosY = -0.18f; config.LegHeadPosZ = 0.02f; SaveAllConfig(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Hip Left",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadPosX = -0.14f; BananaLegsWalkSim.LegHeadPosY = -0.16f; BananaLegsWalkSim.LegHeadPosZ = 0.02f; config.LegHeadPosX = -0.14f; config.LegHeadPosY = -0.16f; config.LegHeadPosZ = 0.02f; SaveAllConfig(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Hip Right",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadPosX = 0.14f; BananaLegsWalkSim.LegHeadPosY = -0.16f; BananaLegsWalkSim.LegHeadPosZ = 0.02f; config.LegHeadPosX = 0.14f; config.LegHeadPosY = -0.16f; config.LegHeadPosZ = 0.02f; SaveAllConfig(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Center",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadPosX = 0.00f; BananaLegsWalkSim.LegHeadPosY = -0.18f; BananaLegsWalkSim.LegHeadPosZ = 0.00f; config.LegHeadPosX = 0.00f; config.LegHeadPosY = -0.18f; config.LegHeadPosZ = 0.00f; SaveAllConfig(); }
                            }
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "beta_leg_head_rot",
                    Title = "Leg Head Rotation (X / Y / Z)",
                    Category = "Legs",
                    Initial = "R",
                    IsToggle = false,
                    ActionLabel = () => "Tune",
                    StatusText = () => $"X {BananaLegsWalkSim.LegHeadRotX:0}°  Y {BananaLegsWalkSim.LegHeadRotY:0}°  Z {BananaLegsWalkSim.LegHeadRotZ:0}° (All Players)",
                    OnPrimary = () => ToggleInlineDrawerById("beta_leg_head_rot"),
                    InlineDrawerFactory = () => new InlineDrawerSpec
                    {
                        Sliders = new[]
                        {
                            new InlineSliderDef
                            {
                                Label = "Rot X",
                                Min = -180f,
                                Max = 180f,
                                Step = 5f,
                                Get = () => BananaLegsWalkSim.LegHeadRotX,
                                Set = v => { BananaLegsWalkSim.LegHeadRotX = Mathf.Clamp(v, -180f, 180f); config.LegHeadRotX = BananaLegsWalkSim.LegHeadRotX; SaveAllConfig(); bridge.PushStateImmediate(); },
                                Format = v => $"{v:0}°"
                            },
                            new InlineSliderDef
                            {
                                Label = "Rot Y",
                                Min = -180f,
                                Max = 180f,
                                Step = 5f,
                                Get = () => BananaLegsWalkSim.LegHeadRotY,
                                Set = v => { BananaLegsWalkSim.LegHeadRotY = Mathf.Clamp(v, -180f, 180f); config.LegHeadRotY = BananaLegsWalkSim.LegHeadRotY; SaveAllConfig(); bridge.PushStateImmediate(); },
                                Format = v => $"{v:0}°"
                            },
                            new InlineSliderDef
                            {
                                Label = "Rot Z",
                                Min = -180f,
                                Max = 180f,
                                Step = 5f,
                                Get = () => BananaLegsWalkSim.LegHeadRotZ,
                                Set = v => { BananaLegsWalkSim.LegHeadRotZ = Mathf.Clamp(v, -180f, 180f); config.LegHeadRotZ = BananaLegsWalkSim.LegHeadRotZ; SaveAllConfig(); bridge.PushStateImmediate(); },
                                Format = v => $"{v:0}°"
                            }
                        },
                        Pills = new[]
                        {
                            new InlineSubPillDef
                            {
                                Label = "Side Hip",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadRotX = 165f; BananaLegsWalkSim.LegHeadRotY = 95f; BananaLegsWalkSim.LegHeadRotZ = -5f; config.LegHeadRotX = 165f; config.LegHeadRotY = 95f; config.LegHeadRotZ = -5f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Up Inside",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadRotX = 68f; BananaLegsWalkSim.LegHeadRotY = 0f; BananaLegsWalkSim.LegHeadRotZ = 180f; config.LegHeadRotX = 68f; config.LegHeadRotY = 0f; config.LegHeadRotZ = 180f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Back Tuck",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadRotX = 85f; BananaLegsWalkSim.LegHeadRotY = 0f; BananaLegsWalkSim.LegHeadRotZ = 0f; config.LegHeadRotX = 85f; config.LegHeadRotY = 0f; config.LegHeadRotZ = 0f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            },
                            new InlineSubPillDef
                            {
                                Label = "Reset",
                                IsOn = () => false,
                                OnClick = () => { BananaLegsWalkSim.LegHeadRotX = 165f; BananaLegsWalkSim.LegHeadRotY = 95f; BananaLegsWalkSim.LegHeadRotZ = -5f; config.LegHeadRotX = 165f; config.LegHeadRotY = 95f; config.LegHeadRotZ = -5f; SaveAllConfig(); bridge.PushStateImmediate(); }
                            }
                        }
                    },
                    CanFavorite = true
                }
            };
        }

        private List<FeatureItem> BuildPlayersItems()
        {
            var list = new List<FeatureItem>
            {
                new FeatureItem { Id = "tgt_me", Title = "Me (LocalPlayer)", Category = "Lobby", Initial = "M", IsToggle = true, IsOn = () => bridge.TargetMode == 0, StatusText = () => "Target self", OnPrimary = () => bridge.SetLobbyTargetByDropdownIndex(0), CanFavorite = false },
                new FeatureItem { Id = "tgt_auto", Title = "Auto Other Player", Category = "Lobby", Initial = "A", IsToggle = true, IsOn = () => bridge.TargetMode == 1, StatusText = () => "Nearest other", OnPrimary = () => bridge.SetLobbyTargetByDropdownIndex(1), CanFavorite = false },
                new FeatureItem { Id = "plr_mod_inspector", Title = "Mod Checker Inspector", Category = "Lobby", Initial = "I", IsToggle = true, IsOn = () => bridge.LobbyModInspectorOn, StatusText = () => "Show detected mods & platform per player", OnPrimary = () => bridge.LobbyModInspectorOn = !bridge.LobbyModInspectorOn, CanFavorite = false },
                new FeatureItem { Id = "esp_wireframe_plr", Title = "Wireframe ESP (Player Color)", Category = "Lobby", Initial = "W", IsToggle = true, IsOn = () => bridge.WireframeEspEnabled, StatusText = () => "Mesh wireframe colored by player RGB", OnPrimary = () => bridge.WireframeEspEnabled = !bridge.WireframeEspEnabled, CanFavorite = true },
                new FeatureItem { Id = "esp_mctags_plr", Title = "Minecraft Nametags", Category = "Lobby", Initial = "N", IsToggle = true, IsOn = () => bridge.MinecraftNametagsEnabled, StatusText = () => "Platform icon + FPS + Ping + RGB + Mods", OnPrimary = () => bridge.MinecraftNametagsEnabled = !bridge.MinecraftNametagsEnabled, CanFavorite = true }
            };

            try
            {
                var others = PhotonNetwork.PlayerListOthers;
                if (others != null)
                {
                    for (int i = 0; i < others.Length; i++)
                    {
                        var p = others[i];
                        int ddIdx = i + 2;
                        string name = string.IsNullOrEmpty(p.NickName) ? $"Player #{p.ActorNumber}" : p.NickName;
                        int actor = p.ActorNumber;
                        list.Add(new FeatureItem
                        {
                            Id = $"plr_{actor}",
                            Title = name,
                            Category = "Lobby",
                            Initial = name.Substring(0, 1).ToUpper(),
                            IsToggle = true,
                            IsOn = () => bridge.TargetMode == 2 && bridge.TargetActor == actor,
                            StatusText = () => bridge.FormatLobbyPlayerInspector(actor),
                            OnPrimary = () => bridge.SetLobbyTargetByDropdownIndex(ddIdx),
                            CanFavorite = false
                        });
                    }
                }
            }
            catch { }

            list.Add(new FeatureItem
            {
                Id = "perbot_slot",
                Title = bridge.GetSelectedBotLabel(),
                Category = "Per-Bot",
                Initial = "#",
                IsToggle = false,
                ActionLabel = () => "Select",
                StatusText = () => $"{bridge.SlotOverrides.Count} custom",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "Select bot slot",
                    GetOptions = () =>
                    {
                        int n = Math.Max(1, bridge.BotCount);
                        var opts = new string[n + 1];
                        opts[0] = "ALL BOTS (Global)";
                        for (int s = 0; s < n; s++)
                        {
                            bool hasOvr = bridge.SlotOverrides.TryGetValue(s, out var ov) && ov != null && ov.enabled;
                            opts[s + 1] = hasOvr ? $"Bot #{s} (Custom)" : $"Bot #{s} (Global)";
                        }
                        return opts;
                    },
                    GetSelectedIndex = () => bridge.SelectedBotSlot < 0 ? 0 : Mathf.Clamp(bridge.SelectedBotSlot + 1, 1, Math.Max(1, bridge.BotCount)),
                    OnSelectIndex = idx => bridge.SetSelectedBotByDropdownIndex(idx)
                },
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_action",
                Title = "Per-Bot Action",
                Category = "Per-Bot",
                Initial = "A",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => bridge.SelectedBotSlot < 0 ? BotBridgeClient.ModeLabels[Mathf.Clamp(bridge.Mode, 0, BotBridgeClient.ModeLabels.Length - 1)] : BotBridgeClient.PerBotActionLabels[bridge.GetSelectedBotActionIdx()],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = bridge.SelectedBotSlot < 0 ? "ALL BOTS MODE" : $"BOT #{bridge.SelectedBotSlot} ACTION",
                    GetOptions = () => bridge.SelectedBotSlot < 0 ? BotBridgeClient.ModeLabels : BotBridgeClient.PerBotActionLabels,
                    GetSelectedIndex = () => bridge.SelectedBotSlot < 0 ? Mathf.Clamp(bridge.Mode, 0, BotBridgeClient.ModeLabels.Length - 1) : bridge.GetSelectedBotActionIdx(),
                    OnSelectIndex = idx => bridge.SetSelectedBotActionIdx(idx)
                },
                CanFavorite = false
            });

            // #54: Live Per-Bot Inspector Cards
            var inspectors = bridge.GetBotInspectorList();
            for (int bi = 0; bi < inspectors.Count; bi++)
            {
                var entry = inspectors[bi];
                int slot = entry.Slot;
                int actorNr = entry.ActorNr;
                string modeLabel = (entry.ActionIdx >= 0 && entry.ActionIdx < BotBridgeClient.ModeLabels.Length)
                    ? BotBridgeClient.ModeLabels[entry.ActionIdx]
                    : $"Mode {entry.ActionIdx}";
                list.Add(new FeatureItem
                {
                    Id = $"perbot_inspect_{slot}",
                    Title = $"Inspect Bot #{slot} ({(entry.HasCustomOverride ? "Custom" : "Global")})",
                    Category = "Per-Bot",
                    Initial = slot.ToString(),
                    IsToggle = false,
                    ActionLabel = () => "Manage",
                    StatusText = () => $"Actor #{actorNr} · {modeLabel}",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = $"BOT #{slot} INSPECTOR",
                        GetOptions = () => new[] { "Inspect / Target", "Follow in PiP Cam", "Summon Slot", "Reset Override" },
                        GetSelectedIndex = () => 0,
                        OnSelectIndex = choice =>
                        {
                            if (choice == 0)
                            {
                                bridge.SelectedBotSlot = slot;
                                if (actorNr > 0)
                                {
                                    bridge.TargetMode = 2;
                                    bridge.TargetActor = actorNr;
                                    bridge.TargetLabel = $"Bot #{slot}";
                                }
                                bridge.PushStateImmediate();
                                console?.ShowToast($"Targeting Bot #{slot}", 1.4f);
                            }
                            else if (choice == 1)
                            {
                                if (pipCamera != null) pipCamera.SelectedBotSlot = slot;
                                config.PipCameraMode = 2;
                                config.Save(baseDir);
                                console?.ShowToast($"PiP Camera following Bot #{slot}", 1.6f);
                            }
                            else if (choice == 2)
                            {
                                bridge.TeleportBotsToMe();
                                console?.ShowToast($"Summoned squad (slot #{slot})", 1.4f);
                            }
                            else if (choice == 3)
                            {
                                bridge.SlotOverrides.Remove(slot);
                                bridge.PushStateImmediate();
                                console?.ShowToast($"Reset Bot #{slot} override", 1.4f);
                            }
                        }
                    },
                    CanFavorite = false
                });
            }

            list.Add(new FeatureItem
            {
                Id = "perbot_color",
                Title = "Per-Bot Color",
                Category = "Per-Bot",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => bridge.GetSelectedBotColorLabel(),
                DropdownFactory = () => new DropdownSpec
                {
                    Title = bridge.SelectedBotSlot < 0 ? "ALL BOTS COLOR" : $"BOT #{bridge.SelectedBotSlot} COLOR",
                    GetOptions = () =>
                    {
                        var o = new List<string> { "Inherit Global" };
                        o.AddRange(MenuConfig.BotColorPresetNames);
                        return o.ToArray();
                    },
                    GetSelectedIndex = () => 0,
                    OnSelectIndex = idx => bridge.SetSelectedBotColorPreset(idx == 0 ? -1 : idx - 1)
                },
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_pose",
                Title = "Per-Bot Rig Pose",
                Category = "Per-Bot",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => { var opts = bridge.GetSelectedBotPoseOptions(out int ci); return opts[Mathf.Clamp(ci, 0, opts.Length - 1)]; },
                DropdownFactory = () => new DropdownSpec
                {
                    Title = bridge.SelectedBotSlot < 0 ? "ALL BOTS RIG POSE" : $"BOT #{bridge.SelectedBotSlot} RIG POSE",
                    GetOptions = () => bridge.GetSelectedBotPoseOptions(out _),
                    GetSelectedIndex = () => { bridge.GetSelectedBotPoseOptions(out int ci); return ci; },
                    OnSelectIndex = idx => bridge.SetSelectedBotPoseByDropdownIndex(idx)
                },
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_emote",
                Title = "Per-Bot Emote",
                Category = "Per-Bot",
                Initial = "E",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => "Override selected slot",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = bridge.SelectedBotSlot < 0 ? "ALL BOTS EMOTE" : $"BOT #{bridge.SelectedBotSlot} EMOTE",
                    GetOptions = () =>
                    {
                        var snap = bridge.GetAllEmoteNamesSnapshot(out _, out _);
                        int take = Math.Min(40, snap.Length);
                        var o = new string[take + 1];
                        o[0] = "Stop / Clear Emote";
                        for (int i = 0; i < take; i++) o[i + 1] = snap[i];
                        return o;
                    },
                    GetSelectedIndex = () => 0,
                    OnSelectIndex = idx =>
                    {
                        bridge.GetAllEmoteNamesSnapshot(out var idxs, out _);
                        if (idx == 0) bridge.SetSelectedBotEmote(-1);
                        else if (idx - 1 >= 0 && idx - 1 < idxs.Length) bridge.SetSelectedBotEmote(idxs[idx - 1]);
                    }
                },
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_target",
                Title = "Per-Bot Target",
                Category = "Per-Bot",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => "Bind slot to specific player",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = bridge.SelectedBotSlot < 0 ? "SELECT A BOT SLOT FIRST" : $"BOT #{bridge.SelectedBotSlot} TARGET",
                    GetOptions = () =>
                    {
                        var o = new List<string> { "Inherit Global Target", "Me (LocalPlayer)" };
                        try
                        {
                            var others = PhotonNetwork.PlayerListOthers;
                            if (others != null)
                                foreach (var p in others)
                                    if (p != null) o.Add(string.IsNullOrEmpty(p.NickName) ? $"#{p.ActorNumber}" : p.NickName);
                        }
                        catch { }
                        return o.ToArray();
                    },
                    GetSelectedIndex = () => 0,
                    OnSelectIndex = idx =>
                    {
                        if (idx == 0) bridge.SetSelectedBotTarget(0, "", true);
                        else if (idx == 1) bridge.SetSelectedBotTarget(PhotonNetwork.LocalPlayer?.ActorNumber ?? 0, "", false);
                        else
                        {
                            try
                            {
                                var others = PhotonNetwork.PlayerListOthers;
                                int oi = idx - 2;
                                if (others != null && oi >= 0 && oi < others.Length && others[oi] != null)
                                    bridge.SetSelectedBotTarget(others[oi].ActorNumber, others[oi].NickName ?? "", false);
                            }
                            catch { }
                        }
                    }
                },
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_tp",
                Title = "TP Selected Bot To Me",
                Category = "Per-Bot",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => "TP",
                StatusText = () => bridge.SelectedBotSlot < 0 ? "All bots" : $"Bot #{bridge.SelectedBotSlot}",
                OnPrimary = () => bridge.TeleportSelectedBotToMe(),
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_reset_slot",
                Title = "Reset Selected Bot",
                Category = "Per-Bot",
                Initial = "R",
                IsToggle = false,
                ActionLabel = () => "Reset",
                StatusText = () => bridge.SelectedBotSlot < 0 ? "Select a bot slot" : $"Clear Bot #{bridge.SelectedBotSlot} override",
                OnPrimary = () => bridge.ResetSelectedBotSlot(),
                CanFavorite = false
            });

            list.Add(new FeatureItem
            {
                Id = "perbot_clear",
                Title = "Clear Per-Bot Overrides",
                Category = "Per-Bot",
                Initial = "X",
                IsToggle = false,
                ActionLabel = () => "Clear",
                StatusText = () => $"{bridge.SlotOverrides.Count} active",
                OnPrimary = () => bridge.ClearAllSlotOverrides(),
                CanFavorite = false
            });

            AddPublicEspAndProfileItems(list);
            return list;
        }

        private void TriggerLeggedConcertEvent(string titleNeedle, string label)
        {
            if (bridge == null) return;
            string[] names = bridge.GetAllEmoteNamesSnapshot(out int[] ids, out _);
            int foundId = -1;
            if (names != null && ids != null)
            {
                for (int i = 0; i < names.Length && i < ids.Length; i++)
                {
                    if (!string.IsNullOrEmpty(names[i]) &&
                        names[i].IndexOf(titleNeedle, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foundId = ids[i];
                        break;
                    }
                }
            }
            if (foundId < 0)
            {
                bridge.RefreshEmotes();
                console?.ShowToast($"Syncing {label} from BotEngine — tap again in 1s", 2.0f);
                return;
            }
            if (bridge.ActiveEmote == foundId)
            {
                bridge.StopEmote();
                console?.ShowToast($"{label} stopped", 1.4f);
                return;
            }
            if (BananaLegsWalkSim.PuppetWalkSimEnabled)
                BananaLegsWalkSim.SetPuppetWalkSim(false);
            if (BananaLegsWalkSim.BotLegsWalkSimEnabled)
                BananaLegsWalkSim.SetBotLegsWalkSim(false);
            if (QuestFullBodyTracker.Enabled)
            {
                QuestFullBodyTracker.Enabled = false;
                config.QuestFullBodyLegs = false;
                QuestFullBodyTracker.OnDisabledCleanup();
            }
            bridge.NemesisPuppetRide = false;
            bridge.LocalPlayerEmote = false;
            BananaLegsWalkSim.ClearLocalEmoteFrame();
            BananaEmoteWheel.StopLocalSoloEmote();
            bridge.EmoteAudio = true;
            if (bridge.EngineJoinedCount >= 2 && bridge.Mode != 124)
            {
                bridge.TargetMode = 0;
                bridge.FormationControlMode = 0;
                SetMode(124);
            }
            else if (bridge.EngineJoinedCount == 1 && bridge.Mode != 0)
            {
                bridge.TargetMode = 0;
                bridge.FormationControlMode = 0;
                SetMode(0);
            }
            bridge.PlayEmoteByIndex(foundId);
            console?.ShowToast($"{label} teleported & LIVE at your spot!", 2.4f);
        }

        private bool IsLeggedConcertEventActive(string titleNeedle)
        {
            if (bridge == null || bridge.ActiveEmote < 0) return false;
            string[] names = bridge.GetAllEmoteNamesSnapshot(out int[] ids, out _);
            if (names == null || ids == null) return false;
            for (int i = 0; i < names.Length && i < ids.Length; i++)
            {
                if (ids[i] == bridge.ActiveEmote && !string.IsNullOrEmpty(names[i]) &&
                    names[i].IndexOf(titleNeedle, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private List<FeatureItem> BuildEmotesItems()
        {
            var list = new List<FeatureItem>
            {
                new FeatureItem { Id = "em_audio", Title = "Emote Audio", Category = "ALL", Initial = "A", IsToggle = true, IsOn = () => bridge.EmoteAudio, StatusText = () => bridge.EmoteAudio ? "Sound ON" : "Muted", OnPrimary = () => bridge.ToggleEmoteAudio(), CanFavorite = false },
                new FeatureItem
                {
                    Id = "em_player_fullbody",
                    Title = "Full-Body Player Emote (Me + My Legs)",
                    Category = "ALL",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => bridge.LocalPlayerEmote,
                    StatusText = () => bridge.LocalPlayerEmote ? "Your top dances + Mode 120 legs finish bottom" : "Off (bots dance only)",
                    OnPrimary = () =>
                    {
                        bridge.LocalPlayerEmote = !bridge.LocalPlayerEmote;
                        if (bridge.LocalPlayerEmote)
                        {
                            if (bridge.EngineJoinedCount > 0 && bridge.Mode != 120)
                            {
                                bridge.TargetMode = 0;
                                bridge.FormationControlMode = 0;
                                SetMode(120);
                            }
                            else
                            {
                                bridge.PushStateImmediate();
                            }
                        }
                        else
                        {
                            BananaLegsWalkSim.ClearLocalEmoteFrame();
                            bridge.PushStateImmediate();
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "em_pc_wheel",
                    Title = "Open Emote Wheel with B",
                    Category = "ALL",
                    Initial = "W",
                    IsToggle = true,
                    IsOn = () => config.PcEmoteWheelEnabled,
                    StatusText = () => config.PcEmoteWheelEnabled
                        ? "ON — Hold B to open, release B to play | LMB/RMB = Page | N = Stop"
                        : "OFF — pressing B will not open Emote Wheel",
                    OnPrimary = () => { config.PcEmoteWheelEnabled = !config.PcEmoteWheelEnabled; SaveAllConfig(); },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "em_wheel_target",
                    Title = "Emote Wheel Target Mode",
                    Category = "ALL",
                    Initial = "T",
                    IsToggle = false,
                    ActionLabel = () => MenuConfig.EmoteWheelTargetLabels[Mathf.Clamp(config.EmoteWheelTargetMode, 0, MenuConfig.EmoteWheelTargetLabels.Length - 1)],
                    StatusText = () => "Auto detects WalkSim, Mode 120 Legs, Orbiting Bots & Solo",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "EMOTE WHEEL TARGET MODE",
                        GetOptions = () => MenuConfig.EmoteWheelTargetLabels,
                        GetSelectedIndex = () => Mathf.Clamp(config.EmoteWheelTargetMode, 0, MenuConfig.EmoteWheelTargetLabels.Length - 1),
                        OnSelectIndex = idx => { config.EmoteWheelTargetMode = Mathf.Clamp(idx, 0, MenuConfig.EmoteWheelTargetLabels.Length - 1); SaveAllConfig(); }
                    },
                    CanFavorite = true
                },
                new FeatureItem { Id = "em_speed", Title = "Emote Speed", Category = "ALL", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.EmoteSpeed:0.##}x", StatusText = () => "Live speed control", DropdownFactory = () => new DropdownSpec { Title = "EMOTE SPEED", GetOptions = () => BotBridgeClient.EmoteSpeedLabels, GetSelectedIndex = () => bridge.GetEmoteSpeedPresetIndex(), OnSelectIndex = idx => { bridge.EmoteSpeed = BotBridgeClient.EmoteSpeedPresets[Mathf.Clamp(idx, 0, BotBridgeClient.EmoteSpeedPresets.Length - 1)]; bridge.PushStateImmediate(); } }, CanFavorite = false },
                new FeatureItem { Id = "em_vol", Title = "Emote Volume", Category = "ALL", Initial = "V", IsToggle = false, ActionLabel = () => $"{Mathf.Clamp(bridge.EmoteVolume, 1, 10) * 10}%", StatusText = () => "Live audio volume", DropdownFactory = () => new DropdownSpec { Title = "EMOTE VOLUME", GetOptions = () => BotBridgeClient.EmoteVolumeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.EmoteVolume - 1, 0, 9), OnSelectIndex = idx => { bridge.EmoteVolume = Mathf.Clamp(idx + 1, 1, 10); bridge.PushStateImmediate(); } }, CanFavorite = false },
                new FeatureItem { Id = "em_alpha", Title = "Emote Jump (A–Z)", Category = "ALL", Initial = "J", IsToggle = false, ActionLabel = () => EmoteAlphaLabels[Mathf.Clamp(emoteAlphaFilter, 0, EmoteAlphaLabels.Length - 1)], StatusText = () => "VR quick letter filter", DropdownFactory = () => new DropdownSpec { Title = "JUMP TO LETTER", GetOptions = () => EmoteAlphaLabels, GetSelectedIndex = () => Mathf.Clamp(emoteAlphaFilter, 0, EmoteAlphaLabels.Length - 1), OnSelectIndex = idx => { emoteAlphaFilter = Mathf.Clamp(idx, 0, EmoteAlphaLabels.Length - 1); RebuildFilteredList(true); RefreshVisuals(); } }, CanFavorite = false },
                new FeatureItem { Id = "em_stop", Title = "Stop Current Emote", Category = "ALL", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => bridge.ActiveEmote >= 0 ? $"Playing #{bridge.ActiveEmote}" : "Idle", OnPrimary = () => bridge.StopEmote(), CanFavorite = false },
                new FeatureItem { Id = "em_freeze_pose", Title = "Freeze Emote Pose (Wax Statue)", Category = "ALL", Initial = "F", IsToggle = true, IsOn = () => bridge.BotEmoteFreeze, StatusText = () => bridge.BotEmoteFreeze ? "Frozen in current pose" : "Animate normally", OnPrimary = () => { bridge.BotEmoteFreeze = !bridge.BotEmoteFreeze; bridge.PushStateImmediate(); }, CanFavorite = true },
                new FeatureItem { Id = "em_refresh", Title = "Refresh Emotes", Category = "ALL", Initial = "R", IsToggle = false, ActionLabel = () => "Sync", StatusText = () => bridge.GetTotalEmoteCount() > BotBridgeClient.DefaultEmotes.Length ? $"{bridge.GetTotalEmoteCount()} emotes synced" : (bridge.ConnectedClientCount > 0 ? "Syncing 400+ from BotEngine..." : "Link BotEngine for Colossal/Atlas"), OnPrimary = () => bridge.RefreshEmotes(), CanFavorite = false },
                new FeatureItem { Id = "bot_event_travis_legged_em", Title = "Travis Scott Bot Event (Legged)", Category = "ALL", Initial = "T", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("TRAVIS SCOTT EVENT"), StatusText = () => "Full Astronomical anim + audio on Legged Bots (Mode 124/120)", OnPrimary = () => TriggerLeggedConcertEvent("TRAVIS SCOTT EVENT", "Travis Scott Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_juice_legged_em", Title = "Juice WRLD Bot Event (Legged)", Category = "ALL", Initial = "J", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("JUICE WRLD EVENT"), StatusText = () => "Full JW anim + Empty Out Your Pockets audio on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("JUICE WRLD EVENT", "Juice WRLD Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_carti_legged_em", Title = "Playboi Carti Bot Event (Legged)", Category = "ALL", Initial = "C", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("PLAYBOI CARTI EVENT"), StatusText = () => "Rockstar Made live concert (193s) on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("PLAYBOI CARTI EVENT", "Playboi Carti Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_remix_legged_em", Title = "Fortnite Remix Event (Snoop/Eminem/Ice)", Category = "ALL", Initial = "R", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("FORTNITE REMIX EVENT"), StatusText = () => "Chapter 2 Remix medley on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("FORTNITE REMIX EVENT", "Fortnite Remix Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_miku_legged_em", Title = "Hatsune Miku Bot Event (Legged)", Category = "ALL", Initial = "M", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("HATSUNE MIKU EVENT"), StatusText = () => "Fortnite Festival Miku live medley on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("HATSUNE MIKU EVENT", "Hatsune Miku Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_marshmello_legged_em", Title = "Marshmello Bot Event (Legged)", Category = "ALL", Initial = "M", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("MARSHMELLO EVENT"), StatusText = () => "Pleasant Park EDM concert (148s) on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("MARSHMELLO EVENT", "Marshmello Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_ariana_legged_em", Title = "Ariana Grande Bot Event (Legged)", Category = "ALL", Initial = "A", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("ARIANA GRANDE EVENT"), StatusText = () => "Rift Tour concert medley on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("ARIANA GRANDE EVENT", "Ariana Grande Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_weeknd_legged_em", Title = "The Weeknd Bot Event (Legged)", Category = "ALL", Initial = "W", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("THE WEEKND EVENT"), StatusText = () => "Festival Opening Night medley on Legged Bots", OnPrimary = () => TriggerLeggedConcertEvent("THE WEEKND EVENT", "The Weeknd Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_drake_legged_em", Title = "Drake Out of Time Event (Legged)", Category = "ALL", Initial = "D", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("DRAKE OUT OF TIME EVENT"), StatusText = () => "Full 3-act Out of Time live concert: God's Plan, Toosie Slide & Encore", OnPrimary = () => TriggerLeggedConcertEvent("DRAKE OUT OF TIME EVENT", "Drake Out of Time Event"), CanFavorite = true },
                new FeatureItem { Id = "em_medley_play", Title = "Emote Medley: Play / Stop", Category = "Medley", Initial = "M", IsToggle = true, IsOn = () => bridge.EmoteMedleyPlaying, StatusText = () => bridge.GetMedleyStatusText(), OnPrimary = () => { if (bridge.EmoteMedleyPlaying) bridge.StopEmoteMedley(); else if (bridge.EmoteMedleyQueue.Count > 0) bridge.StartEmoteMedley(); else bridge.LoadStarterMedley(0); }, CanFavorite = false },
                new FeatureItem { Id = "em_medley_next", Title = "Emote Medley: Next Track", Category = "Medley", Initial = "N", IsToggle = false, ActionLabel = () => "Next", StatusText = () => bridge.GetMedleyStatusText(), OnPrimary = () => bridge.NextEmoteMedley(), CanFavorite = false },
                new FeatureItem { Id = "em_medley_add", Title = "Emote Medley: Add Emote", Category = "Medley", Initial = "+", IsToggle = false, ActionLabel = () => "Add", StatusText = () => $"{bridge.EmoteMedleyQueue.Count}/16 queued", DropdownFactory = () => new DropdownSpec { Title = "Add emote to medley", GetOptions = () => bridge.GetAllEmoteNamesSnapshot(out _, out _), GetSelectedIndex = () => 0, OnSelectIndex = idx => { bridge.GetAllEmoteNamesSnapshot(out int[] ids, out _); if (idx >= 0 && idx < ids.Length) { bridge.AddEmoteToMedley(ids[idx]); console?.ShowToast($"Added to medley ({bridge.EmoteMedleyQueue.Count})", 1.2f); } } }, CanFavorite = false },
                new FeatureItem { Id = "em_medley_starter", Title = "Emote Medley: Starter Pack", Category = "Medley", Initial = "P", IsToggle = false, ActionLabel = () => "Load", StatusText = () => "Viral Mix, Teto & Anime, Classics", DropdownFactory = () => new DropdownSpec { Title = "Load starter medley", GetOptions = () => BotBridgeClient.StarterMedleyLabels, GetSelectedIndex = () => 0, OnSelectIndex = idx => bridge.LoadStarterMedley(idx) }, CanFavorite = false },
                new FeatureItem { Id = "em_medley_step", Title = "Emote Medley: Step Time", Category = "Medley", Initial = "T", IsToggle = false, ActionLabel = () => BotBridgeClient.MedleyStepLabels[Mathf.Clamp(bridge.EmoteMedleyStepIdx, 0, BotBridgeClient.MedleyStepLabels.Length - 1)], StatusText = () => "Seconds per emote", DropdownFactory = () => new DropdownSpec { Title = "Medley step duration", GetOptions = () => BotBridgeClient.MedleyStepLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.EmoteMedleyStepIdx, 0, BotBridgeClient.MedleyStepLabels.Length - 1), OnSelectIndex = idx => bridge.EmoteMedleyStepIdx = Mathf.Clamp(idx, 0, BotBridgeClient.MedleyStepLabels.Length - 1) }, CanFavorite = false },
                new FeatureItem { Id = "em_medley_loop", Title = "Emote Medley: Loop", Category = "Medley", Initial = "L", IsToggle = true, IsOn = () => bridge.EmoteMedleyLoop, StatusText = () => bridge.EmoteMedleyLoop ? "Loops playlist" : "Plays once", OnPrimary = () => bridge.EmoteMedleyLoop = !bridge.EmoteMedleyLoop, CanFavorite = false },
                new FeatureItem { Id = "em_medley_clear", Title = "Emote Medley: Clear Queue", Category = "Medley", Initial = "C", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => $"{bridge.EmoteMedleyQueue.Count} queued", OnPrimary = () => bridge.ClearEmoteMedley(), CanFavorite = false }
            };

            string[] names = bridge.GetAllEmoteNamesSnapshot(out int[] indices, out string[] cats);
            void AddEmoteCard(int i)
            {
                int emoteIdx = indices[i];
                string eName = names[i];
                string eCat = cats[i];
                list.Add(new FeatureItem
                {
                    Id = $"emote_{emoteIdx}",
                    Title = eName,
                    Category = eCat,
                    Initial = eName.Length > 0 ? eName.Substring(0, 1).ToUpper() : "E",
                    IsToggle = true,
                    IsOn = () => bridge.ActiveEmote == emoteIdx,
                    StatusText = () => bridge.ActiveEmote == emoteIdx ? "Playing" : eCat,
                    OnPrimary = () =>
                    {
                        if (bridge.ActiveEmote == emoteIdx)
                        {
                            BananaEmoteWheel.StopLocalSoloEmote();
                            bridge.StopEmote();
                        }
                        else if (emoteIdx >= 0 && emoteIdx < 57 && bridge.LocalPlayerEmote && !bridge.ShouldSuppressLocalPlayerEmote(emoteIdx) && BananaEmoteWheel.TryStartBuiltInByCatalogIndex(emoteIdx, bridge, console))
                        {
                            return;
                        }
                        else
                        {
                            BananaEmoteWheel.StopLocalSoloEmote();
                            bridge.PlayEmoteByIndex(emoteIdx);
                        }
                    }
                });
            }
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(cats[i], "COLOSSAL", StringComparison.OrdinalIgnoreCase))
                    AddEmoteCard(i);
            }
            for (int i = 0; i < names.Length; i++)
            {
                if (!string.Equals(cats[i], "COLOSSAL", StringComparison.OrdinalIgnoreCase))
                    AddEmoteCard(i);
            }
            return list;
        }

        private List<FeatureItem> BuildSoundsItems()
        {
            var list = new List<FeatureItem>
            {
                new FeatureItem { Id = "sb_stop", Title = "Stop All Sounds", Category = "ALL", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => !string.IsNullOrEmpty(bridge.SoundboardNowPlaying) ? $"Playing: {bridge.SoundboardNowPlaying}" : "Idle", OnPrimary = () => bridge.StopSoundboard(), CanFavorite = false },
                new FeatureItem { Id = "sb_tts_say", Title = "Type & Say (TTS)", Category = "ALL", Initial = "T", IsToggle = false, ActionLabel = () => isPcMode ? "Type" : "Say", StatusText = () => ttsInputFocused ? "Typing in top bar (Enter=Say)" : (isPcMode ? "Click to type custom TTS" : "Quick TTS phrases (or PC/GUI)"), OnPrimary = () => { if (isPcMode) { searchFocused = false; ttsInputFocused = true; } else { OpenDropdown(new DropdownSpec { Title = "QUICK TTS PHRASES", GetOptions = () => QuickTtsPhrases, GetSelectedIndex = () => 0, OnSelectIndex = idx => bridge.SpeakTtsFromMenu(QuickTtsPhrases[Mathf.Clamp(idx, 0, QuickTtsPhrases.Length - 1)]) }); } }, DropdownFactory = () => new DropdownSpec { Title = "QUICK TTS PHRASES", GetOptions = () => QuickTtsPhrases, GetSelectedIndex = () => 0, OnSelectIndex = idx => bridge.SpeakTtsFromMenu(QuickTtsPhrases[Mathf.Clamp(idx, 0, QuickTtsPhrases.Length - 1)]) } },
                new FeatureItem { Id = "sb_tts_wait", Title = "TTS Wait Target", Category = "ALL", Initial = "W", IsToggle = true, IsOn = () => bridge.TtsWaitForTarget, StatusText = () => bridge.TtsWaitForTarget ? "Waits for target to stop" : "Speaks immediately", OnPrimary = () => bridge.TtsWaitForTarget = !bridge.TtsWaitForTarget },
                new FeatureItem { Id = "sb_tts_stop", Title = "Stop TTS", Category = "ALL", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => "Cancel queued/active TTS", OnPrimary = () => bridge.StopTtsFromMenu(), CanFavorite = false },
                new FeatureItem { Id = "sb_loop", Title = "Loop Audio", Category = "ALL", Initial = "L", IsToggle = true, IsOn = () => bridge.SoundboardLoop, StatusText = () => bridge.SoundboardLoop ? "Repeat clip" : "Play once", OnPrimary = () => { bridge.SoundboardLoop = !bridge.SoundboardLoop; bridge.PushSoundboardConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "sb_overlap", Title = "Overlap Audio", Category = "ALL", Initial = "O", IsToggle = true, IsOn = () => bridge.SoundboardOverlap, StatusText = () => bridge.SoundboardOverlap ? "Layer up to 8 clips" : "One clip at a time", OnPrimary = () => { bridge.SoundboardOverlap = !bridge.SoundboardOverlap; bridge.PushSoundboardConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "sb_vol", Title = "Sound Volume", Category = "ALL", Initial = "V", IsToggle = false, ActionLabel = () => $"{Mathf.RoundToInt(bridge.SoundboardVolume * 100f)}%", StatusText = () => "Live mic volume", DropdownFactory = () => new DropdownSpec { Title = "SOUNDBOARD VOLUME", GetOptions = () => BotBridgeClient.SoundboardVolLabels, GetSelectedIndex = () => bridge.GetSoundboardVolPresetIndex(), OnSelectIndex = idx => { bridge.SoundboardVolume = BotBridgeClient.SoundboardVolPresets[Mathf.Clamp(idx, 0, BotBridgeClient.SoundboardVolPresets.Length - 1)]; bridge.PushSoundboardConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "sb_spd", Title = "Sound Speed", Category = "ALL", Initial = "S", IsToggle = false, ActionLabel = () => $"{bridge.SoundboardSpeed:0.##}x", StatusText = () => "Live playback speed", DropdownFactory = () => new DropdownSpec { Title = "SOUNDBOARD SPEED", GetOptions = () => BotBridgeClient.SoundboardSpdLabels, GetSelectedIndex = () => bridge.GetSoundboardSpdPresetIndex(), OnSelectIndex = idx => { bridge.SoundboardSpeed = BotBridgeClient.SoundboardSpdPresets[Mathf.Clamp(idx, 0, BotBridgeClient.SoundboardSpdPresets.Length - 1)]; bridge.PushSoundboardConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "sb_voice_fx", Title = "Voice Filter (DSP)", Category = "ALL", Initial = "F", IsToggle = false, ActionLabel = () => MenuConfig.VoiceFilterLabels[Mathf.Clamp(bridge.VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1)], StatusText = () => "Live TTS + Soundboard filter", OnPrimary = () => { bridge.VoiceFilterMode = (bridge.VoiceFilterMode + 1) % MenuConfig.VoiceFilterLabels.Length; SaveAllConfig(); bridge.PushStateImmediate(); }, DropdownFactory = () => new DropdownSpec { Title = "LIVE VOICE FILTER (DSP)", GetOptions = () => MenuConfig.VoiceFilterLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.VoiceFilterMode, 0, MenuConfig.VoiceFilterLabels.Length - 1), OnSelectIndex = idx => { bridge.VoiceFilterMode = Mathf.Clamp(idx, 0, MenuConfig.VoiceFilterLabels.Length - 1); SaveAllConfig(); bridge.PushStateImmediate(); } }, CanFavorite = false },
                new FeatureItem { Id = "sb_refresh", Title = "Refresh Soundboard", Category = "ALL", Initial = "R", IsToggle = false, ActionLabel = () => "Scan", StatusText = () => $"{bridge.GetSoundboardCount()} clips in Sounds folder", OnPrimary = () => bridge.RefreshSoundboard(), CanFavorite = false },
                new FeatureItem { Id = "dj_play", Title = "DJ Play / Resume", Category = "ALL", Initial = "P", IsToggle = false, ActionLabel = () => "Play", StatusText = () => "Start or resume DJ playlist", OnPrimary = () => bridge.SendDjCommand("play"), CanFavorite = false },
                new FeatureItem { Id = "dj_pause", Title = "DJ Pause", Category = "ALL", Initial = "P", IsToggle = false, ActionLabel = () => "Pause", StatusText = () => "Pause active DJ track", OnPrimary = () => bridge.SendDjCommand("pause"), CanFavorite = false },
                new FeatureItem { Id = "dj_next", Title = "DJ Next Track", Category = "ALL", Initial = "N", IsToggle = false, ActionLabel = () => "Next", StatusText = () => "Skip to next queued track", OnPrimary = () => bridge.SendDjCommand("next"), CanFavorite = false },
                new FeatureItem { Id = "dj_queue_sb", Title = "DJ Queue Soundboard", Category = "ALL", Initial = "Q", IsToggle = false, ActionLabel = () => "Queue", StatusText = () => "Queue all soundboard clips & play", OnPrimary = () => { bridge.SendDjCommand("enqueue_sb"); bridge.SendDjCommand("play"); }, CanFavorite = false },
                new FeatureItem { Id = "dj_autodance", Title = "DJ Auto-Dance", Category = "ALL", Initial = "D", IsToggle = true, IsOn = () => bridge.DjAutoDance, StatusText = () => bridge.DjAutoDance ? "Random emote per track" : "Manual emotes", OnPrimary = () => { bridge.DjAutoDance = !bridge.DjAutoDance; bridge.SendDjCommand("autodance", flag: bridge.DjAutoDance); }, CanFavorite = false },
                new FeatureItem { Id = "dj_stop", Title = "DJ Stop & Clear", Category = "ALL", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => "Stop DJ & empty queue", OnPrimary = () => bridge.SendDjCommand("clear"), CanFavorite = false },
                new FeatureItem { Id = "wt_loopback", Title = "PC Audio Loopback (Watch Together)", Category = "ALL", Initial = "W", IsToggle = true, IsOn = () => bridge.PcAudioLoopback, StatusText = () => bridge.PcAudioLoopback ? "Streaming PC audio (Hulu/browser) to bots" : "Capture your own browser audio for lobby", OnPrimary = () => bridge.TogglePcAudioLoopback(!bridge.PcAudioLoopback), CanFavorite = true },
                new FeatureItem { Id = "wt_play_url", Title = "Play Audio / Video URL", Category = "ALL", Initial = "U", IsToggle = false, ActionLabel = () => "Open", StatusText = () => "Public link via DJ / optional yt-dlp", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Play public audio/video URL", SubmitLabel = "Queue", Placeholder = "https://...", MaxLength = 240, OnSubmit = u => { string clean = (u ?? "").Trim(); if (clean.Length > 0) { bridge.SendDjCommand("enqueue_url", url: clean); console?.ShowToast("Sent URL to BotEngine DJ.", 2.0f); } } }), CanFavorite = false },
                new FeatureItem { Id = "wt_cinema_url", Title = "Open Cinema Screen (Direct URL)", Category = "ALL", Initial = "C", IsToggle = false, ActionLabel = () => "Watch", StatusText = () => "Direct non-DRM .mp4 / stream URL", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Direct video URL for Cinema screen", SubmitLabel = "Play", Placeholder = "https://.../video.mp4", MaxLength = 240, OnSubmit = u => { string clean = (u ?? "").Trim(); if (clean.Length > 0) console?.SpawnAdminDirectUrlVideo(clean); } }), CanFavorite = false }
            };

            string[] names = bridge.GetSoundboardSnapshot(out int[] indices, out string[] cats);
            if (names.Length == 0)
            {
                list.Add(new FeatureItem
                {
                    Id = "sb_empty",
                    Title = "No sound files found yet",
                    Category = "ALL",
                    Initial = "!",
                    IsToggle = false,
                    ActionLabel = () => "Help",
                    StatusText = () => "Drop .mp3/.wav/.ogg in BotEngine\\Sounds",
                    OnPrimary = () => bridge.RefreshSoundboard(),
                    CanFavorite = false
                });
                return list;
            }

            for (int i = 0; i < names.Length; i++)
            {
                int sbIdx = indices[i];
                string sName = names[i];
                string sCat = cats[i];
                list.Add(new FeatureItem
                {
                    Id = $"sb_{sbIdx}_{sName}",
                    Title = sName,
                    Category = sCat,
                    Initial = sName.Length > 0 ? sName.Substring(0, 1).ToUpper() : "S",
                    IsToggle = true,
                    IsOn = () => string.Equals(bridge.SoundboardNowPlaying, sName, StringComparison.OrdinalIgnoreCase),
                    StatusText = () => string.Equals(bridge.SoundboardNowPlaying, sName, StringComparison.OrdinalIgnoreCase) ? "Playing on mic" : "Tap to play",
                    OnPrimary = () => bridge.PlaySoundboardClip(sbIdx)
                });
            }
            return list;
        }

        private List<FeatureItem> BuildSetupItems()
        {
            var items = new List<FeatureItem>
            {
                new FeatureItem
                {
                    Id = "set_theme",
                    Title = "Menu Theme",
                    Category = "Theme",
                    Initial = "T",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => MenuConfig.ThemeNames[Mathf.Clamp(config.ThemeIndex, 0, MenuConfig.ThemeNames.Length - 1)],
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "Menu theme",
                        GetOptions = () => MenuConfig.ThemeNames,
                        GetSelectedIndex = () => Mathf.Clamp(config.ThemeIndex, 0, MenuConfig.ThemeNames.Length - 1),
                        OnSelectIndex = idx => { config.ApplyThemePreset(idx); config.Save(baseDir); ApplyThemeColors(); },
                        GetOptionSwatch = idx => { config.GetThemePreviewColors(idx, out Color surf, out _); return surf; },
                        GetOptionAccentSwatch = idx => { config.GetThemePreviewColors(idx, out _, out Color acc); return acc; }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_studio_surface",
                    Title = "Studio: Window Surface",
                    Category = "Theme",
                    Initial = "W",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => MenuConfig.ToHexRgb(config.GetCustomSurfaceColor()),
                    OnPrimary = () => ToggleInlineDrawerById("set_studio_surface"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetCustomSurfaceColor(),
                        c => { config.ThemeIndex = 28; config.CustomSurfaceR = c.r; config.CustomSurfaceG = c.g; config.CustomSurfaceB = c.b; ApplyThemeColors(); },
                        "Match Card",
                        () => config.GetCustomCardColor(),
                        null,
                        () => { config.CustomSurfaceR = 0.140f; config.CustomSurfaceG = 0.122f; config.CustomSurfaceB = 0.198f; ApplyThemeColors(); }),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_studio_card",
                    Title = "Studio: Card Surface",
                    Category = "Theme",
                    Initial = "C",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => MenuConfig.ToHexRgb(config.GetCustomCardColor()),
                    OnPrimary = () => ToggleInlineDrawerById("set_studio_card"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetCustomCardColor(),
                        c => { config.ThemeIndex = 28; config.CustomCardR = c.r; config.CustomCardG = c.g; config.CustomCardB = c.b; ApplyThemeColors(); },
                        "Match Surface",
                        () => config.GetCustomSurfaceColor(),
                        null,
                        () => { config.CustomCardR = 0.200f; config.CustomCardG = 0.180f; config.CustomCardB = 0.265f; ApplyThemeColors(); }),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_studio_text",
                    Title = "Studio: Text Color",
                    Category = "Theme",
                    Initial = "T",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => MenuConfig.ToHexRgb(config.GetCustomTextColor()),
                    OnPrimary = () => ToggleInlineDrawerById("set_studio_text"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetCustomTextColor(),
                        c => { config.ThemeIndex = 28; config.CustomTextR = c.r; config.CustomTextG = c.g; config.CustomTextB = c.b; ApplyThemeColors(); },
                        "White",
                        () => Color.white,
                        null,
                        () => { config.CustomTextR = 0.950f; config.CustomTextG = 0.940f; config.CustomTextB = 0.970f; ApplyThemeColors(); }),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_studio_save",
                    Title = "Studio: Save Custom Theme",
                    Category = "Theme",
                    Initial = "S",
                    IsToggle = false,
                    ActionLabel = () => "Save",
                    StatusText = () => config.CustomThemeName,
                    OnPrimary = () => OpenKeyboard(new KeyboardSpec
                    {
                        Title = "Save custom theme",
                        SubmitLabel = "Save",
                        Placeholder = "Theme name",
                        MaxLength = 28,
                        OnSubmit = n => { if (config.SaveCustomTheme(n, baseDir)) { config.Save(baseDir); console?.ShowToast($"Saved theme: {config.CustomThemeName}", 1.8f); } }
                    }, config.CustomThemeName),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_studio_load",
                    Title = "Studio: Load Custom Theme",
                    Category = "Theme",
                    Initial = "L",
                    IsToggle = false,
                    ActionLabel = () => "Load",
                    StatusText = () => $"{config.ListCustomThemeNames(baseDir).Length} saved",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "Saved custom themes",
                        GetOptions = () => { var arr = config.ListCustomThemeNames(baseDir); return arr.Length > 0 ? arr : new[] { "(no saved themes)" }; },
                        GetSelectedIndex = () => 0,
                        OnSelectIndex = idx => { var arr = config.ListCustomThemeNames(baseDir); if (idx >= 0 && idx < arr.Length && config.LoadCustomTheme(arr[idx], baseDir)) { config.Save(baseDir); ApplyThemeColors(); console?.ShowToast($"Loaded theme: {arr[idx]}", 1.8f); } }
                    },
                    CanFavorite = false
                },
                new FeatureItem { Id = "set_minihud", Title = "Mini-HUD Bar (Closed)", Category = "Theme", Initial = "H", IsToggle = true, IsOn = () => config.MiniHudEnabled, StatusText = () => config.MiniHudEnabled ? "Shown when menu is closed" : "Hidden", OnPrimary = () => { config.MiniHudEnabled = !config.MiniHudEnabled; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_outline_on", Title = "Window Outline", Category = "Theme", Initial = "O", IsToggle = true, IsOn = () => config.WindowOutlineEnabled, StatusText = () => config.WindowOutlineEnabled ? "Enabled on all windows" : "Hidden", OnPrimary = () => { config.WindowOutlineEnabled = !config.WindowOutlineEnabled; config.Save(baseDir); ApplyThemeColors(); }, CanFavorite = false },
                new FeatureItem
                {
                    Id = "set_outline_col",
                    Title = "Outline Color",
                    Category = "Theme",
                    Initial = "O",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => config.UseCustomOutlineColor ? $"Custom {MenuConfig.ToHexRgb(config.GetWindowOutlineColor())}" : MenuConfig.OutlineColorNames[Mathf.Clamp(config.OutlineColorIndex, 0, MenuConfig.OutlineColorNames.Length - 1)],
                    OnPrimary = () => ToggleInlineDrawerById("set_outline_col"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetWindowOutlineColor(),
                        c => { config.WindowOutlineEnabled = true; config.UseCustomOutlineColor = true; config.CustomOutlineR = c.r; config.CustomOutlineG = c.g; config.CustomOutlineB = c.b; ApplyThemeColors(); },
                        "Match Accent",
                        () => config.GetAccentColor(),
                        () => new DropdownSpec
                        {
                            Title = "Outline color presets",
                            GetOptions = () => MenuConfig.OutlineColorNames,
                            GetSelectedIndex = () => Mathf.Clamp(config.OutlineColorIndex, 0, MenuConfig.OutlineColorNames.Length - 1),
                            OnSelectIndex = idx => { config.WindowOutlineEnabled = true; config.UseCustomOutlineColor = false; config.OutlineColorIndex = Mathf.Clamp(idx, 0, MenuConfig.OutlineColorNames.Length - 1); config.Save(baseDir); ApplyThemeColors(); }
                        },
                        () => { config.WindowOutlineEnabled = true; config.UseCustomOutlineColor = false; config.OutlineColorIndex = 0; config.CustomOutlineR = 0.56f; config.CustomOutlineG = 0.55f; config.CustomOutlineB = 0.60f; ApplyThemeColors(); }),
                    CanFavorite = false
                },
                new FeatureItem { Id = "set_outline_thick", Title = "Outline Thickness", Category = "Theme", Initial = "W", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.OutlineThicknessNames[Mathf.Clamp(config.OutlineThicknessIndex, 0, MenuConfig.OutlineThicknessNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Outline thickness", GetOptions = () => MenuConfig.OutlineThicknessNames, GetSelectedIndex = () => Mathf.Clamp(config.OutlineThicknessIndex, 0, MenuConfig.OutlineThicknessNames.Length - 1), OnSelectIndex = idx => { config.OutlineThicknessIndex = Mathf.Clamp(idx, 0, MenuConfig.OutlineThicknessNames.Length - 1); config.Save(baseDir); ApplyThemeColors(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_round_on", Title = "Rounded Corners", Category = "Theme", Initial = "R", IsToggle = true, IsOn = () => config.RoundedCorners, StatusText = () => config.RoundedCorners ? "Rounded" : "Sharp (Square)", OnPrimary = () => { config.RoundedCorners = !config.RoundedCorners; config.Save(baseDir); ApplyThemeColors(); }, CanFavorite = false },
                new FeatureItem { Id = "set_round_rad", Title = "Corner Radius", Category = "Theme", Initial = "C", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.CornerRadiusLabels[Mathf.Clamp(config.CornerRadiusPreset, 0, MenuConfig.CornerRadiusLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Corner radius", GetOptions = () => MenuConfig.CornerRadiusLabels, GetSelectedIndex = () => Mathf.Clamp(config.CornerRadiusPreset, 0, MenuConfig.CornerRadiusLabels.Length - 1), OnSelectIndex = idx => { config.CornerRadiusPreset = Mathf.Clamp(idx, 0, MenuConfig.CornerRadiusLabels.Length - 1); config.RoundedCorners = true; config.Save(baseDir); ApplyThemeColors(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_text_size", Title = "Menu Text Size", Category = "Theme", Initial = "T", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.TextSizeLabels[Mathf.Clamp(config.TextSizeIndex, 0, MenuConfig.TextSizeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Menu text size", GetOptions = () => MenuConfig.TextSizeLabels, GetSelectedIndex = () => Mathf.Clamp(config.TextSizeIndex, 0, MenuConfig.TextSizeLabels.Length - 1), OnSelectIndex = idx => { config.TextSizeIndex = Mathf.Clamp(idx, 0, MenuConfig.TextSizeLabels.Length - 1); config.Save(baseDir); ApplyThemeColors(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_vr_haptics", Title = "VR Haptic Feedback", Category = "Theme", Initial = "H", IsToggle = true, IsOn = () => config.VrHapticsEnabled, StatusText = () => config.VrHapticsEnabled ? "Controller pulse on hover & click" : "Off", OnPrimary = () => { config.VrHapticsEnabled = !config.VrHapticsEnabled; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_opacity", Title = "Glass Opacity", Category = "Theme", Initial = "O", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.PanelOpacityNames[Mathf.Clamp(config.PanelOpacityIndex, 0, MenuConfig.PanelOpacityNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Panel opacity", GetOptions = () => MenuConfig.PanelOpacityNames, GetSelectedIndex = () => Mathf.Clamp(config.PanelOpacityIndex, 0, MenuConfig.PanelOpacityNames.Length - 1), OnSelectIndex = idx => { config.PanelOpacityIndex = Mathf.Clamp(idx, 0, MenuConfig.PanelOpacityNames.Length - 1); config.Save(baseDir); ApplyThemeColors(); } }, CanFavorite = false },
                new FeatureItem
                {
                    Id = "set_backdrop_image",
                    Title = "Custom Backdrop Image",
                    Category = "Theme",
                    Initial = "I",
                    IsToggle = true,
                    IsOn = () => config.BackdropEnabled && !string.IsNullOrEmpty(config.BackdropFileName),
                    StatusText = () =>
                    {
                        if (config.BackdropEnabled && !string.IsNullOrEmpty(config.BackdropFileName))
                            return $"{config.BackdropFileName} | {Mathf.RoundToInt(config.BackdropOpacity * 100f)}% | Dim {Mathf.RoundToInt(config.BackdropDim * 100f)}% | {MenuConfig.BackdropBlurLabels[Mathf.Clamp(config.BackdropBlur, 0, MenuConfig.BackdropBlurLabels.Length - 1)]}";
                        var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                        return files.Length > 0 ? $"{files.Length} image(s) in BananaBotMenu/Backdrops" : "Drop PNG/JPG in BananaBotMenu/Backdrops";
                    },
                    OnPrimary = () =>
                    {
                        if (config.BackdropEnabled && !string.IsNullOrEmpty(config.BackdropFileName))
                        {
                            config.BackdropEnabled = false;
                            config.Save(baseDir);
                            ApplyBackdropVisuals();
                        }
                        else
                        {
                            if (string.IsNullOrEmpty(config.BackdropFileName))
                            {
                                var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                                if (files.Length == 0)
                                {
                                    OpenBackdropsFolderInExplorer();
                                    console?.ShowToast("Drop PNG/JPG into BananaBotMenu/Backdrops", 2.2f);
                                    return;
                                }
                                config.BackdropFileName = files[0];
                            }
                            config.BackdropEnabled = true;
                            config.Save(baseDir);
                            ApplyBackdropVisuals();
                        }
                    },
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "Backdrop image (BananaBotMenu/Backdrops)",
                        GetOptions = () =>
                        {
                            var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                            var opts = new List<string>(files.Length + 3)
                            {
                                "(None / Off)",
                                "[Open Backdrops Folder]",
                                "[Refresh Image List]"
                            };
                            for (int i = 0; i < files.Length; i++) opts.Add(files[i]);
                            return opts.ToArray();
                        },
                        GetSelectedIndex = () =>
                        {
                            if (!config.BackdropEnabled || string.IsNullOrEmpty(config.BackdropFileName)) return 0;
                            var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                            for (int i = 0; i < files.Length; i++)
                                if (string.Equals(files[i], config.BackdropFileName, StringComparison.OrdinalIgnoreCase))
                                    return i + 3;
                            return 0;
                        },
                        OnSelectIndex = idx =>
                        {
                            if (idx == 0)
                            {
                                config.BackdropEnabled = false;
                                config.Save(baseDir);
                                ApplyBackdropVisuals();
                            }
                            else if (idx == 1)
                            {
                                OpenBackdropsFolderInExplorer();
                            }
                            else if (idx == 2)
                            {
                                MenuBackdropManager.ClearCache();
                                var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                                ApplyBackdropVisuals();
                                console?.ShowToast($"Found {files.Length} backdrop image(s)", 1.8f);
                            }
                            else
                            {
                                var files = MenuBackdropManager.ListBackdropFiles(baseDir);
                                int fi = idx - 3;
                                if (fi >= 0 && fi < files.Length)
                                {
                                    config.BackdropFileName = files[fi];
                                    config.BackdropEnabled = true;
                                    config.Save(baseDir);
                                    ApplyBackdropVisuals();
                                    console?.ShowToast($"Backdrop: {files[fi]}", 1.6f);
                                }
                            }
                        }
                    },
                    InlineDrawerFactory = () => CreateBackdropInlineDrawer(),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_backdrop_tune",
                    Title = "Backdrop Blur / Dim / Opacity",
                    Category = "Theme",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => "Tune",
                    StatusText = () => $"Opacity {Mathf.RoundToInt(config.BackdropOpacity * 100f)}% | Dim {Mathf.RoundToInt(config.BackdropDim * 100f)}% | Blur {MenuConfig.BackdropBlurLabels[Mathf.Clamp(config.BackdropBlur, 0, MenuConfig.BackdropBlurLabels.Length - 1)]}",
                    OnPrimary = () => ToggleInlineDrawerById("set_backdrop_tune"),
                    InlineDrawerFactory = () => CreateBackdropInlineDrawer(),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "set_border",
                    Title = "Accent Color",
                    Category = "Theme",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => config.UseCustomAccentColor ? $"Custom {MenuConfig.ToHexRgb(config.GetBorderColor())}" : MenuConfig.BorderColorNames[Mathf.Clamp(config.BorderColorIndex, 0, MenuConfig.BorderColorNames.Length - 1)],
                    OnPrimary = () => ToggleInlineDrawerById("set_border"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetBorderColor(),
                        c => { config.UseCustomAccentColor = true; config.CustomAccentR = c.r; config.CustomAccentG = c.g; config.CustomAccentB = c.b; ApplyThemeColors(); },
                        "Match Bots",
                        () => bridge.CustomBotColor,
                        () => new DropdownSpec
                        {
                            Title = "Accent color presets",
                            GetOptions = () => MenuConfig.BorderColorNames,
                            GetSelectedIndex = () => Mathf.Clamp(config.BorderColorIndex, 0, MenuConfig.BorderColorNames.Length - 1),
                            OnSelectIndex = idx => { config.UseCustomAccentColor = false; config.BorderColorIndex = Mathf.Clamp(idx, 0, MenuConfig.BorderColorNames.Length - 1); config.Save(baseDir); ApplyThemeColors(); }
                        },
                        () => { config.UseCustomAccentColor = false; config.BorderColorIndex = 0; ApplyThemeColors(); }),
                    CanFavorite = false
                },
                new FeatureItem { Id = "set_size", Title = "Menu Size", Category = "Theme", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.MenuSizeNames[Mathf.Clamp(config.MenuSizeIndex, 0, MenuConfig.MenuSizeNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Menu size", GetOptions = () => MenuConfig.MenuSizeNames, GetSelectedIndex = () => Mathf.Clamp(config.MenuSizeIndex, 0, MenuConfig.MenuSizeNames.Length - 1), OnSelectIndex = idx => { config.MenuSizeIndex = Mathf.Clamp(idx, 0, MenuConfig.MenuSizeNames.Length - 1); config.Save(baseDir); ConfigureCanvasRenderMode(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_mount", Title = "VR Mount Mode", Category = "Theme", Initial = "M", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.MenuMountNames[Mathf.Clamp(config.GetEffectiveMountMode(), 0, MenuConfig.MenuMountNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "VR mount mode", GetOptions = () => MenuConfig.MenuMountNames, GetSelectedIndex = () => config.GetEffectiveMountMode(), OnSelectIndex = idx => { config.MenuMountMode = Mathf.Clamp(idx, 0, MenuConfig.MenuMountNames.Length - 1); config.FollowHead = config.MenuMountMode == 1; config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "set_left_wing", Title = "Left Players Deck", Category = "Theme", Initial = "P", IsToggle = true, IsOn = () => config.ShowLeftPlayersWing, StatusText = () => config.ShowLeftPlayersWing ? "Visible on left arc" : "Hidden", OnPrimary = () => { config.ShowLeftPlayersWing = !config.ShowLeftPlayersWing; config.Save(baseDir); SetArcWindowsVisible(isOpen); ConfigureArcWindowsRenderMode(); UpdatePcOverlayScale(); }, CanFavorite = false },
                new FeatureItem { Id = "set_right_wing", Title = "Right Pop-Out Window", Category = "Theme", Initial = "R", IsToggle = true, IsOn = () => config.ShowRightPopoutWindow && config.RightPopoutTab >= 0, StatusText = () => (config.ShowRightPopoutWindow && config.RightPopoutTab >= 0) ? GetPopoutTabDisplayName(config.RightPopoutTab) : "Docked / Hidden", OnPrimary = () => { bool nowOn = !(config.ShowRightPopoutWindow && config.RightPopoutTab >= 0); config.ShowRightPopoutWindow = nowOn; if (nowOn && config.RightPopoutTab < 0) config.RightPopoutTab = (int)SidebarTab.Sounds; if (!nowOn) { config.RightPopoutPinned = false; rightWingDetached = false; } config.Save(baseDir); SetArcWindowsVisible(isOpen); ConfigureArcWindowsRenderMode(); UpdatePcOverlayScale(); }, CanFavorite = false },
                new FeatureItem { Id = "set_arc_curve", Title = "Arc Wing Curve", Category = "Theme", Initial = "A", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.ArcCurveLabels[Mathf.Clamp(config.ArcCurvePresetIndex, 0, MenuConfig.ArcCurveLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Arc wing curve", GetOptions = () => MenuConfig.ArcCurveLabels, GetSelectedIndex = () => Mathf.Clamp(config.ArcCurvePresetIndex, 0, MenuConfig.ArcCurveLabels.Length - 1), OnSelectIndex = idx => { config.ArcCurvePresetIndex = Mathf.Clamp(idx, 0, MenuConfig.ArcCurveLabels.Length - 1); config.Save(baseDir); StepArcWindowsLayout(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_reset_wings", Title = "Reset Wing Positions", Category = "Theme", Initial = "W", IsToggle = false, ActionLabel = () => "Reset", StatusText = () => "Unpin & snap wings back to arc", OnPrimary = () => { ResetArcWingPositions(); config.Save(baseDir); SetArcWindowsVisible(isOpen); ConfigureArcWindowsRenderMode(); UpdatePcOverlayScale(); }, CanFavorite = false },
                new FeatureItem
                {
                    Id = "set_guncol",
                    Title = "Gun Color",
                    Category = "Gun",
                    Initial = "G",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => config.UseCustomGunColor ? $"Custom {MenuConfig.ToHexRgb(config.GetGunColor())}" : MenuConfig.GunColorNames[Mathf.Clamp(config.GunColorIndex, 0, MenuConfig.GunColorNames.Length - 1)],
                    OnPrimary = () => ToggleInlineDrawerById("set_guncol"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => config.GetGunColor(),
                        c => { config.UseCustomGunColor = true; config.CustomGunR = c.r; config.CustomGunG = c.g; config.CustomGunB = c.b; },
                        "Match Accent",
                        () => config.GetAccentColor(),
                        () => new DropdownSpec
                        {
                            Title = "Gun color presets",
                            GetOptions = () => MenuConfig.GunColorNames,
                            GetSelectedIndex = () => Mathf.Clamp(config.GunColorIndex, 0, MenuConfig.GunColorNames.Length - 1),
                            OnSelectIndex = idx => { config.UseCustomGunColor = false; config.GunColorIndex = Mathf.Clamp(idx, 0, MenuConfig.GunColorNames.Length - 1); config.Save(baseDir); }
                        },
                        () => { config.UseCustomGunColor = false; config.GunColorIndex = 0; }),
                    CanFavorite = false
                },
                new FeatureItem { Id = "set_gunsty", Title = "Gun Beam Style", Category = "Gun", Initial = "L", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.GunStyleNames[Mathf.Clamp(config.GunLineStyle, 0, MenuConfig.GunStyleNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "GUN BEAM STYLE", GetOptions = () => MenuConfig.GunStyleNames, GetSelectedIndex = () => Mathf.Clamp(config.GunLineStyle, 0, MenuConfig.GunStyleNames.Length - 1), OnSelectIndex = idx => { config.GunLineStyle = Mathf.Clamp(idx, 0, MenuConfig.GunStyleNames.Length - 1); config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "set_gunhand", Title = "Swap Gun Hand", Category = "Gun", Initial = "H", IsToggle = true, IsOn = () => config.SwapGunHand, OnPrimary = () => { config.SwapGunHand = !config.SwapGunHand; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_pins", Title = "Show Pin Markers", Category = "Gun", Initial = "P", IsToggle = true, IsOn = () => config.ShowPinMarkers, OnPrimary = () => { config.ShowPinMarkers = !config.ShowPinMarkers; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_ghosts", Title = "Bot Spawn Preview Ghosts", Category = "Gun", Initial = "V", IsToggle = true, IsOn = () => config.ShowSpawnPreviewGhosts, StatusText = () => "Neon hologram before pin/line", OnPrimary = () => { config.ShowSpawnPreviewGhosts = !config.ShowSpawnPreviewGhosts; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_qwheel", Title = "Quick-Wheel Radial Menu", Category = "Theme", Initial = "Q", IsToggle = true, IsOn = () => config.QuickWheelEnabled, StatusText = () => "Hold L-Grip+Y (VR) / Tab (PC)", OnPrimary = () => { config.QuickWheelEnabled = !config.QuickWheelEnabled; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_pc_emote_wheel", Title = "Open Emote Wheel with Key", Category = "Theme", Initial = "B", IsToggle = true, IsOn = () => config.PcEmoteWheelEnabled, StatusText = () => config.PcEmoteWheelEnabled ? $"ON — Hold {BananaKeybinds.GetDisplayLabel(BindAction.EmoteWheelHold)} to open, release to play" : $"OFF — {BananaKeybinds.GetDisplayLabel(BindAction.EmoteWheelHold)} will not open Emote Wheel", OnPrimary = () => { config.PcEmoteWheelEnabled = !config.PcEmoteWheelEnabled; SaveAllConfig(); }, CanFavorite = true },
                new FeatureItem { Id = "set_vr_gestures", Title = "VR Quick-Gesture Shortcuts", Category = "Engine", Initial = "G", IsToggle = true, IsOn = () => config.VrGesturesEnabled, StatusText = () => "Clap=Summon · 2x L-Grip=Target (Alt+G/T)", OnPrimary = () => { config.VrGesturesEnabled = !config.VrGesturesEnabled; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_pip_cam", Title = "Menu PiP Camera", Category = "Theme", Initial = "P", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => PipCameraPanel.ModeLabels[Mathf.Clamp(config.PipCameraMode, 0, PipCameraPanel.ModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MENU PIP CAMERA", GetOptions = () => PipCameraPanel.ModeLabels, GetSelectedIndex = () => Mathf.Clamp(config.PipCameraMode, 0, PipCameraPanel.ModeLabels.Length - 1), OnSelectIndex = idx => { config.PipCameraMode = Mathf.Clamp(idx, 0, PipCameraPanel.ModeLabels.Length - 1); config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "set_accent_pulse", Title = "Accent Pulse", Category = "Theme", Initial = "A", IsToggle = true, IsOn = () => config.AccentPulseEnabled, StatusText = () => "Subtle breathing accent glow", OnPrimary = () => { config.AccentPulseEnabled = !config.AccentPulseEnabled; config.Save(baseDir); ApplyThemeColors(); }, CanFavorite = false },
                new FeatureItem { Id = "set_bg_opacity", Title = "Background Opacity", Category = "Theme", Initial = "O", IsToggle = false, ActionLabel = () => $"{Mathf.RoundToInt(Mathf.Clamp(config.BackgroundOpacity, 0.25f, 1f) * 100f)}%", StatusText = () => "25% transparent to 100% solid", DropdownFactory = () => new DropdownSpec { Title = "BACKGROUND OPACITY", GetOptions = () => OpacitySliderLabels, GetSelectedIndex = () => GetOpacityPresetIndex(), OnSelectIndex = idx => { config.BackgroundOpacity = OpacitySliderPresets[Mathf.Clamp(idx, 0, OpacitySliderPresets.Length - 1)]; config.Save(baseDir); ApplyThemeColors(); } }, CanFavorite = false },
                new FeatureItem { Id = "set_discord_cam", Title = "Discord 3rd-Person Bot Cam Sync", Category = "Engine", Initial = "D", IsToggle = true, IsOn = () => config.DiscordBotCamSync, StatusText = () => config.DiscordBotCamSync ? "Uploading 3rd-person grid every 12s" : "Off (saves GPU bandwidth)", OnPrimary = () => { config.DiscordBotCamSync = !config.DiscordBotCamSync; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_share_export", Title = "Copy Share Code", Category = "Theme", Initial = "S", IsToggle = false, ActionLabel = () => "Copy", StatusText = () => "Export theme & prefs (BNNA1:, zero PII)", OnPrimary = () => { string code = config.ExportShareCode(); SetClipboardText(code); console?.ShowToast($"Copied share code ({code.Length} chars)", 2.2f); }, CanFavorite = false },
                new FeatureItem { Id = "set_share_import", Title = "Import Share Code", Category = "Theme", Initial = "I", IsToggle = false, ActionLabel = () => "Paste", StatusText = () => "Load BNNA1: code from keyboard/clipboard", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Paste BNNA1: share code (blank = clipboard)", SubmitLabel = "Import", Placeholder = "BNNA1:...", MaxLength = 4096, OnSubmit = raw => { string src = string.IsNullOrWhiteSpace(raw) ? GetClipboardText() : raw; if (config.ImportShareCode(src, out string sum)) { config.Save(baseDir); ApplyThemeColors(); ConfigureCanvasRenderMode(); } console?.ShowToast(sum, 2.8f); } }), CanFavorite = false },
                new FeatureItem { Id = "set_diag_zip", Title = "Export Bug Report ZIP", Category = "Engine", Initial = "B", IsToggle = false, ActionLabel = () => "Export", StatusText = () => "Saves sanitized logs to Downloads", OnPrimary = () => { bridge.ExportDiagnosticsZip(out string st); console?.ShowToast(st, 3.0f); }, CanFavorite = false },
                new FeatureItem { Id = "set_rate", Title = "Bot Update Rate", Category = "Engine", Initial = "H", IsToggle = false, ActionLabel = () => $"{config.GetBotUpdateRateHz()} Hz", StatusText = () => "20–144 Hz uncapped", DropdownFactory = () => new DropdownSpec { Title = "BOT UPDATE RATE", GetOptions = () => MenuConfig.BotRateNames, GetSelectedIndex = () => config.GetBotRatePresetIndex(), OnSelectIndex = idx => { config.BotUpdateRateHz = MenuConfig.BotRateValues[Mathf.Clamp(idx, 0, MenuConfig.BotRateValues.Length - 1)]; config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "set_turbo", Title = "144 Hz Turbo", Category = "Engine", Initial = "T", IsToggle = true, IsOn = () => config.GetBotUpdateRateHz() >= 144, OnPrimary = () => { config.BotUpdateRateHz = config.GetBotUpdateRateHz() >= 144 ? 60 : 144; config.Save(baseDir); }, CanFavorite = false },
                new FeatureItem { Id = "set_sfx", Title = "Click Sound", Category = "Engine", Initial = "C", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => MenuConfig.ClickSoundNames[Mathf.Clamp(config.ClickSoundIndex, 0, MenuConfig.ClickSoundNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "CLICK SOUND", GetOptions = () => MenuConfig.ClickSoundNames, GetSelectedIndex = () => Mathf.Clamp(config.ClickSoundIndex, 0, MenuConfig.ClickSoundNames.Length - 1), OnSelectIndex = idx => { config.ClickSoundIndex = Mathf.Clamp(idx, 0, MenuConfig.ClickSoundNames.Length - 1); config.Save(baseDir); } }, CanFavorite = false },
                new FeatureItem { Id = "set_save_cfg", Title = "Save Config Now", Category = "Engine", Initial = "S", IsToggle = false, ActionLabel = () => "Save", StatusText = () => System.IO.Path.GetFileName(MenuConfig.GetResolvedConfigPath(baseDir)), OnPrimary = () => { bool ok = SaveAllConfig(); console?.ShowToast(ok ? "Saved YellowBotMenu_Config.json" : "Save FAILED — check BepInEx LogOutput.log", 2.4f); }, CanFavorite = false },
                new FeatureItem { Id = "set_prof_save", Title = "Save Engine Profile", Category = "Engine", Initial = "P", IsToggle = false, ActionLabel = () => "Save", StatusText = () => $"Active: {config.ActiveProfileName}", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Save BotEngine profile", SubmitLabel = "Save", Placeholder = "Profile name", MaxLength = 28, OnSubmit = n => { string nm = string.IsNullOrWhiteSpace(n) ? "Default" : n.Trim(); config.ActiveProfileName = nm; config.Save(baseDir); bridge.SendProfileSave(nm); } }, config.ActiveProfileName), CanFavorite = false },
                new FeatureItem { Id = "set_prof_load", Title = "Load Engine Profile", Category = "Engine", Initial = "L", IsToggle = false, ActionLabel = () => "Load", StatusText = () => "Load saved JSON profile from BotEngine", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Load BotEngine profile", SubmitLabel = "Load", Placeholder = "Profile name", MaxLength = 28, OnSubmit = n => { string nm = string.IsNullOrWhiteSpace(n) ? "Default" : n.Trim(); config.ActiveProfileName = nm; config.Save(baseDir); bridge.SendProfileLoad(nm); } }, config.ActiveProfileName), CanFavorite = false },
                new FeatureItem { Id = "set_reset", Title = "Reset Theme Defaults", Category = "Theme", Initial = "R", IsToggle = false, ActionLabel = () => "Reset", OnPrimary = () => { config.ResetDefaults(); config.Save(baseDir); ApplyThemeColors(); ConfigureCanvasRenderMode(); }, CanFavorite = false }
            };
            items.AddRange(BuildKeybindItems());
            return items;
        }

        private List<FeatureItem> BuildBetaItems()
        {
            if (!BananaConsole.IsLocalBetaUser) return new List<FeatureItem>();
            var items = new List<FeatureItem>
            {
                // Modes (locked to authorized Beta PlayFab IDs)
                new FeatureItem { Id = "beta_mode_cinematic", Title = "Cinematic Director [BETA]", Category = "Modes", Initial = "C", IsToggle = true, IsOn = () => bridge.Mode == 98 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Paparazzi camera arc around target", OnPrimary = () => SetMode(98), CanFavorite = true },
                new FeatureItem { Id = "beta_freeze_frame", Title = "Freeze-Frame Mannequins", Category = "Modes", Initial = "F", IsToggle = true, IsOn = () => bridge.BetaFreezeFrame, StatusText = () => "Lock Cinematic Director bots motionless", OnPrimary = () => { bridge.BetaFreezeFrame = !bridge.BetaFreezeFrame; if (bridge.BetaFreezeFrame && bridge.Mode != 98) SetMode(98); }, CanFavorite = true },
                new FeatureItem { Id = "beta_mode_battle", Title = "1v1 Dance Battle [BETA]", Category = "Modes", Initial = "D", IsToggle = true, IsOn = () => bridge.Mode == 99 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Slots 0 & 1 battle, crowd cheers", OnPrimary = () => SetMode(99), CanFavorite = true },
                new FeatureItem { Id = "beta_mode_rlgl", Title = "Red Light Green Light [BETA]", Category = "Modes", Initial = "R", IsToggle = true, IsOn = () => bridge.Mode == 100 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "5s groove / 3.5s stare freeze", OnPrimary = () => SetMode(100), CanFavorite = true },
                new FeatureItem { Id = "beta_mode_fireworks", Title = "High-Five Fireworks Ring [BETA]", Category = "Modes", Initial = "5", IsToggle = true, IsOn = () => bridge.Mode == 105 && !bridge.CopyMovement && !bridge.FreezeBots, StatusText = () => "Paired ring triggering vanilla High-Five & Fist-Bump bursts", OnPrimary = () => SetMode(105), CanFavorite = true },

                // Shrink (locked to authorized Beta PlayFab IDs - unmodded-visible Forest Train sync pulse)
                new FeatureItem { Id = "beta_bot_tiny", Title = "Bot Train Shrink [BETA]", Category = "Shrink", Initial = "S", IsToggle = true, IsOn = () => bridge.BotTrainShrink, StatusText = () => bridge.BotTrainShrink ? $"Tiny anywhere ({bridge.DetectedTrainScale:0.00}x, unmodded sync)" : "Normal 1.0x", OnPrimary = () => bridge.ToggleBotTrainShrink(), CanFavorite = true },
                new FeatureItem { Id = "beta_local_tiny", Title = "Player Train Shrink [BETA]", Category = "Shrink", Initial = "P", IsToggle = true, IsOn = () => bridge.LocalTrainShrink, StatusText = () => !bridge.LocalTrainShrink ? "Normal 1.0x" : $"Tiny anywhere ({BotBridgeClient.GetLocalPlayerScale():0.00}x, unmodded sync)", OnPrimary = () => bridge.ToggleLocalTrainShrink(), CanFavorite = true },

                // Hoverboard (Beta only)
                new FeatureItem { Id = "vfx_bot_hb", Title = "Bot Hoverboard [BETA]", Category = "Hoverboard", Initial = "H", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HoverboardModeLabels[Mathf.Clamp(bridge.BotHoverboardMode, 0, BotBridgeClient.HoverboardModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT HOVERBOARD", GetOptions = () => BotBridgeClient.HoverboardModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotHoverboardMode, 0, BotBridgeClient.HoverboardModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotHoverboardMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_bot_hb_drop", Title = "Bots Drop Hoverboards [BETA]", Category = "Hoverboard", Initial = "D", IsToggle = false, ActionLabel = () => "Drop", StatusText = () => "Drop rideable boards for lobby", OnPrimary = () => bridge.TriggerBotsDropHoverboards(), CanFavorite = false },
                new FeatureItem { Id = "vfx_me_hb", Title = "My Hoverboard [BETA]", Category = "Hoverboard", Initial = "H", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HoverboardModeLabels[Mathf.Clamp(bridge.LocalHoverboardMode, 0, BotBridgeClient.HoverboardModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY HOVERBOARD", GetOptions = () => BotBridgeClient.HoverboardModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalHoverboardMode, 0, BotBridgeClient.HoverboardModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalHoverboardMode = idx } },
                new FeatureItem { Id = "vfx_me_hb_drop", Title = "My Drop Hoverboard [BETA]", Category = "Hoverboard", Initial = "D", IsToggle = false, ActionLabel = () => "Drop", StatusText = () => "Drop rideable board", OnPrimary = () => bridge.TriggerLocalDropHoverboard(), CanFavorite = false },

                // FX Spam, Snowball Spam, Stealth Hand Blaster & GTFX Suite (Beta only)
                new FeatureItem { Id = "vfx_bot_br_spam", Title = "Bots Bracelet Particle Spam [BETA]", Category = "FX Spam", Initial = "B", IsToggle = true, IsOn = () => bridge.BotBraceletMode == 4, StatusText = () => "Hyper alternating L/R appear+break burst", OnPrimary = () => { bridge.BotBraceletMode = bridge.BotBraceletMode == 4 ? 0 : 4; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_me_br_spam", Title = "My Bracelet Particle Spam [BETA]", Category = "FX Spam", Initial = "B", IsToggle = true, IsOn = () => bridge.LocalBraceletMode == 4, StatusText = () => "Hyper alternating L/R burst every PUN tick", OnPrimary = () => bridge.LocalBraceletMode = bridge.LocalBraceletMode == 4 ? 0 : 4 },
                new FeatureItem { Id = "vfx_stealth_snow", Title = "Stealth Snowball From My Hand [BETA]", Category = "FX Spam", Initial = "S", IsToggle = true, IsOn = () => bridge.BotSnowballMode == 5, StatusText = () => bridge.BotSnowballMode == 5 ? $"{BotBridgeClient.SnowballFireRateLabels[Mathf.Clamp(bridge.SnowballFireRate, 0, 2)]} · {(bridge.BotStealthAutoFire ? "Auto-Stream" : "Trigger / F")}" : "Bots hidden below hand, stream from you", OnPrimary = () => { bridge.BotSnowballMode = bridge.BotSnowballMode == 5 ? 0 : 5; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_stealth_auto", Title = "Stealth Hand Auto-Stream [BETA]", Category = "FX Spam", Initial = "A", IsToggle = true, IsOn = () => bridge.BotStealthAutoFire, StatusText = () => "Continuous stream without holding trigger", OnPrimary = () => { bridge.BotStealthAutoFire = !bridge.BotStealthAutoFire; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_snow", Title = "Bot Custom Snowballs [BETA]", Category = "FX Spam", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.SnowballModeLabels[Mathf.Clamp(bridge.BotSnowballMode, 0, BotBridgeClient.SnowballModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT SNOWBALLS", GetOptions = () => BotBridgeClient.SnowballModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotSnowballMode, 0, BotBridgeClient.SnowballModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotSnowballMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_proj_col_mode", Title = "Projectile Color Mode [BETA]", Category = "FX Spam", Initial = "C", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.ProjectileColorModeLabels[Mathf.Clamp(bridge.ProjectileColorMode, 0, BotBridgeClient.ProjectileColorModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "PROJECTILE COLOR MODE", GetOptions = () => BotBridgeClient.ProjectileColorModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.ProjectileColorMode, 0, BotBridgeClient.ProjectileColorModeLabels.Length - 1), OnSelectIndex = idx => { bridge.ProjectileColorMode = idx; SaveAllConfig(); bridge.PushStateImmediate(); } } },
                new FeatureItem
                {
                    Id = "vfx_proj_col_custom",
                    Title = "Custom Projectile Color [BETA]",
                    Category = "FX Spam",
                    Initial = "P",
                    IsToggle = false,
                    ActionLabel = () => "Color",
                    StatusText = () => $"Bots, hidden hand blaster & self ({MenuConfig.ToHexRgb(bridge.CustomProjectileColor)})",
                    OnPrimary = () => ToggleInlineDrawerById("vfx_proj_col_custom"),
                    InlineDrawerFactory = () => CreateLiveColorPickerDrawer(
                        () => bridge.CustomProjectileColor,
                        c => { bridge.ProjectileColorMode = 1; bridge.CustomProjectileColor = c; SaveAllConfig(); bridge.PushStateImmediate(); },
                        "Banana Gold",
                        () => new Color(1f, 0.85f, 0.1f, 1f),
                        () => new DropdownSpec
                        {
                            Title = "PROJECTILE COLOR MODE",
                            GetOptions = () => BotBridgeClient.ProjectileColorModeLabels,
                            GetSelectedIndex = () => Mathf.Clamp(bridge.ProjectileColorMode, 0, BotBridgeClient.ProjectileColorModeLabels.Length - 1),
                            OnSelectIndex = idx => { bridge.ProjectileColorMode = idx; SaveAllConfig(); bridge.PushStateImmediate(); }
                        },
                        () => { bridge.ProjectileColorMode = 2; bridge.CustomProjectileColor = new Color(1f, 0.85f, 0.1f, 1f); SaveAllConfig(); bridge.PushStateImmediate(); }),
                    CanFavorite = true
                },
                new FeatureItem { Id = "vfx_bot_rapid_snow", Title = "Bots Rapid Snowball Fire [BETA]", Category = "FX Spam", Initial = "R", IsToggle = true, IsOn = () => bridge.BotSnowballMode == 4, StatusText = () => bridge.BotSnowballMode == 4 ? $"{BotBridgeClient.SnowballFireRateLabels[Mathf.Clamp(bridge.SnowballFireRate, 0, 2)]} · {bridge.SnowballSpeed:0} m/s" : "Rapid dual-hand bot barrage", OnPrimary = () => { bridge.BotSnowballMode = bridge.BotSnowballMode == 4 ? 0 : 4; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_toss", Title = "Bots Toss Snowballs [BETA]", Category = "FX Spam", Initial = "T", IsToggle = false, ActionLabel = () => "Toss", StatusText = () => "Throw tinted arcs for catch", OnPrimary = () => bridge.TriggerBotsTossSnowballs(), CanFavorite = false },
                new FeatureItem { Id = "vfx_snow_rate", Title = "Snowball Fire Rate [BETA]", Category = "FX Spam", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.SnowballFireRateLabels[Mathf.Clamp(bridge.SnowballFireRate, 0, 2)], DropdownFactory = () => new DropdownSpec { Title = "SNOWBALL FIRE RATE", GetOptions = () => BotBridgeClient.SnowballFireRateLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.SnowballFireRate, 0, 2), OnSelectIndex = idx => { bridge.SnowballFireRate = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_snow_spd", Title = "Snowball Throw Speed [BETA]", Category = "FX Spam", Initial = "V", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => $"{bridge.SnowballSpeed:0} m/s", DropdownFactory = () => new DropdownSpec { Title = "SNOWBALL SPEED", GetOptions = () => BotBridgeClient.SnowballSpeedLabels, GetSelectedIndex = () => { int b = 1; float bd = 999f; for (int i = 0; i < BotBridgeClient.SnowballSpeedPresets.Length; i++) { float d = Mathf.Abs(bridge.SnowballSpeed - BotBridgeClient.SnowballSpeedPresets[i]); if (d < bd) { bd = d; b = i; } } return b; }, OnSelectIndex = idx => { bridge.SnowballSpeed = BotBridgeClient.SnowballSpeedPresets[Mathf.Clamp(idx, 0, BotBridgeClient.SnowballSpeedPresets.Length - 1)]; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_snow_aim", Title = "Bots Aim Snowballs At Target [BETA]", Category = "FX Spam", Initial = "A", IsToggle = true, IsOn = () => bridge.BotSnowballAimTarget, StatusText = () => "Arc toward selected target", OnPrimary = () => { bridge.BotSnowballAimTarget = !bridge.BotSnowballAimTarget; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_splash", Title = "Bots Water Splash FX [BETA]", Category = "FX Spam", Initial = "P", IsToggle = false, ActionLabel = () => "Splash", StatusText = () => "Ripple & plume anywhere", OnPrimary = () => bridge.TriggerBotsSplash(), CanFavorite = false },
                new FeatureItem { Id = "vfx_bot_autosplash", Title = "Bots Auto Flip Splash [BETA]", Category = "FX Spam", Initial = "P", IsToggle = true, IsOn = () => bridge.BotAutoSplash, StatusText = () => "Splash on flip landings", OnPrimary = () => { bridge.BotAutoSplash = !bridge.BotAutoSplash; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_sparkle", Title = "Bots Gold Pulse [BETA]", Category = "FX Spam", Initial = "G", IsToggle = false, ActionLabel = () => "Pulse", StatusText = () => "Cosmetic equip chime & burst", OnPrimary = () => bridge.TriggerBotsSparkle(), CanFavorite = false },
                new FeatureItem { Id = "vfx_bot_sparkle_loop", Title = "Bots Gold Pulse Loop [BETA]", Category = "FX Spam", Initial = "G", IsToggle = true, IsOn = () => bridge.BotSparkleLoop, StatusText = () => "Repeating safe gold sparkle burst", OnPrimary = () => { bridge.BotSparkleLoop = !bridge.BotSparkleLoop; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_autosparkle", Title = "Bots Auto TP Sparkle [BETA]", Category = "FX Spam", Initial = "G", IsToggle = true, IsOn = () => bridge.BotAutoSparkle, StatusText = () => "Sparkle on summon/TP", OnPrimary = () => { bridge.BotAutoSparkle = !bridge.BotAutoSparkle; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_hf", Title = "Bots High-Five / Fist-Bump FX [BETA]", Category = "FX Spam", Initial = "5", IsToggle = true, IsOn = () => bridge.BotHighFiveFx, StatusText = () => "Triggers vanilla hand bursts", OnPrimary = () => { bridge.BotHighFiveFx = !bridge.BotHighFiveFx; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_me_snow", Title = "My Custom Snowballs [BETA]", Category = "FX Spam", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.LocalSnowballLabels[Mathf.Clamp(bridge.LocalSnowballMode, 0, BotBridgeClient.LocalSnowballLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY SNOWBALLS", GetOptions = () => BotBridgeClient.LocalSnowballLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalSnowballMode, 0, BotBridgeClient.LocalSnowballLabels.Length - 1), OnSelectIndex = idx => bridge.LocalSnowballMode = idx } },
                new FeatureItem { Id = "vfx_me_rapid_snow", Title = "My Rapid Snowball Hand [BETA]", Category = "FX Spam", Initial = "R", IsToggle = true, IsOn = () => bridge.LocalRapidSnowball, StatusText = () => "Hold VR Trigger or F key (dual-wield)", OnPrimary = () => bridge.LocalRapidSnowball = !bridge.LocalRapidSnowball },
                new FeatureItem { Id = "vfx_me_toss", Title = "My Toss Snowball [BETA]", Category = "FX Spam", Initial = "T", IsToggle = false, ActionLabel = () => "Toss", StatusText = () => "Launch tinted snowball", OnPrimary = () => bridge.TriggerLocalTossSnowball(), CanFavorite = false },
                new FeatureItem { Id = "vfx_me_splash", Title = "My Water Splash FX [BETA]", Category = "FX Spam", Initial = "P", IsToggle = false, ActionLabel = () => "Splash", StatusText = () => "Ripple & plume anywhere", OnPrimary = () => bridge.TriggerLocalSplash(), CanFavorite = false },
                new FeatureItem { Id = "vfx_me_autosplash", Title = "My Auto Landing Splash [BETA]", Category = "FX Spam", Initial = "P", IsToggle = true, IsOn = () => bridge.LocalAutoSplash, StatusText = () => "Splash when landing jumps", OnPrimary = () => bridge.LocalAutoSplash = !bridge.LocalAutoSplash },
                new FeatureItem { Id = "vfx_me_sparkle", Title = "My Gold Pulse [BETA]", Category = "FX Spam", Initial = "G", IsToggle = false, ActionLabel = () => "Pulse", StatusText = () => "Cosmetic equip chime & burst", OnPrimary = () => bridge.TriggerLocalSparkle(), CanFavorite = false },
                new FeatureItem { Id = "vfx_me_sparkle_loop", Title = "My Gold Pulse Loop [BETA]", Category = "FX Spam", Initial = "G", IsToggle = true, IsOn = () => bridge.LocalSparkleLoop, StatusText = () => "Repeating safe gold sparkle burst", OnPrimary = () => bridge.LocalSparkleLoop = !bridge.LocalSparkleLoop },
                new FeatureItem { Id = "vfx_gtfx_me_show", Title = "My GTFX Lightshow Combo [BETA]", Category = "FX Spam", Initial = "L", IsToggle = true, IsOn = () => bridge.LocalGtfxShow, StatusText = () => "Sparkle, splash, geode, snow & crystal taps", OnPrimary = () => bridge.LocalGtfxShow = !bridge.LocalGtfxShow },
                new FeatureItem { Id = "vfx_gtfx_me_tap", Title = "My Surface Hand-Tap FX [BETA]", Category = "FX Spam", Initial = "T", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HandTapFxModeLabels[Mathf.Clamp(bridge.LocalHandTapFxMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY SURFACE TAP FX", GetOptions = () => BotBridgeClient.HandTapFxModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalHandTapFxMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalHandTapFxMode = idx } },
                new FeatureItem { Id = "vfx_gtfx_me_geode", Title = "My Geode Crystal FX [BETA]", Category = "FX Spam", Initial = "C", IsToggle = true, IsOn = () => bridge.LocalGeodeFx, StatusText = () => "Crystal crack sound loop", OnPrimary = () => bridge.LocalGeodeFx = !bridge.LocalGeodeFx },
                new FeatureItem { Id = "vfx_gtfx_me_snowburst", Title = "My Snow Burst Aura [BETA]", Category = "FX Spam", Initial = "B", IsToggle = true, IsOn = () => bridge.LocalSnowBurstFx, StatusText = () => "Native snowball impact puff on you", OnPrimary = () => bridge.LocalSnowBurstFx = !bridge.LocalSnowBurstFx },
                new FeatureItem { Id = "vfx_gtfx_me_splashaura", Title = "My Water Ripple Aura [BETA]", Category = "FX Spam", Initial = "W", IsToggle = true, IsOn = () => bridge.LocalSplashAura, StatusText = () => "Periodic splash & ripple FX", OnPrimary = () => bridge.LocalSplashAura = !bridge.LocalSplashAura },
                new FeatureItem { Id = "vfx_gtfx_bot_show", Title = "Bots GTFX Lightshow Combo [BETA]", Category = "FX Spam", Initial = "L", IsToggle = true, IsOn = () => bridge.BotGtfxShow, StatusText = () => "Staggered squad FX choreography", OnPrimary = () => { bridge.BotGtfxShow = !bridge.BotGtfxShow; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_gtfx_bot_tap", Title = "Bots Surface Hand-Tap FX [BETA]", Category = "FX Spam", Initial = "T", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HandTapFxModeLabels[Mathf.Clamp(bridge.BotHandTapFxMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS SURFACE TAP FX", GetOptions = () => BotBridgeClient.HandTapFxModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotHandTapFxMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotHandTapFxMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_footstep_trail", Title = "Footstep Surface Trail [BETA]", Category = "FX Spam", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HandTapFxModeLabels[Mathf.Clamp(bridge.BotFootstepTrailMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "FOOTSTEP SURFACE TRAIL", GetOptions = () => BotBridgeClient.HandTapFxModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotFootstepTrailMode, 0, BotBridgeClient.HandTapFxModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotFootstepTrailMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_water_walk", Title = "Water-Walk Ripple Trail [BETA]", Category = "FX Spam", Initial = "W", IsToggle = true, IsOn = () => bridge.BotWaterWalkTrail, StatusText = () => "Unmodded splash ripples under moving bots", OnPrimary = () => { bridge.BotWaterWalkTrail = !bridge.BotWaterWalkTrail; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_beat_sync", Title = "Beat-Synced FX Pulse [BETA]", Category = "FX Spam", Initial = "B", IsToggle = true, IsOn = () => bridge.BotBeatSyncFx, StatusText = () => "Fire sparkles & taps on music bass beats", OnPrimary = () => { bridge.BotBeatSyncFx = !bridge.BotBeatSyncFx; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_hb_ramp_drop", Title = "Hoverboard Stunt Ramp Drop [BETA]", Category = "Hoverboard", Initial = "R", IsToggle = true, IsOn = () => bridge.BotHoverboardRampDrop, StatusText = () => "Auto-drop spinning boards at peaks", OnPrimary = () => { bridge.BotHoverboardRampDrop = !bridge.BotHoverboardRampDrop; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_gtfx_bot_geode", Title = "Bots Geode Crystal FX [BETA]", Category = "FX Spam", Initial = "C", IsToggle = true, IsOn = () => bridge.BotGeodeFx, StatusText = () => "Crystal crack sound loop", OnPrimary = () => { bridge.BotGeodeFx = !bridge.BotGeodeFx; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_gtfx_bot_snowburst", Title = "Bots Snow Burst Aura [BETA]", Category = "FX Spam", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.BotSnowBurstLabels[Mathf.Clamp(bridge.BotSnowBurstFx, 0, BotBridgeClient.BotSnowBurstLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS SNOW BURST AURA", GetOptions = () => BotBridgeClient.BotSnowBurstLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotSnowBurstFx, 0, BotBridgeClient.BotSnowBurstLabels.Length - 1), OnSelectIndex = idx => { bridge.BotSnowBurstFx = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_snowburst_gun", Title = "Snow Burst Target Gun [BETA]", Category = "FX Spam", Initial = "G", IsToggle = true, IsOn = () => bridge.LocalSnowBurstGun, StatusText = () => "Aim & hold Trigger / LMB to snow-puff any player", OnPrimary = () => { bridge.LocalSnowBurstGun = !bridge.LocalSnowBurstGun; if (!bridge.LocalSnowBurstGun) bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_gtfx_bot_splashaura", Title = "Bots Water Ripple Aura [BETA]", Category = "FX Spam", Initial = "W", IsToggle = true, IsOn = () => bridge.BotSplashAura, StatusText = () => "Periodic splash & ripple FX", OnPrimary = () => { bridge.BotSplashAura = !bridge.BotSplashAura; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_bot_quest_score", Title = "Bots Quest Score Badge [BETA]", Category = "FX Spam", Initial = "Q", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.QuestScoreModeLabels[Mathf.Clamp(bridge.BotQuestScoreMode, 0, BotBridgeClient.QuestScoreModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS QUEST SCORE BADGE", GetOptions = () => BotBridgeClient.QuestScoreModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotQuestScoreMode, 0, BotBridgeClient.QuestScoreModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotQuestScoreMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_me_quest_score", Title = "My Quest Score Badge [BETA]", Category = "FX Spam", Initial = "Q", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.QuestScoreModeLabels[Mathf.Clamp(bridge.LocalQuestScoreMode, 0, BotBridgeClient.QuestScoreModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY QUEST SCORE BADGE", GetOptions = () => BotBridgeClient.QuestScoreModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalQuestScoreMode, 0, BotBridgeClient.QuestScoreModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalQuestScoreMode = idx } },
                new FeatureItem { Id = "vfx_bot_ranked_badge", Title = "Bots Ranked Tier Badge [BETA]", Category = "FX Spam", Initial = "R", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.RankedBadgeModeLabels[Mathf.Clamp(bridge.BotRankedBadgeMode, 0, BotBridgeClient.RankedBadgeModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS RANKED TIER BADGE", GetOptions = () => BotBridgeClient.RankedBadgeModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotRankedBadgeMode, 0, BotBridgeClient.RankedBadgeModeLabels.Length - 1), OnSelectIndex = idx => { bridge.BotRankedBadgeMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_me_ranked_badge", Title = "My Ranked Tier Badge [BETA]", Category = "FX Spam", Initial = "R", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.RankedBadgeModeLabels[Mathf.Clamp(bridge.LocalRankedBadgeMode, 0, BotBridgeClient.RankedBadgeModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY RANKED TIER BADGE", GetOptions = () => BotBridgeClient.RankedBadgeModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalRankedBadgeMode, 0, BotBridgeClient.RankedBadgeModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalRankedBadgeMode = idx } },
                new FeatureItem { Id = "vfx_critters_fx_mode", Title = "Critters FX Type [BETA]", Category = "FX Spam", Initial = "C", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.CrittersFxModeLabels[Mathf.Clamp(bridge.LocalCrittersFxMode, 0, BotBridgeClient.CrittersFxModeLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "CRITTERS ZONE FX", GetOptions = () => BotBridgeClient.CrittersFxModeLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalCrittersFxMode, 0, BotBridgeClient.CrittersFxModeLabels.Length - 1), OnSelectIndex = idx => bridge.LocalCrittersFxMode = idx } },
                new FeatureItem { Id = "vfx_critters_fx_fire", Title = "Trigger Critters FX [BETA]", Category = "FX Spam", Initial = "!", IsToggle = false, ActionLabel = () => "Fire", StatusText = () => bridge.HasCrittersAuthority() ? "Zone authority ready" : "Requires Critters zone authority", OnPrimary = () => bridge.TriggerLocalCrittersFx(), CanFavorite = false },
                new FeatureItem { Id = "vfx_critters_fx_loop", Title = "Critters FX Loop [BETA]", Category = "FX Spam", Initial = "C", IsToggle = true, IsOn = () => bridge.LocalCrittersFxLoop, StatusText = () => bridge.HasCrittersAuthority() ? "Repeating Critters FX" : "Waits for Critters zone authority", OnPrimary = () => bridge.LocalCrittersFxLoop = !bridge.LocalCrittersFxLoop },

                // 19 Approved Unmodded-Visible Beta FX Extensions (1,2,3,4,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20 - #5 Drum Solo skipped)
                new FeatureItem { Id = "vfx_status_aura", Title = "Bot Status Particle Aura [BETA]", Category = "FX Spam", Initial = "A", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.StatusParticleAuraLabels[Mathf.Clamp(bridge.BotStatusParticleAura, 0, BotBridgeClient.StatusParticleAuraLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOT STATUS PARTICLES", GetOptions = () => BotBridgeClient.StatusParticleAuraLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotStatusParticleAura, 0, BotBridgeClient.StatusParticleAuraLabels.Length - 1), OnSelectIndex = idx => bridge.BotStatusParticleAura = idx } },
                new FeatureItem { Id = "vfx_gold_wave", Title = "Bots Staggered Gold Wave [BETA]", Category = "FX Spam", Initial = "W", IsToggle = true, IsOn = () => bridge.BotGoldWaveChoreo, StatusText = () => "Safe >= 2.45s staggered sparkle wave", OnPrimary = () => { bridge.BotGoldWaveChoreo = !bridge.BotGoldWaveChoreo; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_quest_chime_fire", Title = "Quest Points Chime Cascade [BETA]", Category = "World FX", Initial = "Q", IsToggle = false, ActionLabel = () => "Chime", StatusText = () => "Event 13 board claim chime burst", OnPrimary = () => bridge.TriggerQuestPointsChime(), CanFavorite = false },
                new FeatureItem { Id = "vfx_quest_chime_loop", Title = "Quest Points Chime Loop [BETA]", Category = "World FX", Initial = "Q", IsToggle = true, IsOn = () => bridge.BotQuestChimeLoop, StatusText = () => "Repeat chime cascade every 3.5s", OnPrimary = () => bridge.BotQuestChimeLoop = !bridge.BotQuestChimeLoop },
                new FeatureItem { Id = "vfx_cauldron_fire", Title = "Magic Cauldron Splash FX [BETA]", Category = "World FX", Initial = "M", IsToggle = false, ActionLabel = () => "Splash", StatusText = () => "Trigger cauldron ingredient FX", OnPrimary = () => bridge.TriggerMagicCauldronSplash(), CanFavorite = false },
                new FeatureItem { Id = "vfx_cauldron_loop", Title = "Magic Cauldron Splash Loop [BETA]", Category = "World FX", Initial = "M", IsToggle = true, IsOn = () => bridge.LocalCauldronLoop, StatusText = () => "Repeat ingredient splash FX", OnPrimary = () => bridge.LocalCauldronLoop = !bridge.LocalCauldronLoop },
                new FeatureItem { Id = "vfx_bot_instr", Title = "Bots Instrument Riff [BETA]", Category = "FX Spam", Initial = "I", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.SelfInstrRiffLabels[Mathf.Clamp(bridge.BotSelfInstrRiffMode, 0, BotBridgeClient.SelfInstrRiffLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS INSTRUMENT RIFF", GetOptions = () => BotBridgeClient.SelfInstrRiffLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotSelfInstrRiffMode, 0, BotBridgeClient.SelfInstrRiffLabels.Length - 1), OnSelectIndex = idx => { bridge.BotSelfInstrRiffMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_me_instr", Title = "My Instrument Riff [BETA]", Category = "FX Spam", Initial = "I", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.SelfInstrRiffLabels[Mathf.Clamp(bridge.LocalSelfInstrRiffMode, 0, BotBridgeClient.SelfInstrRiffLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY INSTRUMENT RIFF", GetOptions = () => BotBridgeClient.SelfInstrRiffLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalSelfInstrRiffMode, 0, BotBridgeClient.SelfInstrRiffLabels.Length - 1), OnSelectIndex = idx => bridge.LocalSelfInstrRiffMode = idx } },
                new FeatureItem { Id = "vfx_bot_beatbox", Title = "Bots Hand-Tap Beatbox [BETA]", Category = "FX Spam", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HandTapBeatboxLabels[Mathf.Clamp(bridge.BotHandTapBeatboxMode, 0, BotBridgeClient.HandTapBeatboxLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "BOTS HAND-TAP BEATBOX", GetOptions = () => BotBridgeClient.HandTapBeatboxLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.BotHandTapBeatboxMode, 0, BotBridgeClient.HandTapBeatboxLabels.Length - 1), OnSelectIndex = idx => { bridge.BotHandTapBeatboxMode = idx; bridge.PushStateImmediate(); } } },
                new FeatureItem { Id = "vfx_me_beatbox", Title = "My Hand-Tap Beatbox [BETA]", Category = "FX Spam", Initial = "B", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BotBridgeClient.HandTapBeatboxLabels[Mathf.Clamp(bridge.LocalHandTapBeatboxMode, 0, BotBridgeClient.HandTapBeatboxLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MY HAND-TAP BEATBOX", GetOptions = () => BotBridgeClient.HandTapBeatboxLabels, GetSelectedIndex = () => Mathf.Clamp(bridge.LocalHandTapBeatboxMode, 0, BotBridgeClient.HandTapBeatboxLabels.Length - 1), OnSelectIndex = idx => bridge.LocalHandTapBeatboxMode = idx } },
                new FeatureItem { Id = "vfx_stilt_sparkle", Title = "Directional Stilt Tap Sparkles [BETA]", Category = "FX Spam", Initial = "S", IsToggle = true, IsOn = () => bridge.BotStiltTapSparkles || bridge.LocalStiltTapSparkles, StatusText = () => "Fan-out outward surface spark angles", OnPrimary = () => { bool next = !(bridge.BotStiltTapSparkles || bridge.LocalStiltTapSparkles); bridge.BotStiltTapSparkles = next; bridge.LocalStiltTapSparkles = next; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_vstump_fire", Title = "Virtual Stump Teleport VFX [BETA]", Category = "World FX", Initial = "V", IsToggle = false, ActionLabel = () => "Pulse", StatusText = () => "Portal burst at VStump teleporter", OnPrimary = () => bridge.TriggerVStumpTeleportVfx(false), CanFavorite = false },
                new FeatureItem { Id = "vfx_vstump_loop", Title = "Virtual Stump Teleport Loop [BETA]", Category = "World FX", Initial = "V", IsToggle = true, IsOn = () => bridge.LocalVStumpVfxLoop, StatusText = () => "Alternate enter/return portal VFX", OnPrimary = () => bridge.LocalVStumpVfxLoop = !bridge.LocalVStumpVfxLoop },
                new FeatureItem { Id = "vfx_kiosk_fire", Title = "Free Kiosk Claim Celebration [BETA]", Category = "World FX", Initial = "K", IsToggle = false, ActionLabel = () => "Burst", StatusText = () => "Native kiosk celebration VFX", OnPrimary = () => bridge.TriggerFreeKioskCelebration(), CanFavorite = false },
                new FeatureItem { Id = "vfx_kiosk_loop", Title = "Free Kiosk Celebration Loop [BETA]", Category = "World FX", Initial = "K", IsToggle = true, IsOn = () => bridge.LocalKioskVfxLoop, StatusText = () => "Repeat celebration burst safely", OnPrimary = () => bridge.LocalKioskVfxLoop = !bridge.LocalKioskVfxLoop },
                new FeatureItem { Id = "vfx_mat_cycler", Title = "Material Cycler Color Flash [BETA]", Category = "World FX", Initial = "M", IsToggle = true, IsOn = () => bridge.LocalMaterialCyclerFlash, StatusText = () => "Cycle scene prop materials with projectile color", OnPrimary = () => bridge.LocalMaterialCyclerFlash = !bridge.LocalMaterialCyclerFlash },
                new FeatureItem { Id = "vfx_ballista", Title = "Ballista Launch FX [BETA]", Category = "World FX", Initial = "L", IsToggle = false, ActionLabel = () => "Fire", StatusText = () => "Fire Canyons ballista animation & sound", OnPrimary = () => bridge.TriggerBallistaFire(), CanFavorite = false },
                new FeatureItem { Id = "vfx_barrel_cannon", Title = "Barrel Cannon Blast FX [BETA]", Category = "World FX", Initial = "C", IsToggle = false, ActionLabel = () => "Blast", StatusText = () => "Fire cannon blast FX for lobby", OnPrimary = () => bridge.TriggerBarrelCannonBlast(), CanFavorite = false },
                new FeatureItem { Id = "vfx_whackamole", Title = "Whack-A-Mole Arcade Trigger [BETA]", Category = "World FX", Initial = "W", IsToggle = false, ActionLabel = () => "Start", StatusText = () => "Trigger arcade sequence for lobby", OnPrimary = () => bridge.TriggerWhackAMoleStart(), CanFavorite = false },
                new FeatureItem { Id = "vfx_bot_noncosm", Title = "Bots Non-Cosmetic Hand Flash [BETA]", Category = "FX Spam", Initial = "H", IsToggle = true, IsOn = () => bridge.BotNonCosmHandFlash, StatusText = () => "Safe alternating L/R item flash", OnPrimary = () => { bridge.BotNonCosmHandFlash = !bridge.BotNonCosmHandFlash; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_me_noncosm", Title = "My Non-Cosmetic Hand Flash [BETA]", Category = "FX Spam", Initial = "H", IsToggle = true, IsOn = () => bridge.LocalNonCosmHandFlash, StatusText = () => "Safe alternating L/R item flash", OnPrimary = () => bridge.LocalNonCosmHandFlash = !bridge.LocalNonCosmHandFlash },
                new FeatureItem { Id = "vfx_guardian_fx", Title = "Guardian Slap / Slam Shockwave [BETA]", Category = "World FX", Initial = "G", IsToggle = false, ActionLabel = () => "Fire", StatusText = () => "Guarded: requires Guardian role", DropdownFactory = () => new DropdownSpec { Title = "GUARDIAN SHOCKWAVE", GetOptions = () => new[] { "Guardian Slam", "Guardian Slap" }, GetSelectedIndex = () => 0, OnSelectIndex = idx => bridge.TriggerGuardianShockwave(idx == 0) }, CanFavorite = false },
                new FeatureItem { Id = "vfx_soda_bubble", Title = "Lava Soda Bubble Burst [BETA]", Category = "World FX", Initial = "S", IsToggle = true, IsOn = () => bridge.LocalSodaBubbleLoop, StatusText = () => "Guarded: requires MasterClient", OnPrimary = () => bridge.LocalSodaBubbleLoop = !bridge.LocalSodaBubbleLoop },
                new FeatureItem { Id = "vfx_crystal_pulse", Title = "Cave Crystal & Idol Tap Pulse [BETA]", Category = "World FX", Initial = "T", IsToggle = true, IsOn = () => bridge.LocalCrystalPulseLoop, StatusText = () => "Pulse crystals, idols & bells", OnPrimary = () => bridge.LocalCrystalPulseLoop = !bridge.LocalCrystalPulseLoop },
                new FeatureItem { Id = "vfx_flag_cycle", Title = "Plantable Flag Color Cycle [BETA]", Category = "World FX", Initial = "F", IsToggle = true, IsOn = () => bridge.LocalFlagCycleLoop, StatusText = () => "Cycle lobby flag colors visibly", OnPrimary = () => bridge.LocalFlagCycleLoop = !bridge.LocalFlagCycleLoop },
                new FeatureItem { Id = "vfx_bot_impact", Title = "Bots Rainbow Impact Burst [BETA]", Category = "FX Spam", Initial = "R", IsToggle = true, IsOn = () => bridge.BotRainbowImpactBurst, StatusText = () => "Event 1 splat using custom projectile color", OnPrimary = () => { bridge.BotRainbowImpactBurst = !bridge.BotRainbowImpactBurst; bridge.PushStateImmediate(); } },
                new FeatureItem { Id = "vfx_me_impact", Title = "My Rainbow Impact Burst [BETA]", Category = "FX Spam", Initial = "R", IsToggle = true, IsOn = () => bridge.LocalRainbowImpactBurst, StatusText = () => "Event 1 splat using custom projectile color", OnPrimary = () => bridge.LocalRainbowImpactBurst = !bridge.LocalRainbowImpactBurst },

                // Approved Networked World & Rig Features (3,6,7,8,9,11,12,13,14,15,16) - SS Size Changer moved to Owner-Only below
                new FeatureItem
                {
                    Id = "vfx_player_snow_burst",
                    Title = "Player Snowball Burst [BETA]",
                    Category = "World FX",
                    Initial = "E",
                    IsToggle = false,
                    ActionLabel = () => "Burst",
                    StatusText = () => bridge.LocalPlayerEffectWaveLoop ? "Lobby wave loop ON (Event 6)" : "Official Event 6 burst on player rig",
                    OnPrimary = () => bridge.TriggerPlayerEffectOnTarget(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "PLAYER SNOWBALL BURST",
                        GetOptions = () => new[] { "Burst Selected Target", "Toggle Lobby Wave Loop", "Equip Snowball Burst Gun" },
                        GetSelectedIndex = () => bridge.LocalPlayerEffectWaveLoop ? 1 : (gun.ActiveMode == GunMode.PlayerEffectGun ? 2 : 0),
                        OnSelectIndex = idx =>
                        {
                            if (idx == 0) bridge.TriggerPlayerEffectOnTarget();
                            else if (idx == 1) bridge.LocalPlayerEffectWaveLoop = !bridge.LocalPlayerEffectWaveLoop;
                            else gun.ActiveMode = gun.ActiveMode == GunMode.PlayerEffectGun ? GunMode.Off : GunMode.PlayerEffectGun;
                        }
                    },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "vfx_bot_rope_orch",
                    Title = "Bot Rope Swing Orchestra [BETA]",
                    Category = "World FX",
                    Initial = "R",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 111 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Bots whip nearby Forest/Canyon ropes (Mode 111)",
                    OnPrimary = () => SetMode(111),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "vfx_local_rope_whip",
                    Title = "Local Rope Whip [BETA]",
                    Category = "World FX",
                    Initial = "W",
                    IsToggle = false,
                    ActionLabel = () => "Whip",
                    StatusText = () => bridge.LocalRopeOrchestraLoop ? "Auto-whipping nearby ropes (<=4.5m)" : "Swing ropes within 4.5m visibly",
                    OnPrimary = () => bridge.TriggerNearbyRopeWhip(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "LOCAL ROPE WHIP",
                        GetOptions = () => new[] { "Whip Now", "Toggle Auto-Whip Loop" },
                        GetSelectedIndex = () => bridge.LocalRopeOrchestraLoop ? 1 : 0,
                        OnSelectIndex = idx => { if (idx == 0) bridge.TriggerNearbyRopeWhip(); else bridge.LocalRopeOrchestraLoop = !bridge.LocalRopeOrchestraLoop; }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_rope_boost",
                    Title = "Rope Super-Swing Boost [BETA]",
                    Category = "World FX",
                    Initial = "B",
                    IsToggle = true,
                    IsOn = () => bridge.LocalRopeSuperBoost,
                    StatusText = () => "Boost momentum when swinging on ropes",
                    OnPrimary = () => bridge.LocalRopeSuperBoost = !bridge.LocalRopeSuperBoost,
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "vfx_giant_snowballs",
                    Title = "Giant Growing Snowballs [BETA]",
                    Category = "World FX",
                    Initial = "G",
                    IsToggle = true,
                    IsOn = () => bridge.LocalGiantSnowballs,
                    StatusText = () => "Auto-grow held snowballs to max boulder size",
                    OnPrimary = () => { bridge.LocalGiantSnowballs = !bridge.LocalGiantSnowballs; if (bridge.LocalGiantSnowballs) bridge.TriggerMaxGrowingSnowball(); },
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "vfx_highfive_greeters",
                    Title = "High-Five / Fist-Bump Greeters",
                    Category = "World FX",
                    Initial = "H",
                    IsToggle = true,
                    IsOn = () => bridge.Mode == 110 && !bridge.CopyMovement && !bridge.FreezeBots,
                    StatusText = () => "Bots greet players for real fireworks (Mode 110)",
                    OnPrimary = () => SetMode(110),
                    CanFavorite = true
                },
                new FeatureItem
                {
                    Id = "vfx_subcosm_cycle",
                    Title = "Synced Sub-Cosmetic Cycle [BETA]",
                    Category = "World FX",
                    Initial = "C",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => (bridge.LocalSubCosmeticCycleLoop || bridge.BotSubCosmeticCycle) ? "Cycling collectible cosmetic stages" : "Cycle multi-stage cosmetics in unison",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "SUB-COSMETIC CYCLE",
                        GetOptions = () => new[] { "Off", "Local Loop", "Bots Loop", "Both + Trigger Now" },
                        GetSelectedIndex = () => (bridge.LocalSubCosmeticCycleLoop && bridge.BotSubCosmeticCycle) ? 3 : (bridge.BotSubCosmeticCycle ? 2 : (bridge.LocalSubCosmeticCycleLoop ? 1 : 0)),
                        OnSelectIndex = idx =>
                        {
                            bridge.LocalSubCosmeticCycleLoop = idx == 1 || idx == 3;
                            bridge.BotSubCosmeticCycle = idx == 2 || idx == 3;
                            if (idx == 1 || idx == 3) bridge.TriggerLocalSubCosmeticCycle();
                            bridge.PushStateImmediate();
                        }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_map_effects",
                    Title = "Map World Effects (Event 14) [BETA]",
                    Category = "World FX",
                    Initial = "M",
                    IsToggle = false,
                    ActionLabel = () => "Fire",
                    StatusText = () => bridge.LocalMapEffectsLoop ? $"Loop ON ({bridge.GetDiscoveredMapEffectCount()} found)" : $"{bridge.GetDiscoveredMapEffectCount()} RoomSystem effect(s) in map",
                    OnPrimary = () => bridge.TriggerDiscoveredMapEffect(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "MAP WORLD EFFECTS (EVENT 14)",
                        GetOptions = () => new[] { "Trigger Next Effect", "Toggle Auto-Loop" },
                        GetSelectedIndex = () => bridge.LocalMapEffectsLoop ? 1 : 0,
                        OnSelectIndex = idx => { if (idx == 0) bridge.TriggerDiscoveredMapEffect(); else bridge.LocalMapEffectsLoop = !bridge.LocalMapEffectsLoop; }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_balloon_pop",
                    Title = "Remote Balloon Popper [BETA]",
                    Category = "World FX",
                    Initial = "P",
                    IsToggle = false,
                    ActionLabel = () => "Pop",
                    StatusText = () => bridge.LocalBalloonPopLoop ? "Auto-popping nearby balloons" : "Pop held balloons remotely",
                    OnPrimary = () => bridge.TriggerPopNearbyBalloons(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "REMOTE BALLOON POPPER",
                        GetOptions = () => new[] { "Pop Nearby Balloons", "Toggle Auto-Pop Loop", "Equip Balloon Pop Gun" },
                        GetSelectedIndex = () => bridge.LocalBalloonPopLoop ? 1 : (gun.ActiveMode == GunMode.BalloonPopGun ? 2 : 0),
                        OnSelectIndex = idx =>
                        {
                            if (idx == 0) bridge.TriggerPopNearbyBalloons();
                            else if (idx == 1) bridge.LocalBalloonPopLoop = !bridge.LocalBalloonPopLoop;
                            else gun.ActiveMode = gun.ActiveMode == GunMode.BalloonPopGun ? GunMode.Off : GunMode.BalloonPopGun;
                        }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_rc_bumper",
                    Title = "RC Vehicle / Hoverboard Bumper [BETA]",
                    Category = "World FX",
                    Initial = "V",
                    IsToggle = false,
                    ActionLabel = () => "Bump",
                    StatusText = () => bridge.LocalRcBumperLoop ? "Auto-bumping RC hoverboards" : "Bump active RC hoverboards",
                    OnPrimary = () => bridge.TriggerBumpRcVehicles(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "RC VEHICLE BUMPER",
                        GetOptions = () => new[] { "Bump Now", "Toggle Auto-Bump Loop" },
                        GetSelectedIndex = () => bridge.LocalRcBumperLoop ? 1 : 0,
                        OnSelectIndex = idx => { if (idx == 0) bridge.TriggerBumpRcVehicles(); else bridge.LocalRcBumperLoop = !bridge.LocalRcBumperLoop; }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_ghost_doors",
                    Title = "Ghost Lab Doors Control [BETA]",
                    Category = "World FX",
                    Initial = "D",
                    IsToggle = false,
                    ActionLabel = () => "Toggle",
                    StatusText = () => bridge.LocalGhostLabDoorsLoop ? "Spooky door loop ON" : "Open/close Ghost Lab doors",
                    OnPrimary = () => bridge.TriggerGhostLabEntranceDoors(),
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "GHOST LAB DOORS",
                        GetOptions = () => new[] { "Toggle Entrance Doors", "Toggle Chamber Door", "Toggle Spooky Loop" },
                        GetSelectedIndex = () => bridge.LocalGhostLabDoorsLoop ? 2 : 0,
                        OnSelectIndex = idx =>
                        {
                            if (idx == 0) bridge.TriggerGhostLabEntranceDoors();
                            else if (idx == 1) bridge.TriggerGhostLabChamberDoors();
                            else bridge.LocalGhostLabDoorsLoop = !bridge.LocalGhostLabDoorsLoop;
                        }
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "vfx_blocks_painter",
                    Title = "Monke Blocks Live Painter [BETA]",
                    Category = "World FX",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => BotBridgeClient.BlocksPaintModeLabels[Mathf.Clamp(bridge.LocalBlocksPaintMode, 0, BotBridgeClient.BlocksPaintModeLabels.Length - 1)],
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "MONKE BLOCKS LIVE PAINTER",
                        GetOptions = () => BotBridgeClient.BlocksPaintModeLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.LocalBlocksPaintMode, 0, BotBridgeClient.BlocksPaintModeLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.LocalBlocksPaintMode = Mathf.Clamp(idx, 0, BotBridgeClient.BlocksPaintModeLabels.Length - 1); if (bridge.LocalBlocksPaintMode > 0) bridge.TriggerBlocksPaintBurst(); }
                    },
                    CanFavorite = false
                },

                // Emote Choreography
                new FeatureItem { Id = "beta_emote_wave", Title = "Emote Wave Delay (0.18s)", Category = "Emotes", Initial = "W", IsToggle = true, IsOn = () => bridge.BetaEmoteWaveDelay, StatusText = () => "Stagger emote timing by slot index", OnPrimary = () => { bridge.BetaEmoteWaveDelay = !bridge.BetaEmoteWaveDelay; }, CanFavorite = true },
                new FeatureItem { Id = "beta_emote_mirror", Title = "Mirror Backup Dancers", Category = "Emotes", Initial = "M", IsToggle = true, IsOn = () => bridge.BetaMirrorDancers, StatusText = () => "Odd-slot bots mirror L/R emote arms", OnPrimary = () => { bridge.BetaMirrorDancers = !bridge.BetaMirrorDancers; }, CanFavorite = true },

                // Access Status
                new FeatureItem { Id = "beta_access_status", Title = "Beta Access Status", Category = "Access", Initial = "S", IsToggle = false, ActionLabel = () => "Sync", StatusText = () => $"Authorized ({BananaConsole.BetaUserIds.Count} IDs allowed)", OnPrimary = () => console?.RefreshServerDataNow(), CanFavorite = false }
            };

            if (BananaConsole.IsLocalOwnerAdmin || BananaConsole.IsLocalSuperAdmin)
            {
                items.Add(new FeatureItem
                {
                    Id = "beta_grant_target",
                    Title = "Grant Beta -> Selected Target",
                    Category = "Access",
                    Initial = "+",
                    IsToggle = false,
                    ActionLabel = () => "Grant",
                    StatusText = () => bridge.TargetActor > 0 ? $"Target: {bridge.TargetLabel}" : "Select a player target first",
                    OnPrimary = () =>
                    {
                        var p = PhotonNetwork.CurrentRoom?.GetPlayer(bridge.TargetActor);
                        if (p != null && !string.IsNullOrEmpty(p.UserId)) console?.ManageBetaUserId(p.UserId, true);
                        else console?.ShowToast("Select a player with a valid UserId first.");
                    },
                    CanFavorite = false
                });
                items.Add(new FeatureItem
                {
                    Id = "beta_revoke_target",
                    Title = "Revoke Beta -> Selected Target",
                    Category = "Access",
                    Initial = "-",
                    IsToggle = false,
                    ActionLabel = () => "Revoke",
                    StatusText = () => bridge.TargetActor > 0 ? $"Target: {bridge.TargetLabel}" : "Select a player target first",
                    OnPrimary = () =>
                    {
                        var p = PhotonNetwork.CurrentRoom?.GetPlayer(bridge.TargetActor);
                        if (p != null && !string.IsNullOrEmpty(p.UserId)) console?.ManageBetaUserId(p.UserId, false);
                        else console?.ShowToast("Select a player with a valid UserId first.");
                    },
                    CanFavorite = false
                });
                items.Add(new FeatureItem
                {
                    Id = "beta_add_id_type",
                    Title = "Add Beta PlayFab ID (Type)",
                    Category = "Access",
                    Initial = "K",
                    IsToggle = false,
                    ActionLabel = () => "Type",
                    StatusText = () => $"{BananaConsole.BetaUserIds.Count} IDs in allowlist",
                    OnPrimary = () => OpenKeyboard(new KeyboardSpec
                    {
                        Title = "Grant beta access (PlayFab ID)",
                        SubmitLabel = "Grant",
                        Placeholder = "Enter PlayFab ID...",
                        MaxLength = 32,
                        OnSubmit = t => { if (!string.IsNullOrWhiteSpace(t)) console?.ManageBetaUserId(t, true); }
                    }, ""),
                    CanFavorite = false
                });
            }

            if (BananaConsole.IsLocalOwnerAdmin)
            {
                items.Add(new FeatureItem
                {
                    Id = "vfx_me_native_size",
                    Title = "My Native Size [OWNER]",
                    Category = "World FX",
                    Initial = "S",
                    IsToggle = false,
                    ActionLabel = () => $"{bridge.LocalNativeSize:0.00}x",
                    StatusText = () => "Owner-Only: 0.10x-10x | Virtual Stump & menu sync (zero RPC)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "MY NATIVE SIZE [OWNER]",
                        GetOptions = () => bridge.GetNativeSizeLabels(),
                        GetSelectedIndex = () =>
                        {
                            var vals = bridge.GetNativeSizeValues();
                            int best = 0; float bd = float.MaxValue;
                            for (int i = 0; i < vals.Length; i++) { float d = Mathf.Abs(vals[i] - bridge.LocalNativeSize); if (d < bd) { bd = d; best = i; } }
                            return best;
                        },
                        OnSelectIndex = idx =>
                        {
                            var vals = bridge.GetNativeSizeValues();
                            if (idx >= 0 && idx < vals.Length) bridge.SetLocalNativeSize(vals[idx]);
                        }
                    },
                    CanFavorite = true
                });
                items.Add(new FeatureItem
                {
                    Id = "vfx_size_controls",
                    Title = "Size Changer Controls (Trig/Grip/A) [OWNER]",
                    Category = "World FX",
                    Initial = "C",
                    IsToggle = true,
                    IsOn = () => bridge.LocalSizeChangerControls,
                    StatusText = () => bridge.SizeChangerAlsoScaleBots ? "R Trigger: Grow | R Grip: Shrink | A: Reset (Self+Bots)" : "R Trigger: Grow | R Grip: Shrink | A: Reset (Self)",
                    OnPrimary = () => { bridge.LocalSizeChangerControls = !bridge.LocalSizeChangerControls; },
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "SIZE CHANGER CONTROLS [OWNER]",
                        GetOptions = () => new[] { "Self Only", "Self + Bots Together", "Reset Size To 1.0x" },
                        GetSelectedIndex = () => bridge.SizeChangerAlsoScaleBots ? 1 : 0,
                        OnSelectIndex = idx =>
                        {
                            if (idx == 0) { bridge.SizeChangerAlsoScaleBots = false; bridge.LocalSizeChangerControls = true; }
                            else if (idx == 1) { bridge.SizeChangerAlsoScaleBots = true; bridge.LocalSizeChangerControls = true; }
                            else { bridge.SetLocalNativeSize(1.0f); bridge.SetBotNativeSize(1.0f); }
                        }
                    },
                    CanFavorite = true
                });
                items.Add(new FeatureItem
                {
                    Id = "vfx_bot_native_size",
                    Title = "Bots Native Size [OWNER]",
                    Category = "World FX",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => $"{bridge.BotNativeSize:0.00}x",
                    StatusText = () => "Owner-Only: 0.10x-10x | Virtual Stump & menu sync (zero RPC)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BOTS NATIVE SIZE [OWNER]",
                        GetOptions = () => bridge.GetNativeSizeLabels(),
                        GetSelectedIndex = () =>
                        {
                            var vals = bridge.GetNativeSizeValues();
                            int best = 0; float bd = float.MaxValue;
                            for (int i = 0; i < vals.Length; i++) { float d = Mathf.Abs(vals[i] - bridge.BotNativeSize); if (d < bd) { bd = d; best = i; } }
                            return best;
                        },
                        OnSelectIndex = idx =>
                        {
                            var vals = bridge.GetNativeSizeValues();
                            if (idx >= 0 && idx < vals.Length) bridge.SetBotNativeSize(vals[idx]);
                        }
                    },
                    CanFavorite = true
                });
                items.Add(new FeatureItem
                {
                    Id = "vfx_bot_scale_pulse",
                    Title = "Bot Scale Pulse [OWNER]",
                    Category = "World FX",
                    Initial = "P",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => BotBridgeClient.ScalePulseModeLabels[Mathf.Clamp(bridge.BotScalePulseMode, 0, BotBridgeClient.ScalePulseModeLabels.Length - 1)],
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BOT SCALE PULSE MODE [OWNER]",
                        GetOptions = () => BotBridgeClient.ScalePulseModeLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BotScalePulseMode, 0, BotBridgeClient.ScalePulseModeLabels.Length - 1),
                        OnSelectIndex = idx => { bridge.BotScalePulseMode = Mathf.Clamp(idx, 0, BotBridgeClient.ScalePulseModeLabels.Length - 1); bridge.PushStateImmediate(); }
                    },
                    CanFavorite = true
                });
                items.Add(new FeatureItem
                {
                    Id = "vfx_me_blocks_size",
                    Title = "My Monke Blocks Size [OWNER]",
                    Category = "World FX",
                    Initial = "M",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => BotBridgeClient.BlocksSizeModeLabels[Mathf.Clamp(bridge.LocalBlocksSizeMode, 0, BotBridgeClient.BlocksSizeModeLabels.Length - 1)] + " (sizeLayerMask)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "MY MONKE BLOCKS SIZE [OWNER]",
                        GetOptions = () => BotBridgeClient.BlocksSizeModeLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.LocalBlocksSizeMode, 0, BotBridgeClient.BlocksSizeModeLabels.Length - 1),
                        OnSelectIndex = idx => bridge.SetLocalBlocksSizeMode(idx)
                    },
                    CanFavorite = true
                });
                items.Add(new FeatureItem
                {
                    Id = "vfx_bot_blocks_size",
                    Title = "Bots Monke Blocks Size [OWNER]",
                    Category = "World FX",
                    Initial = "B",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => BotBridgeClient.BlocksSizeModeLabels[Mathf.Clamp(bridge.BotBlocksSizeMode, 0, BotBridgeClient.BlocksSizeModeLabels.Length - 1)] + " (sizeLayerMask)",
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BOTS MONKE BLOCKS SIZE [OWNER]",
                        GetOptions = () => BotBridgeClient.BlocksSizeModeLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BotBlocksSizeMode, 0, BotBridgeClient.BlocksSizeModeLabels.Length - 1),
                        OnSelectIndex = idx => bridge.SetBotBlocksSizeMode(idx)
                    },
                    CanFavorite = true
                });
            }
            AddWorldStageBetaItems(items);
            return items;
        }

        private List<FeatureItem> BuildAdminItems()
        {
            if (console == null || !BananaConsole.IsLocalAdmin) return new List<FeatureItem>();
            bool isOwn = BananaConsole.IsLocalOwnerAdmin;
            bool isSa = BananaConsole.IsLocalSuperAdmin;
            string roleBadge = isOwn ? "OWNER / SUPER ADMIN" : (isSa ? "SUPER ADMIN" : "ADMIN");
            int[] timeOpts = { 0, 1, 2, 3, 4, 5, 6, 7 };
            string[] timeLabels = { "Midnight (0)", "Dawn (1)", "Morning (2)", "Midday (3)", "Afternoon (4)", "Sunset (5)", "Dusk (6)", "Night (7)" };
            float[] scaleVals = { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f, 2.5f, 3.0f };
            string[] scaleLabels = { "0.5x", "0.75x", "1.0x (Normal)", "1.25x", "1.5x", "2.0x", "2.5x", "3.0x" };
            DropdownSpec gunModelDropdown = new DropdownSpec
            {
                Title = "Admin gun model",
                GetOptions = () => YellowGunLib.AdminGunModelLabels,
                GetSelectedIndex = () => Mathf.Clamp(gun.AdminGunModelIndex, 0, YellowGunLib.AdminGunBundleNames.Length - 1),
                OnSelectIndex = idx =>
                {
                    gun.AdminGunModelIndex = Mathf.Clamp(idx, 0, YellowGunLib.AdminGunBundleNames.Length - 1);
                    console.EnsureGunModelLoaded(gun.GetActiveAdminGunBundleName(), null);
                    SaveAllConfig();
                }
            };

            var items = new List<FeatureItem>
            {
                // Guns (Unmodified GitHub-repository AssetBundle guns - zero GunLib beam/pointer, shoots straight from hand front)
                new FeatureItem { Id = "adm_gun_shoot", Title = "Admin Repo Gun", Category = "Guns", Initial = "G", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminShoot, StatusText = () => $"{gun.GetActiveAdminGunLabel()} | {MenuConfig.AdminGunHitActionLabels[Mathf.Clamp(config.AdminGunHitAction, 0, MenuConfig.AdminGunHitActionLabels.Length - 1)]}", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminShoot ? GunMode.Off : GunMode.AdminShoot, DropdownFactory = () => gunModelDropdown, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_hit_action", Title = "Admin 3D Gun Hit Action", Category = "Guns", Initial = "H", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => $"{MenuConfig.AdminGunHitActionLabels[Mathf.Clamp(config.AdminGunHitAction, 0, MenuConfig.AdminGunHitActionLabels.Length - 1)]} (menu users only)", DropdownFactory = () => new DropdownSpec { Title = "ADMIN 3D GUN HIT ACTION (MENU USERS)", GetOptions = () => MenuConfig.AdminGunHitActionLabels, GetSelectedIndex = () => Mathf.Clamp(config.AdminGunHitAction, 0, MenuConfig.AdminGunHitActionLabels.Length - 1), OnSelectIndex = idx => { config.AdminGunHitAction = Mathf.Clamp(idx, 0, MenuConfig.AdminGunHitActionLabels.Length - 1); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_model", Title = "Admin Gun Model", Category = "Guns", Initial = "M", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => gun.GetActiveAdminGunLabel(), DropdownFactory = () => gunModelDropdown, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_bolt", Title = "Lightning Strike Gun", Category = "Guns", Initial = "L", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminLightning, StatusText = () => "3D bolt + flash (menu users only)", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminLightning ? GunMode.Off : GunMode.AdminLightning, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_fling", Title = "Fling Menu User Gun", Category = "Guns", Initial = "F", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminFling, StatusText = () => "Launches hit menu user upward", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminFling ? GunMode.Off : GunMode.AdminFling, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_bring", Title = "Bring Menu User Gun", Category = "Guns", Initial = "B", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminBring, StatusText = () => "Brings hit menu user to you", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminBring ? GunMode.Off : GunMode.AdminBring, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_tpall", Title = "TP All Menu Users Gun", Category = "Guns", Initial = "T", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminTeleportAll, StatusText = () => "Teleports other menu users to aim", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminTeleportAll ? GunMode.Off : GunMode.AdminTeleportAll, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_vib", Title = "Vibrate Menu User Gun", Category = "Guns", Initial = "V", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminVibrate, StatusText = () => "Rumbles target controllers", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminVibrate ? GunMode.Off : GunMode.AdminVibrate, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_notif", Title = "Notify Menu User Gun", Category = "Guns", Initial = "N", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminNotify, StatusText = () => console.AdminNotifyText, OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminNotify ? GunMode.Off : GunMode.AdminNotify, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_kick", Title = "Lightning Kick User Gun", Category = "Guns", Initial = "K", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminKick, StatusText = () => "Menu users only (SA immune)", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminKick ? GunMode.Off : GunMode.AdminKick, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_close", Title = "Close Menu User Game Gun", Category = "Guns", Initial = "Q", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminCloseGame, StatusText = () => "Menu users only (SA immune)", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminCloseGame ? GunMode.Off : GunMode.AdminCloseGame, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_pistol_kick", Title = "Admin Pistol (Kick)", Category = "Guns", Initial = "P", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminPistolKick, StatusText = () => "console.main1 Pistol gunfire -> sil-kick", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminPistolKick ? GunMode.Off : GunMode.AdminPistolKick, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_pistol_close", Title = "Admin Pistol (Close Game)", Category = "Guns", Initial = "P", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminPistolCloseGame, StatusText = () => "console.main1 Pistol gunfire -> sil-close", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminPistolCloseGame ? GunMode.Off : GunMode.AdminPistolCloseGame, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_jail", Title = "Jail Cell Gun", Category = "Guns", Initial = "J", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminJailGun, StatusText = () => "Spawns jailcell around target", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminJailGun ? GunMode.Off : GunMode.AdminJailGun, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_lock", Title = "Lock Menu User Gun", Category = "Guns", Initial = "X", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminLockMenu, StatusText = () => "Locks abusing user's menu", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminLockMenu ? GunMode.Off : GunMode.AdminLockMenu, CanFavorite = false },
                new FeatureItem { Id = "adm_gun_portal", Title = "Portal Gun (Blue/Orange)", Category = "Guns", Initial = "O", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminPortalGun, StatusText = () => "Linked teleport portals", OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminPortalGun ? GunMode.Off : GunMode.AdminPortalGun, CanFavorite = false },
                new FeatureItem { Id = "adm_portal_clear", Title = "Clear Linked Portals", Category = "Guns", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", OnPrimary = () => console.ClearAdminPortals(), CanFavorite = false },
                new FeatureItem { Id = "adm_gun_props", Title = "Prop Spawner Gun", Category = "Guns", Initial = "P", IsToggle = true, IsOn = () => gun.ActiveMode == GunMode.AdminPropSpawner, StatusText = () => BananaConsole.AdminPropLabels[Mathf.Clamp(console.SelectedAdminPropIndex, 0, BananaConsole.AdminPropLabels.Length - 1)], OnPrimary = () => gun.ActiveMode = gun.ActiveMode == GunMode.AdminPropSpawner ? GunMode.Off : GunMode.AdminPropSpawner, DropdownFactory = () => new DropdownSpec { Title = "ADMIN PROP PALETTE", GetOptions = () => BananaConsole.AdminPropLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedAdminPropIndex, 0, BananaConsole.AdminPropLabels.Length - 1), OnSelectIndex = idx => { console.SelectedAdminPropIndex = Mathf.Clamp(idx, 0, BananaConsole.AdminPropLabels.Length - 1); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_props_undo", Title = "Undo Last Spawned Prop", Category = "Guns", Initial = "Z", IsToggle = false, ActionLabel = () => "Undo", OnPrimary = () => console.UndoLastAdminProp(), CanFavorite = false },

                // Admin Hand Items utilities (individual toggleable module for EVERY asset generated below!)
                new FeatureItem { Id = "adm_item_hand", Title = "Admin Item Hand (L / R)", Category = "Items", Initial = "H", IsToggle = true, IsOn = () => console.AdminItemLeftHand, StatusText = () => console.AdminItemLeftHand ? "Admin Left Hand (not bots)" : "Admin Right Hand (not bots)", OnPrimary = () => { console.AdminItemLeftHand = !console.AdminItemLeftHand; if (console.EquippedAdminItemIndex > 0) console.EquipAdminHandItem(console.EquippedAdminItemIndex, console.AdminItemLeftHand); SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_item_clear", Title = "Unequip Admin Item", Category = "Items", Initial = "X", IsToggle = false, ActionLabel = () => "Drop", StatusText = () => "Removes item from admin hand", OnPrimary = () => { console.EquipAdminHandItem(0, console.AdminItemLeftHand); SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_video_ctrl_open", Title = "Open Video Screen Controls", Category = "Items", Initial = "V", IsToggle = false, ActionLabel = () => "Open", StatusText = () => console.HasActiveVideoSession ? console.ActiveVideoStatus : "Desktop Edge controller popup", OnPrimary = () => OpenVideoControlPanel(), CanFavorite = false },
                new FeatureItem { Id = "adm_video_url_screen", Title = "Spawn Custom URL Video Screen", Category = "Items", Initial = "U", IsToggle = false, ActionLabel = () => "URL", StatusText = () => "Desktop Edge popup & live stream to game", OnPrimary = () => OpenVideoUrlPrompt("", "Cinema Screen", equipHeldItem: false), CanFavorite = false },
                new FeatureItem { Id = "adm_swing_kick", Title = "Weapon Swing (Kick)", Category = "Items", Initial = "K", IsToggle = true, IsOn = () => console.AdminWeaponSwingKick, StatusText = () => "Swing melee weapon -> sil-kick (menu users)", OnPrimary = () => { console.AdminWeaponSwingKick = !console.AdminWeaponSwingKick; if (console.AdminWeaponSwingKick) { console.AdminWeaponSwingCloseGame = false; console.AdminMeleeHitAction = 1; config.AdminMeleeHitAction = 1; } SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_swing_close", Title = "Weapon Swing (Close Game)", Category = "Items", Initial = "Q", IsToggle = true, IsOn = () => console.AdminWeaponSwingCloseGame, StatusText = () => "Swing melee weapon -> sil-close (menu users)", OnPrimary = () => { console.AdminWeaponSwingCloseGame = !console.AdminWeaponSwingCloseGame; if (console.AdminWeaponSwingCloseGame) { console.AdminWeaponSwingKick = false; console.AdminMeleeHitAction = 2; config.AdminMeleeHitAction = 2; } SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_melee_action", Title = "Melee Hit Action", Category = "Items", Initial = "A", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => $"{MenuConfig.AdminMeleeHitActionLabels[Mathf.Clamp(config.AdminMeleeHitAction, 0, MenuConfig.AdminMeleeHitActionLabels.Length - 1)]} (menu users only)", DropdownFactory = () => new DropdownSpec { Title = "MELEE HIT ACTION (MENU USERS)", GetOptions = () => MenuConfig.AdminMeleeHitActionLabels, GetSelectedIndex = () => Mathf.Clamp(config.AdminMeleeHitAction, 0, MenuConfig.AdminMeleeHitActionLabels.Length - 1), OnSelectIndex = idx => { config.AdminMeleeHitAction = Mathf.Clamp(idx, 0, MenuConfig.AdminMeleeHitActionLabels.Length - 1); console.AdminMeleeHitAction = config.AdminMeleeHitAction; console.AdminWeaponSwingKick = config.AdminMeleeHitAction == 1; console.AdminWeaponSwingCloseGame = config.AdminMeleeHitAction == 2; SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_flash_trail", Title = "Flash Trail Variant", Category = "Items", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.FlashTrailNames[Mathf.Clamp(console.SelectedFlashTrailIndex, 0, BananaConsole.FlashTrailNames.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "FLASH EFFECTS TRAIL (5-ANCHOR)", GetOptions = () => BananaConsole.FlashTrailNames, GetSelectedIndex = () => Mathf.Clamp(console.SelectedFlashTrailIndex, 0, BananaConsole.FlashTrailNames.Length - 1), OnSelectIndex = idx => { console.SelectedFlashTrailIndex = Mathf.Clamp(idx, 0, BananaConsole.FlashTrailNames.Length - 1); int fIdx = Array.FindIndex(BananaConsole.AdminItemBundleNames, s => string.Equals(s, "flasheffects", StringComparison.OrdinalIgnoreCase)); if (fIdx >= 0) { console.EquipAdminHandItem(fIdx, console.AdminItemLeftHand); SaveAllConfig(); } } }, CanFavorite = false },
                new FeatureItem { Id = "adm_cosmetx", Title = "Admin All Cosmetics", Category = "Items", Initial = "C", IsToggle = true, IsOn = () => AdminCosmetx.Enabled, StatusText = () => "Unlocks all + synced to menu users", OnPrimary = () => { AdminCosmetx.SetEnabled(!AdminCosmetx.Enabled, console); config.AdminCosmetxEnabled = AdminCosmetx.Enabled; SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_cosmetx_sync", Title = "Re-Sync Admin Cosmetics", Category = "Items", Initial = "S", IsToggle = false, ActionLabel = () => "Sync", StatusText = () => "Re-unlock & broadcast loadout", OnPrimary = () => { if (AdminCosmetx.Enabled) { AdminCosmetx.StartUnlockAllCosmetics(console); } else { AdminCosmetx.SetEnabled(true, console); config.AdminCosmetxEnabled = true; SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_noli_star", Title = "Noli Star (Exploding Throwable)", Category = "Items", Initial = "N", IsToggle = true, IsOn = () => console.NoliStarEnabled, StatusText = () => $"{BananaConsole.NoliStarPlacementLabels[Mathf.Clamp(console.NoliStarPlacementMode, 0, BananaConsole.NoliStarPlacementLabels.Length - 1)]}{(console.NoliStarSilent ? " (Silent)" : "")} | Grip+Trig / G to throw", OnPrimary = () => console.ToggleNoliStar(), CanFavorite = false },
                new FeatureItem { Id = "adm_noli_place", Title = "Noli Star Placement", Category = "Items", Initial = "P", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.NoliStarPlacementLabels[Mathf.Clamp(console.NoliStarPlacementMode, 0, BananaConsole.NoliStarPlacementLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "NOLI STAR PLACEMENT", GetOptions = () => BananaConsole.NoliStarPlacementLabels, GetSelectedIndex = () => Mathf.Clamp(console.NoliStarPlacementMode, 0, BananaConsole.NoliStarPlacementLabels.Length - 1), OnSelectIndex = idx => console.NoliStarPlacementMode = Mathf.Clamp(idx, 0, BananaConsole.NoliStarPlacementLabels.Length - 1) }, CanFavorite = false },
                new FeatureItem { Id = "adm_noli_silent", Title = "Noli Star Silent Mode", Category = "Items", Initial = "S", IsToggle = true, IsOn = () => console.NoliStarSilent, StatusText = () => "Hides Noli soundtrack & throw SFX", OnPrimary = () => console.SetNoliStarSilent(!console.NoliStarSilent), CanFavorite = false },
                new FeatureItem { Id = "adm_item_minitravis", Title = "Mini Travis (Right Hand)", Category = "Items", Initial = "T", IsToggle = true, IsOn = () => console.EquippedAdminItemIndex > 0 && console.EquippedAdminItemIndex < BananaConsole.AdminItemBundleNames.Length && string.Equals(BananaConsole.AdminItemBundleNames[console.EquippedAdminItemIndex], "minitravis:travisscott", StringComparison.OrdinalIgnoreCase), StatusText = () => "Right-hand placement + live audio", OnPrimary = () => { int idx = Array.FindIndex(BananaConsole.AdminItemBundleNames, s => string.Equals(s, "minitravis:travisscott", StringComparison.OrdinalIgnoreCase)); if (idx >= 0) { if (console.EquippedAdminItemIndex == idx) console.EquipAdminHandItem(0, console.AdminItemLeftHand); else console.EquipAdminHandItem(idx, false); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_item_basketball", Title = "Basketball (Dunk Kick)", Category = "Items", Initial = "B", IsToggle = true, IsOn = () => console.EquippedAdminItemIndex > 0 && console.EquippedAdminItemIndex < BananaConsole.AdminItemBundleNames.Length && string.Equals(BananaConsole.AdminItemBundleNames[console.EquippedAdminItemIndex], "basketball", StringComparison.OrdinalIgnoreCase), StatusText = () => "Dunk within 0.35m kicks console users", OnPrimary = () => { int idx = Array.FindIndex(BananaConsole.AdminItemBundleNames, s => string.Equals(s, "basketball", StringComparison.OrdinalIgnoreCase)); if (idx >= 0) { if (console.EquippedAdminItemIndex == idx) console.EquipAdminHandItem(0, console.AdminItemLeftHand); else console.EquipAdminHandItem(idx, false); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_bait_world", Title = "Bait Menu (World Prop)", Category = "Items", Initial = "M", IsToggle = true, IsOn = () => console.BaitMenuWorldActive, StatusText = () => "Spawns world Mod Menu prop", OnPrimary = () => console.ToggleBaitMenuWorld(), CanFavorite = false },

                // Users (YellowBotMenu users only)
                new FeatureItem { Id = "adm_find", Title = "Find Menu Users (Beacon)", Category = "Users", Initial = "S", IsToggle = false, ActionLabel = () => "Scan", StatusText = () => $"{BananaConsole.MenuUsers.Count} detected in room", OnPrimary = () => console.FindMenuUsersNow(), CanFavorite = false },
                new FeatureItem { Id = "adm_tracers", Title = "Menu User Tracers", Category = "Users", Initial = "T", IsToggle = true, IsOn = () => console.MenuUserTracers, StatusText = () => "Lines to other menu users", OnPrimary = () => { console.MenuUserTracers = !console.MenuUserTracers; SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_tags", Title = "Menu User Nametags", Category = "Users", Initial = "N", IsToggle = true, IsOn = () => console.MenuUserNametags, StatusText = () => "Shows [MENU]/[AD]/[SA]", OnPrimary = () => { console.MenuUserNametags = !console.MenuUserNametags; SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_bringall", Title = "Bring All Menu Users", Category = "Users", Initial = "B", IsToggle = false, ActionLabel = () => "Bring", StatusText = () => "Teleports to your position", OnPrimary = () => { if (GorillaTagger.Instance?.headCollider != null) BananaConsole.ExecuteCommand("tpnv", Photon.Realtime.ReceiverGroup.Others, GorillaTagger.Instance.headCollider.transform.position + Vector3.up * 1.4f); }, CanFavorite = false },
                new FeatureItem { Id = "adm_orbitall", Title = "Orbit All Menu Users", Category = "Users", Initial = "O", IsToggle = true, IsOn = () => console.OrbitAllMenuUsers, OnPrimary = () => console.OrbitAllMenuUsers = !console.OrbitAllMenuUsers, CanFavorite = false },
                new FeatureItem { Id = "adm_flyall", Title = "Fly All Menu Users", Category = "Users", Initial = "F", IsToggle = true, IsOn = () => console.FlyAllMenuUsers, OnPrimary = () => console.FlyAllMenuUsers = !console.FlyAllMenuUsers, CanFavorite = false },
                new FeatureItem { Id = "adm_notif_edit", Title = "Set Announcement Text", Category = "Users", Initial = "E", IsToggle = false, ActionLabel = () => "Type", StatusText = () => console.AdminNotifyText, OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Announcement text", SubmitLabel = "Set", Placeholder = "Enter announcement text", MaxLength = 200, OnSubmit = t => { if (!string.IsNullOrWhiteSpace(t)) { console.AdminNotifyText = t; SaveAllConfig(); } } }, console.AdminNotifyText), CanFavorite = false },
                new FeatureItem { Id = "adm_announce_lobby", Title = "Announce: Lobby Only", Category = "Users", Initial = "L", IsToggle = false, ActionLabel = () => "Lobby", StatusText = () => $"{BananaConsole.MenuUsers.Count} menu users in lobby", OnPrimary = () => console.AnnounceLobby(console.AdminNotifyText), CanFavorite = false },
                new FeatureItem { Id = "adm_announce_global", Title = "Announce: ALL Menu Users", Category = "Users", Initial = "G", IsToggle = false, ActionLabel = () => "Global", StatusText = () => $"{console.ServerOnlineUsers} menu users online", OnPrimary = () => console.AnnounceGlobal(console.AdminNotifyText), CanFavorite = false },
                new FeatureItem { Id = "adm_join_room", Title = "Join Room Redirect (All)", Category = "Users", Initial = "J", IsToggle = false, ActionLabel = () => "Type", StatusText = () => string.IsNullOrEmpty(console.AdminJoinRoomCode) ? "Enter room code" : console.AdminJoinRoomCode, OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Redirect menu users to room", SubmitLabel = "Send", Placeholder = "Gorilla Tag room code", MaxLength = 16, OnSubmit = t => { string r = (t ?? "").Trim().ToUpperInvariant(); if (r.Length > 0) { console.AdminJoinRoomCode = r; BananaConsole.ExecuteCommand("join", Photon.Realtime.ReceiverGroup.Others, r); } } }, console.AdminJoinRoomCode), CanFavorite = false },
                new FeatureItem { Id = "adm_muteall", Title = "Mute All Non-Admins", Category = "Users", Initial = "M", IsToggle = false, ActionLabel = () => "Mute", OnPrimary = () => BananaConsole.ExecuteCommand("muteall", Photon.Realtime.ReceiverGroup.All), CanFavorite = false },
                new FeatureItem { Id = "adm_unmuteall", Title = "Unmute All Players", Category = "Users", Initial = "U", IsToggle = false, ActionLabel = () => "Unmute", OnPrimary = () => BananaConsole.ExecuteCommand("unmuteall", Photon.Realtime.ReceiverGroup.All), CanFavorite = false },
                new FeatureItem
                {
                    Id = "adm_kick_target",
                    Title = "Kick Selected Target (Menu User)",
                    Category = "Users",
                    Initial = "K",
                    IsToggle = false,
                    ActionLabel = () => "Kick",
                    StatusText = () => bridge.TargetActor > 0 ? $"Target: {bridge.TargetLabel}" : "Select a target first",
                    OnPrimary = () =>
                    {
                        var p = PhotonNetwork.CurrentRoom?.GetPlayer(bridge.TargetActor);
                        if (p != null && !p.IsLocal)
                            console.KickMenuUser(p.UserId ?? "", p.NickName, p.ActorNumber);
                        else
                            console.ShowToast("Select another player as target first.");
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "adm_close_target",
                    Title = "Close Target Game (Menu User)",
                    Category = "Users",
                    Initial = "Q",
                    IsToggle = false,
                    ActionLabel = () => "Close",
                    StatusText = () => bridge.TargetActor > 0 ? $"Target: {bridge.TargetLabel}" : "Select a target first",
                    OnPrimary = () =>
                    {
                        var p = PhotonNetwork.CurrentRoom?.GetPlayer(bridge.TargetActor);
                        if (p != null && !p.IsLocal)
                            console.CloseMenuUserGame(p.UserId ?? "", p.NickName, p.ActorNumber);
                        else
                            console.ShowToast("Select another player as target first.");
                    },
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "adm_kick_all",
                    Title = "Kick All Menu Users",
                    Category = "Users",
                    Initial = "K",
                    IsToggle = false,
                    ActionLabel = () => "KickAll",
                    StatusText = () => "Lightning kick all non-admin menu users",
                    OnPrimary = () => console.KickAllMenuUsers(),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "adm_close_all",
                    Title = "Close Game All Menu Users",
                    Category = "Users",
                    Initial = "Q",
                    IsToggle = false,
                    ActionLabel = () => "CloseAll",
                    StatusText = () => "Close game for all non-admin menu users",
                    OnPrimary = () => console.CloseAllMenuUsersGame(),
                    CanFavorite = false
                },
                new FeatureItem
                {
                    Id = "adm_lock_all",
                    Title = "Lock All Non-Admin Menus",
                    Category = "Users",
                    Initial = "L",
                    IsToggle = true,
                    IsOn = () => console.AllNonAdminMenusLocked || BananaConsole.MenuLockedByAdmin,
                    StatusText = () => "Blocks abusing users from opening menu",
                    OnPrimary = () => console.SetAllNonAdminMenusLocked(!console.AllNonAdminMenusLocked),
                    CanFavorite = false
                },

                // Cross-Menu Console Event 68 Interop
                new FeatureItem { Id = "xm_bridge_status", Title = "Bridge Status (ConsoleU / Ev68)", Category = "Cross-Menu", Initial = "B", IsToggle = false, ActionLabel = () => "Refresh", StatusText = () => console.GetExternalConsoleStatus(), OnPrimary = () => { console.FindMenuUsersNow(); console.ShowToast(console.GetDetailedExternalConsoleStatus(), 4.5f); }, CanFavorite = false },
                new FeatureItem { Id = "xm_cu_link", Title = "Link ConsoleU (New Banana)", Category = "Cross-Menu", Initial = "L", IsToggle = false, ActionLabel = () => "Link", StatusText = () => "Links your Banana Botter ConsoleU tenant", OnPrimary = () => console.BeginConsoleULinkFromMenu(), CanFavorite = false },
                new FeatureItem { Id = "xm_cu_link_legacy", Title = "Link ConsoleU (Old Cross-Menu)", Category = "Cross-Menu", Initial = "O", IsToggle = false, ActionLabel = () => "Link", StatusText = () => "Links legacy/external ConsoleU for other menus", OnPrimary = () => console.BeginLegacyConsoleULinkFromMenu(), CanFavorite = false },
                new FeatureItem { Id = "xm_dual_compat", Title = "Dual Console (New + Old Ev68)", Category = "Cross-Menu", Initial = "D", IsToggle = true, IsOn = () => console.DualConsoleCompatEnabled, StatusText = () => console.DualConsoleCompatEnabled ? "New ConsoleU + Old Ev68/Cross-Menu ON" : "Banana Botter Primary Only", OnPrimary = () => { console.DualConsoleCompatEnabled = !console.DualConsoleCompatEnabled; console.ShowToast(console.DualConsoleCompatEnabled ? "Dual Console (New + Old) ENABLED" : "Dual Console disabled (Banana primary only)"); }, CanFavorite = false },
                new FeatureItem { Id = "xm_filter", Title = "Cross-Menu Target Filter", Category = "Cross-Menu", Initial = "F", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.CrossMenuTargetFilterLabels[Mathf.Clamp(console.CrossMenuTargetFilter, 0, BananaConsole.CrossMenuTargetFilterLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 TARGET FILTER", GetOptions = () => BananaConsole.CrossMenuTargetFilterLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuTargetFilter, 0, BananaConsole.CrossMenuTargetFilterLabels.Length - 1), OnSelectIndex = idx => console.CrossMenuTargetFilter = Mathf.Clamp(idx, 0, BananaConsole.CrossMenuTargetFilterLabels.Length - 1) }, CanFavorite = false },
                new FeatureItem { Id = "xm_scan", Title = "Scan Console 68 Users Now", Category = "Cross-Menu", Initial = "S", IsToggle = false, ActionLabel = () => "Scan", StatusText = () => console.GetCrossMenuSummary(), OnPrimary = () => console.FindMenuUsersNow(), CanFavorite = false },
                new FeatureItem { Id = "xm_kick", Title = "Kick Targets (Console 68)", Category = "Cross-Menu", Initial = "K", IsToggle = false, ActionLabel = () => "Kick", StatusText = () => "Event 68 kick (honors target admin list)", OnPrimary = () => console.CrossMenuKickTargets(bridge, false), CanFavorite = false },
                new FeatureItem { Id = "xm_silkick", Title = "Silent Kick Targets (Console 68)", Category = "Cross-Menu", Initial = "K", IsToggle = false, ActionLabel = () => "SilKick", StatusText = () => "Event 68 silent kick (no lightning)", OnPrimary = () => console.CrossMenuKickTargets(bridge, true), CanFavorite = false },
                new FeatureItem { Id = "xm_kickall", Title = "Kick All Console 68 Users", Category = "Cross-Menu", Initial = "K", IsToggle = false, ActionLabel = () => "KickAll", StatusText = () => "Event 68 kickall (bots auto-rejoin)", OnPrimary = () => console.CrossMenuKickAll(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_join", Title = "Redirect Targets to Room", Category = "Cross-Menu", Initial = "J", IsToggle = false, ActionLabel = () => "Send", StatusText = () => "Event 68 join room code", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Redirect Console 68 targets", SubmitLabel = "Send", Placeholder = "Gorilla Tag room code", MaxLength = 16, OnSubmit = t => console.CrossMenuRedirectRoom(bridge, t) }, console.AdminJoinRoomCode), CanFavorite = false },
                new FeatureItem { Id = "xm_smoothtp", Title = "Smooth TP to Me", Category = "Cross-Menu", Initial = "T", IsToggle = false, ActionLabel = () => "TP", StatusText = () => "Smooth teleport targets to your head", OnPrimary = () => console.CrossMenuTeleportToMe(bridge, true), CanFavorite = false },
                new FeatureItem { Id = "xm_tp", Title = "Instant TP to Me", Category = "Cross-Menu", Initial = "T", IsToggle = false, ActionLabel = () => "TP", StatusText = () => "Instant zero-vel teleport to you", OnPrimary = () => console.CrossMenuTeleportToMe(bridge, false), CanFavorite = false },
                new FeatureItem { Id = "xm_vel", Title = "Launch Velocity (Up)", Category = "Cross-Menu", Initial = "V", IsToggle = false, ActionLabel = () => "Launch", StatusText = () => "Event 68 upward velocity boost", OnPrimary = () => console.CrossMenuLaunchUp(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_scale", Title = "Cross-Menu Scale", Category = "Cross-Menu", Initial = "S", IsToggle = false, ActionLabel = () => "Apply", StatusText = () => BananaConsole.CrossMenuScaleLabels[Mathf.Clamp(console.CrossMenuScaleIndex, 0, BananaConsole.CrossMenuScaleLabels.Length - 1)], OnPrimary = () => console.CrossMenuApplyScale(bridge), DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 SCALE", GetOptions = () => BananaConsole.CrossMenuScaleLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuScaleIndex, 0, BananaConsole.CrossMenuScaleLabels.Length - 1), OnSelectIndex = idx => { console.CrossMenuScaleIndex = idx; console.CrossMenuApplyScale(bridge); } }, CanFavorite = false },
                new FeatureItem { Id = "xm_shake", Title = "Camera Shake", Category = "Cross-Menu", Initial = "C", IsToggle = false, ActionLabel = () => "Shake", StatusText = () => "Event 68 screen shake", OnPrimary = () => console.CrossMenuShake(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_vibrate", Title = "Controller Vibrate", Category = "Cross-Menu", Initial = "V", IsToggle = false, ActionLabel = () => "Buzz", StatusText = () => "Event 68 haptic vibrate both hands", OnPrimary = () => console.CrossMenuVibrate(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_platf", Title = "Spawn Platform (Event 68)", Category = "Cross-Menu", Initial = "P", IsToggle = false, ActionLabel = () => "Spawn", StatusText = () => "Spawns yellow cube under feet", OnPrimary = () => console.CrossMenuSpawnPlatform(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_rigpos", Title = "Rig Pose Sync", Category = "Cross-Menu", Initial = "R", IsToggle = true, IsOn = () => console.CrossMenuRigFreezeActive, StatusText = () => "Hold rigposition on Event 68 clients", OnPrimary = () => console.CrossMenuToggleRigPose(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_notify", Title = "Send Custom Notify", Category = "Cross-Menu", Initial = "N", IsToggle = false, ActionLabel = () => "Type", StatusText = () => "Event 68 on-screen notification", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Event 68 Notify", SubmitLabel = "Send", Placeholder = "Notification message", MaxLength = 160, OnSubmit = t => console.CrossMenuSendNotify(bridge, t) }, console.AdminNotifyText), CanFavorite = false },
                new FeatureItem { Id = "xm_laser", Title = "Admin Eye Laser (Event 68)", Category = "Cross-Menu", Initial = "L", IsToggle = true, IsOn = () => console.CrossMenuLaserActive, StatusText = () => "Synced Event 68 laser toggle", OnPrimary = () => console.CrossMenuToggleLaser(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_lr", Title = "Golden Line Beam", Category = "Cross-Menu", Initial = "B", IsToggle = false, ActionLabel = () => "Fire", StatusText = () => "Event 68 lr beam from right hand", OnPrimary = () => console.CrossMenuFireBeam(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_strike", Title = "Lightning Strike (Event 68)", Category = "Cross-Menu", Initial = "Z", IsToggle = false, ActionLabel = () => "Strike", StatusText = () => "Event 68 lightning bolt in front", OnPrimary = () => console.CrossMenuLightningStrike(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_weather", Title = "Set Weather (Event 68)", Category = "Cross-Menu", Initial = "W", IsToggle = false, ActionLabel = () => "Apply", StatusText = () => BananaConsole.CrossMenuWeatherLabels[Mathf.Clamp(console.CrossMenuWeatherIndex, 0, BananaConsole.CrossMenuWeatherLabels.Length - 1)], OnPrimary = () => console.CrossMenuApplyWeather(bridge), DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 WEATHER", GetOptions = () => BananaConsole.CrossMenuWeatherLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuWeatherIndex, 0, BananaConsole.CrossMenuWeatherLabels.Length - 1), OnSelectIndex = idx => { console.CrossMenuWeatherIndex = idx; console.CrossMenuApplyWeather(bridge); } }, CanFavorite = false },
                new FeatureItem { Id = "xm_time", Title = "Set Sky Time (Event 68)", Category = "Cross-Menu", Initial = "T", IsToggle = false, ActionLabel = () => "Apply", StatusText = () => BananaConsole.CrossMenuTimeLabels[Mathf.Clamp(console.CrossMenuTimeIndex, 0, BananaConsole.CrossMenuTimeLabels.Length - 1)], OnPrimary = () => console.CrossMenuApplyTime(bridge), DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 TIME", GetOptions = () => BananaConsole.CrossMenuTimeLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuTimeIndex, 0, BananaConsole.CrossMenuTimeLabels.Length - 1), OnSelectIndex = idx => { console.CrossMenuTimeIndex = idx; console.CrossMenuApplyTime(bridge); } }, CanFavorite = false },
                new FeatureItem { Id = "xm_fog", Title = "Set Fog Preset (Event 68)", Category = "Cross-Menu", Initial = "G", IsToggle = false, ActionLabel = () => "Apply", StatusText = () => BananaConsole.CrossMenuFogLabels[Mathf.Clamp(console.CrossMenuFogIndex, 0, BananaConsole.CrossMenuFogLabels.Length - 1)], OnPrimary = () => console.CrossMenuApplyFog(bridge), DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 FOG", GetOptions = () => BananaConsole.CrossMenuFogLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuFogIndex, 0, BananaConsole.CrossMenuFogLabels.Length - 1), OnSelectIndex = idx => { console.CrossMenuFogIndex = idx; console.CrossMenuApplyFog(bridge); } }, CanFavorite = false },
                new FeatureItem { Id = "xm_mat", Title = "Set Player Material", Category = "Cross-Menu", Initial = "M", IsToggle = false, ActionLabel = () => "Apply", StatusText = () => BananaConsole.CrossMenuMaterialLabels[Mathf.Clamp(console.CrossMenuMaterialIndex, 0, BananaConsole.CrossMenuMaterialLabels.Length - 1)], OnPrimary = () => console.CrossMenuApplyMaterial(bridge), DropdownFactory = () => new DropdownSpec { Title = "CONSOLE 68 MATERIAL", GetOptions = () => BananaConsole.CrossMenuMaterialLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuMaterialIndex, 0, BananaConsole.CrossMenuMaterialLabels.Length - 1), OnSelectIndex = idx => { console.CrossMenuMaterialIndex = idx; console.CrossMenuApplyMaterial(bridge); } }, CanFavorite = false },
                new FeatureItem { Id = "xm_sb", Title = "Play Soundboard SFX", Category = "Cross-Menu", Initial = "A", IsToggle = false, ActionLabel = () => "Play", StatusText = () => console.CrossMenuSoundName, OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Soundboard SFX (Event 68 sb)", SubmitLabel = "Play", Placeholder = "Sound resource name", MaxLength = 120, OnSubmit = t => { if (!string.IsNullOrWhiteSpace(t)) { console.CrossMenuSoundName = t.Trim(); console.CrossMenuPlaySoundboard(bridge); } } }, console.CrossMenuSoundName), CanFavorite = false },
                new FeatureItem { Id = "xm_asset_preset", Title = $"Mod Asset Catalog ({BananaConsole.CrossMenuAssetLabels.Length} Presets)", Category = "Cross-Menu", Initial = "3", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.CrossMenuAssetLabels[Mathf.Clamp(console.CrossMenuAssetPresetIndex, 0, BananaConsole.CrossMenuAssetLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "MOD CONSOLE 3D ASSET CATALOG", GetOptions = () => BananaConsole.CrossMenuAssetLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuAssetPresetIndex, 0, BananaConsole.CrossMenuAssetLabels.Length - 1), OnSelectIndex = idx => console.CrossMenuAssetPresetIndex = idx }, CanFavorite = false },
                new FeatureItem { Id = "xm_asset_anchor", Title = "Asset Anchor Slot", Category = "Cross-Menu", Initial = "A", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.CrossMenuAssetAnchorLabels[Mathf.Clamp(console.CrossMenuAssetAnchorIndex, 0, BananaConsole.CrossMenuAssetAnchorLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "ASSET ANCHOR", GetOptions = () => BananaConsole.CrossMenuAssetAnchorLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuAssetAnchorIndex, 0, BananaConsole.CrossMenuAssetAnchorLabels.Length - 1), OnSelectIndex = idx => console.CrossMenuAssetAnchorIndex = idx }, CanFavorite = false },
                new FeatureItem { Id = "xm_asset_scale", Title = "Asset Scale", Category = "Cross-Menu", Initial = "S", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.CrossMenuAssetScaleLabels[Mathf.Clamp(console.CrossMenuAssetScaleIndex, 0, BananaConsole.CrossMenuAssetScaleLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "ASSET SCALE", GetOptions = () => BananaConsole.CrossMenuAssetScaleLabels, GetSelectedIndex = () => Mathf.Clamp(console.CrossMenuAssetScaleIndex, 0, BananaConsole.CrossMenuAssetScaleLabels.Length - 1), OnSelectIndex = idx => console.CrossMenuAssetScaleIndex = idx }, CanFavorite = false },
                new FeatureItem { Id = "xm_asset_spawn", Title = "Spawn Event 68 3D Asset", Category = "Cross-Menu", Initial = "E", IsToggle = false, ActionLabel = () => "Spawn", StatusText = () => "Pushes asset over Ev69 + Ev68 + Dual ConsoleU", OnPrimary = () => console.CrossMenuSpawnAsset(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_asset_auto_push", Title = "Auto-Push Target Mod's Asset", Category = "Cross-Menu", Initial = "M", IsToggle = false, ActionLabel = () => "Push", StatusText = () => "Pushes each target's own mod asset (no kick)", OnPrimary = () => console.CrossMenuPushAutoModAsset(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_asset_custom", Title = "Push Custom Asset (bundle:prefab)", Category = "Cross-Menu", Initial = "C", IsToggle = false, ActionLabel = () => "Type", StatusText = () => console.CrossMenuCustomAssetSpec, OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Custom Asset (bundle or bundle:prefab)", SubmitLabel = "Push", Placeholder = "e.g. consolehamburburassets:nuke", MaxLength = 96, OnSubmit = t => console.CrossMenuPushCustomAsset(bridge, t) }, console.CrossMenuCustomAssetSpec), CanFavorite = false },
                new FeatureItem { Id = "xm_asset_sound", Title = "Play Last Asset Sound", Category = "Cross-Menu", Initial = "P", IsToggle = false, ActionLabel = () => "Play", StatusText = () => "Triggers asset-playsound on last spawn", OnPrimary = () => console.CrossMenuPlayLastAssetSound(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_asset_clear", Title = "Clear Cross-Menu Assets", Category = "Cross-Menu", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => "Destroys all spawned Event 68 assets", OnPrimary = () => console.CrossMenuClearAssets(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_lock_menu", Title = "Toggle Target Menu Lock", Category = "Cross-Menu", Initial = "L", IsToggle = true, IsOn = () => console.CrossMenuLockActive, StatusText = () => "Event 68 / ConsoleU togglemenu lock", OnPrimary = () => console.CrossMenuToggleMenuLock(bridge), CanFavorite = false },
                new FeatureItem { Id = "xm_mute_tgt", Title = "Mute Targets (Console 68/U)", Category = "Cross-Menu", Initial = "M", IsToggle = false, ActionLabel = () => "Mute", StatusText = () => "Sends mute to matched menu targets", OnPrimary = () => console.CrossMenuMuteTargets(bridge, true), CanFavorite = false },
                new FeatureItem { Id = "xm_unmute_tgt", Title = "Unmute Targets (Console 68/U)", Category = "Cross-Menu", Initial = "U", IsToggle = false, ActionLabel = () => "Unmute", StatusText = () => "Sends unmute to matched menu targets", OnPrimary = () => console.CrossMenuMuteTargets(bridge, false), CanFavorite = false },
                new FeatureItem { Id = "xm_cosmetic", Title = "Apply Cosmetic to Targets", Category = "Cross-Menu", Initial = "C", IsToggle = false, ActionLabel = () => "Type", StatusText = () => "Event 68 + ConsoleU cosmetic ID", OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Give Cosmetic (Ev68/ConsoleU)", SubmitLabel = "Apply", Placeholder = "e.g. LBAAD.", MaxLength = 40, OnSubmit = t => console.CrossMenuGiveCosmetic(bridge, t) }, "LBAAD."), CanFavorite = false },

                // FX & Admin Props
                new FeatureItem { Id = "adm_crown", Title = "Hide Admin Crown / Cone", Category = "FX", Initial = "C", IsToggle = true, IsOn = () => console.HideAdminCrown, StatusText = () => isSa ? "Golden Super Admin Crown" : "Yellow Admin Cone", OnPrimary = () => { console.HideAdminCrown = !console.HideAdminCrown; BananaConsole.ExecuteCommand("nocone", Photon.Realtime.ReceiverGroup.All, console.HideAdminCrown); SaveAllConfig(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_badge_icon", Title = "Admin Head 2D Icon", Category = "FX", Initial = "I", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.AdminBadgeIconLabels[Mathf.Clamp(console.AdminBadgeIconIndex, 0, BananaConsole.AdminBadgeIconLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "ADMIN HEAD 2D ICON", GetOptions = () => BananaConsole.AdminBadgeIconLabels, GetSelectedIndex = () => Mathf.Clamp(console.AdminBadgeIconIndex, 0, BananaConsole.AdminBadgeIconLabels.Length - 1), OnSelectIndex = idx => { console.SetAdminBadgeIcon(idx); SaveAllConfig(); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_cheem_audio", Title = "Admin Audio Clip (MP3)", Category = "FX", Initial = "A", IsToggle = false, ActionLabel = () => "Play", StatusText = () => BananaConsole.AdminAudioLabels[Mathf.Clamp(console.SelectedAdminAudioIndex, 0, BananaConsole.AdminAudioLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "ADMIN AUDIO CLIP (MP3)", GetOptions = () => BananaConsole.AdminAudioLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedAdminAudioIndex, 0, BananaConsole.AdminAudioLabels.Length - 1), OnSelectIndex = idx => console.PlayAdminResourceAudio(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_cheem_audio_stop", Title = "Stop Admin Audio", Category = "FX", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => "Stops synced MP3 playback", OnPrimary = () => console.StopAdminResourceAudio(), CanFavorite = false },
                new FeatureItem { Id = "adm_cheem_video", Title = "Spawn Video / GIF Screen", Category = "FX", Initial = "V", IsToggle = false, ActionLabel = () => "Spawn", StatusText = () => BananaConsole.AdminVideoLabels[Mathf.Clamp(console.SelectedAdminVideoIndex, 0, BananaConsole.AdminVideoLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "ADMIN VIDEO / GIF SCREEN", GetOptions = () => BananaConsole.AdminVideoLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedAdminVideoIndex, 0, BananaConsole.AdminVideoLabels.Length - 1), OnSelectIndex = idx => console.SpawnAdminResourceVideo(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_cheem_video_stop", Title = "Clear Video / GIF Screen", Category = "FX", Initial = "C", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => "Removes floating video screen", OnPrimary = () => { console.VideoCtrlStopAll(); CloseVideoControlPanel(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_fx_video_url", Title = "Custom URL / YouTube / Hulu Screen", Category = "FX", Initial = "U", IsToggle = false, ActionLabel = () => "URL", StatusText = () => "Desktop Edge popup & live stream to game", OnPrimary = () => OpenVideoUrlPrompt("", "Cinema Screen", equipHeldItem: false), CanFavorite = false },
                new FeatureItem { Id = "adm_laser", Title = "Admin Hand Laser (Visual)", Category = "FX", Initial = "L", IsToggle = true, IsOn = () => console.AdminHandLaser, StatusText = () => "Hold A / X / L for synced laser", OnPrimary = () => { console.AdminHandLaser = !console.AdminHandLaser; if (console.AdminHandLaser) { console.AdminHandLaserKick = false; console.AdminHandLaserCloseGame = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_laser_kick", Title = "Admin Hand Laser (Kick)", Category = "FX", Initial = "K", IsToggle = true, IsOn = () => console.AdminHandLaserKick, StatusText = () => "Laser hit -> sil-kick (menu users)", OnPrimary = () => { console.AdminHandLaserKick = !console.AdminHandLaserKick; if (console.AdminHandLaserKick) { console.AdminHandLaser = false; console.AdminHandLaserCloseGame = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_laser_close", Title = "Admin Hand Laser (Close Game)", Category = "FX", Initial = "Q", IsToggle = true, IsOn = () => console.AdminHandLaserCloseGame, StatusText = () => "Laser hit -> sil-close (menu users)", OnPrimary = () => { console.AdminHandLaserCloseGame = !console.AdminHandLaserCloseGame; if (console.AdminHandLaserCloseGame) { console.AdminHandLaser = false; console.AdminHandLaserKick = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_beam", Title = "Rainbow Head Beam (Trig)", Category = "FX", Initial = "R", IsToggle = true, IsOn = () => console.AdminRainbowBeam, StatusText = () => "Hold right trigger for beam", OnPrimary = () => console.AdminRainbowBeam = !console.AdminRainbowBeam, CanFavorite = false },
                new FeatureItem { Id = "adm_aura", Title = "Lightning Aura (Visual)", Category = "FX", Initial = "A", IsToggle = true, IsOn = () => console.LightningAura, OnPrimary = () => { console.LightningAura = !console.LightningAura; if (console.LightningAura) { console.LightningAuraKick = false; console.LightningAuraCloseGame = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_aura_kick", Title = "Lightning Rain (Kick)", Category = "FX", Initial = "K", IsToggle = true, IsOn = () => console.LightningAuraKick, StatusText = () => "Rain bolts -> kick on hit (menu users)", OnPrimary = () => { console.LightningAuraKick = !console.LightningAuraKick; if (console.LightningAuraKick) { console.LightningAura = false; console.LightningAuraCloseGame = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_aura_close", Title = "Lightning Rain (Close Game)", Category = "FX", Initial = "Q", IsToggle = true, IsOn = () => console.LightningAuraCloseGame, StatusText = () => "Rain bolts -> close game on hit (menu users)", OnPrimary = () => { console.LightningAuraCloseGame = !console.LightningAuraCloseGame; if (console.LightningAuraCloseGame) { console.LightningAura = false; console.LightningAuraKick = false; } }, CanFavorite = false },
                new FeatureItem { Id = "adm_scale", Title = "Networked Rig Scale", Category = "FX", Initial = "S", IsToggle = true, IsOn = () => console.SyncNetworkScale, StatusText = () => $"{console.AdminNetworkScale:0.00}x", OnPrimary = () => { console.SyncNetworkScale = !console.SyncNetworkScale; BananaConsole.ExecuteCommand("scale", Photon.Realtime.ReceiverGroup.All, console.SyncNetworkScale ? console.AdminNetworkScale : 1f); }, DropdownFactory = () => new DropdownSpec { Title = "NETWORKED SCALE", GetOptions = () => scaleLabels, GetSelectedIndex = () => { int b = 2; float bd = 9f; for (int i = 0; i < scaleVals.Length; i++) { float d = Math.Abs(scaleVals[i] - console.AdminNetworkScale); if (d < bd) { bd = d; b = i; } } return b; }, OnSelectIndex = idx => { console.AdminNetworkScale = scaleVals[Mathf.Clamp(idx, 0, scaleVals.Length - 1)]; console.SyncNetworkScale = true; BananaConsole.ExecuteCommand("scale", Photon.Realtime.ReceiverGroup.All, console.AdminNetworkScale); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_plat", Title = "Spawn Admin Platform", Category = "FX", Initial = "P", IsToggle = false, ActionLabel = () => "Spawn", StatusText = () => "Spawns glowing yellow pad", OnPrimary = () => console.SpawnPlatformAtLocalFeet(), CanFavorite = false },
                new FeatureItem { Id = "adm_clear", Title = "Clear Admin Props", Category = "FX", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", OnPrimary = () => console.ClearAdminProps(), CanFavorite = false },

                // Live Events (Strictly GitHub-repository AssetBundles, synced to YellowBotMenu users only)
                new FeatureItem { Id = "adm_christmas_tree", Title = "Massive Christmas Tree Event", Category = "Events", Initial = "X", IsToggle = true, IsOn = () => console.IsChristmasTreeRunning, StatusText = () => "Summons 14m lit Christmas tree where you stand", OnPrimary = () => { if (console.IsChristmasTreeRunning) console.StopChristmasTreeEvent(); else console.StartChristmasTreeEvent(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_jw_toggle", Title = "Juice WRLD Live Event", Category = "Events", Initial = "J", IsToggle = true, IsOn = () => console.IsJuiceWrldRunning, StatusText = () => console.JuiceWrldStatusText, OnPrimary = () => { if (console.IsJuiceWrldRunning) console.StopJuiceWrldEvent(); else console.StartJuiceWrldEvent(); }, CanFavorite = false },
                new FeatureItem { Id = "adm_jw_hide", Title = "JW Event: Hide World", Category = "Events", Initial = "H", IsToggle = true, IsOn = () => console.JwHideWorld, StatusText = () => "Hides map renderers during show", OnPrimary = () => console.JwHideWorld = !console.JwHideWorld, CanFavorite = false },
                new FeatureItem { Id = "adm_jw_wings", Title = "JW Event: Player Wings", Category = "Events", Initial = "W", IsToggle = true, IsOn = () => console.JwPlayerWings, StatusText = () => "Butterfly wings on players", OnPrimary = () => console.JwPlayerWings = !console.JwPlayerWings, CanFavorite = false },
                new FeatureItem { Id = "adm_jw_grav", Title = "JW Event: Low Gravity", Category = "Events", Initial = "G", IsToggle = true, IsOn = () => console.JwLowGravity, StatusText = () => "Private/modded rooms only", OnPrimary = () => console.JwLowGravity = !console.JwLowGravity, CanFavorite = false },
                new FeatureItem { Id = "adm_travis_toggle", Title = "Travis Scott Live Event", Category = "Events", Initial = "T", IsToggle = true, IsOn = () => console.IsTravisEventRunning, StatusText = () => BananaConsole.TravisVariantLabels[Mathf.Clamp(console.SelectedTravisVariantIndex, 0, BananaConsole.TravisVariantLabels.Length - 1)], OnPrimary = () => { if (console.IsTravisEventRunning) console.StopAllLiveEvents(); else console.StartTravisScottEvent(); }, DropdownFactory = () => new DropdownSpec { Title = "TRAVIS SCOTT VARIANT", GetOptions = () => BananaConsole.TravisVariantLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedTravisVariantIndex, 0, BananaConsole.TravisVariantLabels.Length - 1), OnSelectIndex = idx => { console.SelectedTravisVariantIndex = idx; if (console.IsTravisEventRunning) console.StartTravisScottEvent(idx); } }, CanFavorite = false },
                new FeatureItem { Id = "adm_travis_pick", Title = "Travis Scott Variant", Category = "Events", Initial = "V", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.TravisVariantLabels[Mathf.Clamp(console.SelectedTravisVariantIndex, 0, BananaConsole.TravisVariantLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "TRAVIS SCOTT VARIANT", GetOptions = () => BananaConsole.TravisVariantLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedTravisVariantIndex, 0, BananaConsole.TravisVariantLabels.Length - 1), OnSelectIndex = idx => { console.SelectedTravisVariantIndex = idx; console.StartTravisScottEvent(idx); } }, CanFavorite = false },
                new FeatureItem { Id = "bot_event_travis_legged", Title = "Travis Scott Bot Event (Legged)", Category = "Events", Initial = "T", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("TRAVIS SCOTT EVENT"), StatusText = () => "Plays full Travis animation + audio on Legged Bots (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("TRAVIS SCOTT EVENT", "Travis Scott Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_juice_legged", Title = "Juice WRLD Bot Event (Legged)", Category = "Events", Initial = "J", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("JUICE WRLD EVENT"), StatusText = () => "Plays full Juice WRLD animation + audio on Legged Bots (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("JUICE WRLD EVENT", "Juice WRLD Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_carti_legged", Title = "Playboi Carti Bot Event (Legged)", Category = "Events", Initial = "C", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("PLAYBOI CARTI EVENT"), StatusText = () => "Rockstar Made concert (193s) anchored at your spot (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("PLAYBOI CARTI EVENT", "Playboi Carti Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_remix_legged", Title = "Fortnite Remix Event (Snoop/Eminem/Ice)", Category = "Events", Initial = "R", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("FORTNITE REMIX EVENT"), StatusText = () => "Snoop Dogg + Eminem + Ice Spice live medley (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("FORTNITE REMIX EVENT", "Fortnite Remix Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_miku_legged", Title = "Hatsune Miku Bot Event (Legged)", Category = "Events", Initial = "M", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("HATSUNE MIKU EVENT"), StatusText = () => "MikuLive + MikuMikuBeam + Miku + Vegetable Juice (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("HATSUNE MIKU EVENT", "Hatsune Miku Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_marshmello_legged", Title = "Marshmello Bot Event (Legged)", Category = "Events", Initial = "M", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("MARSHMELLO EVENT"), StatusText = () => "Marsh Walk + Lean On full EDM festival set (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("MARSHMELLO EVENT", "Marshmello Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_ariana_legged", Title = "Ariana Grande Bot Event (Legged)", Category = "Events", Initial = "A", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("ARIANA GRANDE EVENT"), StatusText = () => "Seven Rings + Cupid's Arrow Rift Tour medley (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("ARIANA GRANDE EVENT", "Ariana Grande Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_weeknd_legged", Title = "The Weeknd Bot Event (Legged)", Category = "Events", Initial = "W", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("THE WEEKND EVENT"), StatusText = () => "Blinding Lights + Popular Vibe Opening Night medley (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("THE WEEKND EVENT", "The Weeknd Event"), CanFavorite = true },
                new FeatureItem { Id = "bot_event_drake_legged", Title = "Drake Out of Time Event (Legged)", Category = "Events", Initial = "D", IsToggle = true, IsOn = () => IsLeggedConcertEventActive("DRAKE OUT OF TIME EVENT"), StatusText = () => "Full 3-act Out of Time live concert: God's Plan, Toosie Slide & Encore (server-sided)", OnPrimary = () => TriggerLeggedConcertEvent("DRAKE OUT OF TIME EVENT", "Drake Out of Time Event"), CanFavorite = true },
                new FeatureItem { Id = "adm_concert_toggle", Title = "Concert Stage Live Event", Category = "Events", Initial = "C", IsToggle = true, IsOn = () => console.IsConcertEventRunning, StatusText = () => $"Track: {BananaConsole.ConcertSongLabels[Mathf.Clamp(console.SelectedConcertSongIndex, 0, BananaConsole.ConcertSongLabels.Length - 1)]}", OnPrimary = () => { if (console.IsConcertEventRunning) console.StopAllLiveEvents(); else console.StartConcertEvent(); }, DropdownFactory = () => new DropdownSpec { Title = "CONCERT STAGE TRACK (24 SONGS)", GetOptions = () => BananaConsole.ConcertSongLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedConcertSongIndex, 0, BananaConsole.ConcertSongLabels.Length - 1), OnSelectIndex = idx => console.SelectConcertSong(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_concert_song", Title = "Concert Song Picker", Category = "Events", Initial = "M", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.ConcertSongLabels[Mathf.Clamp(console.SelectedConcertSongIndex, 0, BananaConsole.ConcertSongLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Concert stage track", GetOptions = () => BananaConsole.ConcertSongLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedConcertSongIndex, 0, BananaConsole.ConcertSongLabels.Length - 1), OnSelectIndex = idx => console.SelectConcertSong(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_repo_event", Title = "Spawn Repo Event", Category = "Events", Initial = "E", IsToggle = false, ActionLabel = () => "Run", StatusText = () => BananaConsole.RepoEventLabels[Mathf.Clamp(console.SelectedRepoEventIndex, 0, BananaConsole.RepoEventLabels.Length - 1)], OnPrimary = () => console.StartRepoLiveEvent(), DropdownFactory = () => new DropdownSpec { Title = "Live events", GetOptions = () => BananaConsole.RepoEventLabels, GetSelectedIndex = () => Mathf.Clamp(console.SelectedRepoEventIndex, 0, BananaConsole.RepoEventLabels.Length - 1), OnSelectIndex = idx => console.StartRepoLiveEvent(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_stop_events", Title = "Stop All Live Events", Category = "Events", Initial = "X", IsToggle = false, ActionLabel = () => "Stop", StatusText = () => console.IsAnyLiveEventRunning ? $"Active: {console.ActiveLiveEventId}" : "No event active", OnPrimary = () => console.StopAllLiveEvents(), CanFavorite = false },
                new FeatureItem { Id = "adm_dir_concert", Title = "Director: Night Concert", Category = "Events", Initial = "N", IsToggle = false, ActionLabel = () => "Run", StatusText = () => "Night + golden fog + stage + Boombox bots", OnPrimary = () => console.RunLobbyDirectorPreset(0, m => SetMode(m), a => bridge.TagAura = a), CanFavorite = false },
                new FeatureItem { Id = "adm_dir_haunt", Title = "Director: Haunted Forest", Category = "Events", Initial = "H", IsToggle = false, ActionLabel = () => "Run", StatusText = () => "Night + dark fog + rain + Ghost Seq", OnPrimary = () => console.RunLobbyDirectorPreset(1, m => SetMode(m), a => bridge.TagAura = a), CanFavorite = false },
                new FeatureItem { Id = "adm_dir_arena", Title = "Director: Tag Arena", Category = "Events", Initial = "A", IsToggle = false, ActionLabel = () => "Run", StatusText = () => "Clear day + Tag Aura enabled", OnPrimary = () => console.RunLobbyDirectorPreset(2, m => SetMode(m), a => bridge.TagAura = a), CanFavorite = false },
                new FeatureItem { Id = "adm_dir_reset", Title = "Director: Reset World", Category = "Events", Initial = "R", IsToggle = false, ActionLabel = () => "Reset", StatusText = () => "Clear sky, fog & events", OnPrimary = () => console.RunLobbyDirectorPreset(3), CanFavorite = false },
                new FeatureItem { Id = "adm_shake", Title = "Admin Screen Shake", Category = "World", Initial = "S", IsToggle = false, ActionLabel = () => "Shake", StatusText = () => "Shakes menu users' controllers", OnPrimary = () => console.TriggerScreenShake(0.55f, 1.6f, false), CanFavorite = false },
                new FeatureItem { Id = "adm_material", Title = "Admin Set Material", Category = "World", Initial = "M", IsToggle = false, ActionLabel = () => "Pick", StatusText = () => BananaConsole.AdminMaterialLabels[Mathf.Clamp(console.AdminMaterialIndex, 0, BananaConsole.AdminMaterialLabels.Length - 1)], DropdownFactory = () => new DropdownSpec { Title = "Set rig material", GetOptions = () => BananaConsole.AdminMaterialLabels, GetSelectedIndex = () => Mathf.Clamp(console.AdminMaterialIndex, 0, BananaConsole.AdminMaterialLabels.Length - 1), OnSelectIndex = idx => console.SetUsersMaterial(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_spatial", Title = "Admin Global Spatial Voice", Category = "FX", Initial = "V", IsToggle = true, IsOn = () => console.AdminGlobalSpatialVoice, StatusText = () => console.AdminGlobalSpatialVoice ? "Infinite voice range on" : "Normal range", OnPrimary = () => console.ToggleSpatialVoice(), CanFavorite = false },
                new FeatureItem { Id = "adm_map_tp", Title = "Admin Map Teleport (All)", Category = "World", Initial = "M", IsToggle = false, ActionLabel = () => "TP", StatusText = () => "Sends menu users to zone", DropdownFactory = () => new DropdownSpec { Title = "Teleport to map zone", GetOptions = () => BananaConsole.AdminMapNames, GetSelectedIndex = () => 0, OnSelectIndex = idx => console.TeleportUsersToMap(idx) }, CanFavorite = false },
                new FeatureItem { Id = "adm_rain", Title = "Weather: Rain On", Category = "World", Initial = "W", IsToggle = false, ActionLabel = () => "Rain", OnPrimary = () => BananaConsole.ExecuteCommand("weather", Photon.Realtime.ReceiverGroup.All, true), CanFavorite = false },
                new FeatureItem { Id = "adm_sun", Title = "Weather: Clear Skies", Category = "World", Initial = "W", IsToggle = false, ActionLabel = () => "Clear", OnPrimary = () => BananaConsole.ExecuteCommand("weather", Photon.Realtime.ReceiverGroup.All, false), CanFavorite = false },
                new FeatureItem { Id = "adm_time", Title = "Set Time Of Day", Category = "World", Initial = "T", IsToggle = false, ActionLabel = () => "Pick", DropdownFactory = () => new DropdownSpec { Title = "Time of day", GetOptions = () => timeLabels, GetSelectedIndex = () => 3, OnSelectIndex = idx => BananaConsole.ExecuteCommand("time", Photon.Realtime.ReceiverGroup.All, timeOpts[Mathf.Clamp(idx, 0, timeOpts.Length - 1)]) }, CanFavorite = false },
                new FeatureItem { Id = "adm_fog", Title = "Golden Fog On", Category = "World", Initial = "F", IsToggle = false, ActionLabel = () => "Set", OnPrimary = () => BananaConsole.ExecuteCommand("setfog", Photon.Realtime.ReceiverGroup.All, 1.0f, 0.85f, 0.15f, 3f, 28f), CanFavorite = false },
                new FeatureItem { Id = "adm_unfog", Title = "Reset Fog", Category = "World", Initial = "R", IsToggle = false, ActionLabel = () => "Reset", OnPrimary = () => BananaConsole.ExecuteCommand("resetfog", Photon.Realtime.ReceiverGroup.All), CanFavorite = false },

                // Control
                new FeatureItem { Id = "adm_lock", Title = "Lock Other Menus", Category = "Control", Initial = "L", IsToggle = false, ActionLabel = () => "Lock", StatusText = () => "Super Admin immune", OnPrimary = () => BananaConsole.ExecuteCommand("togglemenu", Photon.Realtime.ReceiverGroup.Others, true), CanFavorite = false },
                new FeatureItem { Id = "adm_unlock", Title = "Unlock Other Menus", Category = "Control", Initial = "U", IsToggle = false, ActionLabel = () => "Unlock", OnPrimary = () => BananaConsole.ExecuteCommand("togglemenu", Photon.Realtime.ReceiverGroup.Others, false), CanFavorite = false },

                // Server Status (self-hosted public site endpoint)
                new FeatureItem { Id = "adm_srv_role", Title = $"Role: {roleBadge}", Category = "Server", Initial = isSa ? "S" : "A", IsToggle = false, ActionLabel = () => "ID", StatusText = () => BananaConsole.GetLocalUserId(), CanFavorite = false },
                new FeatureItem { Id = "adm_srv_sync", Title = "Console Server Status", Category = "Server", Initial = "S", IsToggle = false, ActionLabel = () => "Sync", StatusText = () => $"{console.ServerStatusText} · {console.ServerActiveRooms} rooms", OnPrimary = () => console.RefreshServerNow(), CanFavorite = false },
                new FeatureItem { Id = "adm_srv_url", Title = "Server Endpoint URL", Category = "Server", Initial = "U", IsToggle = false, ActionLabel = () => "Edit", StatusText = () => config.ConsoleServerUrl, OnPrimary = () => OpenKeyboard(new KeyboardSpec { Title = "Console server URL", SubmitLabel = "Save", Placeholder = "https://0xb4n4n4.org/gt-console/serverdata", MaxLength = 160, OnSubmit = t => { if (!string.IsNullOrWhiteSpace(t)) { config.ConsoleServerUrl = t.Trim(); config.Save(baseDir); console.RefreshServerNow(); } } }, config.ConsoleServerUrl), CanFavorite = false }
            };

            // Add an individual toggleable FeatureItem module for EVERY console holdable/item!
            for (int i = 1; i < BananaConsole.AdminItemBundleNames.Length; i++)
            {
                int idx = i;
                string bn = BananaConsole.AdminItemBundleNames[idx];
                string lbl = (idx < BananaConsole.AdminItemLabels.Length) ? BananaConsole.AdminItemLabels[idx] : bn;
                bool isVideo = BananaConsole.IsVideoCapableHoldable(bn);
                string initChar = !string.IsNullOrEmpty(lbl) ? lbl.Substring(0, 1).ToUpperInvariant() : "I";
                items.Add(new FeatureItem
                {
                    Id = $"adm_hold_{idx}",
                    Title = lbl,
                    Category = "Items",
                    Initial = initChar,
                    IsToggle = true,
                    IsOn = () => console.EquippedAdminItemIndex == idx,
                    StatusText = () => isVideo ? "Desktop Edge popup & live stream to game" : $"Equip in {(console.AdminItemLeftHand ? "Left" : "Right")} Admin Hand",
                    OnPrimary = () =>
                    {
                        if (console.EquippedAdminItemIndex == idx)
                        {
                            console.EquipAdminHandItem(0, console.AdminItemLeftHand);
                            if (isVideo && console.ActiveVideoIsHeldItem) { console.VideoCtrlStopAll(); CloseVideoControlPanel(); }
                            SaveAllConfig();
                        }
                        else if (isVideo)
                        {
                            OpenVideoUrlPrompt(bn, lbl, equipHeldItem: true);
                        }
                        else
                        {
                            console.EquipAdminHandItem(idx, console.AdminItemLeftHand);
                            SaveAllConfig();
                        }
                    },
                    CanFavorite = false
                });
            }

            // Networked Player Models category (Owner / Admins, all 23 models built-in & embedded)
            items.Add(new FeatureItem
            {
                Id = "adm_pm_target_mode",
                Title = "Player Model Target Mode",
                Category = "Models",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BananaPlayerModel.TargetModeLabels[Mathf.Clamp(BananaPlayerModel.TargetMode, 0, BananaPlayerModel.TargetModeLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "APPLY PLAYER MODEL TO",
                    GetOptions = () => BananaPlayerModel.TargetModeLabels,
                    GetSelectedIndex = () => Mathf.Clamp(BananaPlayerModel.TargetMode, 0, BananaPlayerModel.TargetModeLabels.Length - 1),
                    OnSelectIndex = idx => BananaPlayerModel.TargetMode = Mathf.Clamp(idx, 0, BananaPlayerModel.TargetModeLabels.Length - 1)
                },
                CanFavorite = false
            });
            items.Add(new FeatureItem { Id = "adm_pm_clear", Title = "Clear Player Models (Restore Gorilla)", Category = "Models", Initial = "X", IsToggle = false, ActionLabel = () => "Clear", StatusText = () => $"{console.ActivePlayerModelCount} active model(s)", OnPrimary = () => console.ClearAllPlayerModels(), CanFavorite = false });
            items.Add(new FeatureItem { Id = "adm_pm_fphead", Title = "Hide Own Head in 1st Person", Category = "Models", Initial = "H", IsToggle = true, IsOn = () => BananaPlayerModel.HideLocalHeadInFirstPerson, StatusText = () => "Body & arms stay visible in BOTH VR eyes", OnPrimary = () => BananaPlayerModel.HideLocalHeadInFirstPerson = !BananaPlayerModel.HideLocalHeadInFirstPerson, CanFavorite = false });
            items.Add(new FeatureItem { Id = "adm_pm_color", Title = "Sync Gorilla Color / Appearance", Category = "Models", Initial = "C", IsToggle = true, IsOn = () => BananaPlayerModel.SyncGorillaAppearance, StatusText = () => "Applies player RGB color to model base mat", OnPrimary = () => BananaPlayerModel.SyncGorillaAppearance = !BananaPlayerModel.SyncGorillaAppearance, CanFavorite = false });

            var pmCatalog = BananaPlayerModel.Catalog;
            for (int i = 0; i < pmCatalog.Count; i++)
            {
                var entry = pmCatalog[i];
                string modelId = entry.Id;
                string modelLabel = entry.Label;
                bool builtIn = entry.IsBuiltIn;
                items.Add(new FeatureItem
                {
                    Id = $"adm_pm_{i}",
                    Title = modelLabel,
                    Category = "Models",
                    Initial = builtIn ? "B" : "M",
                    IsToggle = true,
                    IsOn = () =>
                    {
                        int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : -999;
                        return string.Equals(console.GetActivePlayerModelId(localAct), modelId, StringComparison.OrdinalIgnoreCase);
                    },
                    StatusText = () => builtIn ? "Built-In embedded model (instant, both eyes)" : "Custom local .gtmodel",
                    OnPrimary = () =>
                    {
                        int localAct = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : -999;
                        bool sameOnSelf = string.Equals(console.GetActivePlayerModelId(localAct), modelId, StringComparison.OrdinalIgnoreCase);
                        if (BananaPlayerModel.TargetMode == 2)
                        {
                            console.SetPlayerModelAll(modelId);
                        }
                        else if (BananaPlayerModel.TargetMode == 1 && bridge.TargetActor > 0)
                        {
                            bool sameOnTgt = string.Equals(console.GetActivePlayerModelId(bridge.TargetActor), modelId, StringComparison.OrdinalIgnoreCase);
                            console.SetPlayerModelForActor(bridge.TargetActor, modelId, !sameOnTgt);
                        }
                        else
                        {
                            console.SetPlayerModelSelf(modelId, !sameOnSelf);
                        }
                    },
                    CanFavorite = false
                });
            }

            return items;
        }

        private bool SaveAllConfig()
        {
            if (YellowBotPlugin.SaveAllConfigNow())
                return true;
            try
            {
                if (config == null) return false;
                try { bridge?.WriteToConfig(config); } catch (Exception ex) { Debug.LogError($"[YellowBotMenu] bridge.WriteToConfig failed: {ex}"); }
                try { gun?.WriteToConfig(config); } catch (Exception ex) { Debug.LogError($"[YellowBotMenu] gun.WriteToConfig failed: {ex}"); }
                try { console?.WriteToConfig(config); } catch (Exception ex) { Debug.LogError($"[YellowBotMenu] console.WriteToConfig failed: {ex}"); }
                try { BananaLegsWalkSim.WriteToConfig(config); } catch (Exception ex) { Debug.LogError($"[YellowBotMenu] BananaLegsWalkSim.WriteToConfig failed: {ex}"); }
                try { BananaKeybinds.WriteToConfig(config); } catch (Exception ex) { Debug.LogError($"[YellowBotMenu] BananaKeybinds.WriteToConfig failed: {ex}"); }
                try { config.HideLocalHeadInFirstPerson = BananaPlayerModel.HideLocalHeadInFirstPerson; } catch { }
                return config.Save(baseDir);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[YellowBotMenu] SaveAllConfig fallback failed: {ex}");
                return false;
            }
        }

        private void SetMode(int modeIdx)
        {
            if (bridge.Mode != modeIdx || bridge.CopyMovement || bridge.FreezeBots)
            {
                string prevLabel = (bridge.Mode >= 0 && bridge.Mode < BotBridgeClient.ModeLabels.Length)
                    ? BotBridgeClient.ModeLabels[bridge.Mode]
                    : $"Mode {bridge.Mode}";
                undoStack.Push(new UndoSnapshot
                {
                    Mode = bridge.Mode,
                    ControlMode = bridge.FormationControlMode,
                    ActiveEmote = bridge.ActiveEmote,
                    ColorMode = bridge.ColorMode,
                    CopyMovement = bridge.CopyMovement,
                    FreezeBots = bridge.FreezeBots,
                    Label = prevLabel
                });
                if (undoStack.Count > 10)
                {
                    var arr = undoStack.ToArray();
                    undoStack.Clear();
                    for (int i = 9; i >= 0; i--) undoStack.Push(arr[i]);
                }
            }
            if (modeIdx == 93 && gun != null && gun.ActiveMode != GunMode.Off)
                gun.ActiveMode = GunMode.Off;
            bridge.Mode = modeIdx;
            bridge.ClearConflictingMovementForModeSwitch();
            bridge.PushStateImmediate();
        }

        private void PerformUndo()
        {
            if (undoStack.Count == 0)
            {
                console?.ShowToast("Nothing to undo yet.", 1.5f);
                return;
            }
            var snap = undoStack.Pop();
            bridge.Mode = snap.Mode;
            bridge.ClearConflictingMovementForModeSwitch();
            bridge.FormationControlMode = snap.ControlMode;
            bridge.ActiveEmote = snap.ActiveEmote;
            bridge.ColorMode = snap.ColorMode;
            bridge.CopyMovement = snap.CopyMovement;
            bridge.FreezeBots = snap.FreezeBots;
            bridge.PushStateImmediate();
            console?.ShowToast($"Restored: {snap.Label}", 1.8f);
        }

        private DropdownSpec CreateMirrorDelayDropdownSpec() => new DropdownSpec
        {
            Title = "Mirror delay preset",
            GetOptions = () => BotBridgeClient.MirrorDelayPresetLabels,
            GetSelectedIndex = () => Mathf.Clamp(bridge.MirrorDelayPreset, 0, BotBridgeClient.MirrorDelayPresetLabels.Length - 1),
            OnSelectIndex = idx => { bridge.ApplyMirrorDelayPreset(idx); SaveAllConfig(); }
        };

        private DropdownSpec CreateHeightDropdownSpec() => new DropdownSpec
        {
            Title = "Orbit & air height offset",
            GetOptions = () => BotBridgeClient.HeightLabels,
            GetSelectedIndex = () => bridge.GetHeightPresetIndex(),
            OnSelectIndex = idx =>
            {
                bridge.OrbitYOffset = BotBridgeClient.HeightPresets[Mathf.Clamp(idx, 0, BotBridgeClient.HeightPresets.Length - 1)];
                SaveAllConfig();
                bridge.PushStateImmediate();
            }
        };

        // Visual Styling & Rendering Refresh

        private void ApplyThemeColors()
        {
            radarHud?.ApplyTheme();
            pipCamera?.ApplyTheme();
            miniHud?.ApplyTheme();
            int rWin = config.ResolveRadius(16);
            int rCard = config.ResolveRadius(10);
            int rPill = config.ResolveRadius(8);
            float outThick = config.GetOutlineThicknessPx();
            bool showOut = config.WindowOutlineEnabled;
            Color outCol = config.GetWindowOutlineColor();
            int dFont = config.GetTextSizeDelta();

            Sprite panelSp = MenuSprites.GetThemePanelSprite(config.ThemeIndex, rWin);
            Sprite winBdrSp = MenuSprites.GetRoundBorder(rWin, outThick);
            Sprite cardSp = MenuSprites.GetRoundFill(rCard);
            Sprite pillSp = MenuSprites.GetRoundFill(rPill);
            Sprite pillBdrSp = MenuSprites.GetRoundBorder(rPill, 1.0f);
            Color panelTint = config.GetWindowImageTint();
            Color winFill = config.GetWindowFillColor();
            Color recFill = config.GetRecessedBgColor();
            Color hair = config.GetRecessedHairlineColor(false);
            if (windowBg != null) { windowBg.sprite = panelSp; windowBg.type = Image.Type.Sliced; windowBg.color = panelTint; }
            ApplyBackdropVisuals();
            if (windowBorder != null) { windowBorder.enabled = showOut; if (showOut) { windowBorder.sprite = winBdrSp; windowBorder.type = Image.Type.Sliced; windowBorder.color = outCol; } }
            if (sidebarBg != null) { sidebarBg.sprite = cardSp; sidebarBg.type = Image.Type.Sliced; sidebarBg.color = new Color(recFill.r, recFill.g, recFill.b, Mathf.Min(1f, config.GetPanelAlpha() * 0.72f)); }
            if (footerHintText != null) footerHintText.color = config.GetMutedTextColor();
            if (dropdownBg != null) { dropdownBg.sprite = panelSp; dropdownBg.type = Image.Type.Sliced; dropdownBg.color = panelTint; }
            if (dropdownBorder != null) { dropdownBorder.enabled = showOut; if (showOut) { dropdownBorder.sprite = winBdrSp; dropdownBorder.type = Image.Type.Sliced; dropdownBorder.color = outCol; } }
            if (dropdownTitleText != null) dropdownTitleText.color = config.GetPrimaryTextColor();
            if (keyboardBg != null) { keyboardBg.sprite = panelSp; keyboardBg.type = Image.Type.Sliced; keyboardBg.color = panelTint; }
            if (keyboardBorder != null) { keyboardBorder.enabled = showOut; if (showOut) { keyboardBorder.sprite = winBdrSp; keyboardBorder.type = Image.Type.Sliced; keyboardBorder.color = outCol; } }
            if (keyboardTitleText != null) keyboardTitleText.color = config.GetPrimaryTextColor();
            if (keyboardPreviewBg != null) { keyboardPreviewBg.sprite = pillSp; keyboardPreviewBg.type = Image.Type.Sliced; keyboardPreviewBg.color = recFill; }
            if (keyboardPreviewBorder != null) { keyboardPreviewBorder.sprite = pillBdrSp; keyboardPreviewBorder.type = Image.Type.Sliced; keyboardPreviewBorder.color = hair; }
            if (keyboardHintText != null) keyboardHintText.color = config.GetMutedTextColor();
            if (searchBg != null) { searchBg.sprite = pillSp; searchBg.type = Image.Type.Sliced; }
            if (searchBorder != null) { searchBorder.sprite = pillBdrSp; searchBorder.type = Image.Type.Sliced; }
            if (popOutBtnBg != null) { popOutBtnBg.sprite = pillSp; popOutBtnBg.type = Image.Type.Sliced; }
            if (statusPillBg != null) { statusPillBg.sprite = pillSp; statusPillBg.type = Image.Type.Sliced; }
            if (setupGearBg != null) { setupGearBg.sprite = pillSp; setupGearBg.type = Image.Type.Sliced; }
            if (setupGearBorder != null) { setupGearBorder.sprite = pillBdrSp; setupGearBorder.type = Image.Type.Sliced; }
            if (showAllBg != null) { showAllBg.sprite = pillSp; showAllBg.type = Image.Type.Sliced; }
            if (scrollTopBg != null) { scrollTopBg.sprite = pillSp; scrollTopBg.type = Image.Type.Sliced; }
            if (scrollBotBg != null) { scrollBotBg.sprite = pillSp; scrollBotBg.type = Image.Type.Sliced; }
            if (scrollPgUpBg != null) { scrollPgUpBg.sprite = pillSp; scrollPgUpBg.type = Image.Type.Sliced; }
            if (scrollPgDnBg != null) { scrollPgDnBg.sprite = pillSp; scrollPgDnBg.type = Image.Type.Sliced; }
            for (int i = 0; i < sidebarBtns.Count; i++)
            {
                if (sidebarBtns[i].Bg != null) { sidebarBtns[i].Bg.sprite = pillSp; sidebarBtns[i].Bg.type = Image.Type.Sliced; }
                if (sidebarBtns[i].Label != null) sidebarBtns[i].Label.fontSize = 11 + Math.Min(1, dFont);
            }
            for (int i = 0; i < chipBtns.Count; i++)
                if (chipBtns[i].Bg != null) { chipBtns[i].Bg.sprite = pillSp; chipBtns[i].Bg.type = Image.Type.Sliced; }
            for (int i = 0; i < cardRows.Count; i++)
            {
                var r = cardRows[i];
                if (r.Bg != null) { r.Bg.sprite = cardSp; r.Bg.type = Image.Type.Sliced; }
                if (r.AvatarBg != null) { r.AvatarBg.sprite = pillSp; r.AvatarBg.type = Image.Type.Sliced; }
                if (r.CatBg != null) { r.CatBg.sprite = pillSp; r.CatBg.type = Image.Type.Sliced; }
                if (r.TitleText != null) r.TitleText.fontSize = 14 + dFont;
                if (r.StatusText != null) r.StatusText.fontSize = 11 + dFont;
            }
            for (int i = 0; i < dropdownRows.Count; i++)
            {
                if (dropdownRows[i].Bg != null) { dropdownRows[i].Bg.sprite = cardSp; dropdownRows[i].Bg.type = Image.Type.Sliced; }
                if (dropdownRows[i].Label != null) dropdownRows[i].Label.fontSize = 13 + dFont;
            }
            for (int i = 0; i < keyboardKeys.Count; i++)
                if (keyboardKeys[i].Bg != null) { keyboardKeys[i].Bg.sprite = pillSp; keyboardKeys[i].Bg.type = Image.Type.Sliced; }
            if (scrollTrackRect != null)
            {
                var trImg = scrollTrackRect.GetComponent<Image>();
                if (trImg != null)
                    trImg.color = config.IsLightTheme ? new Color(0.12f, 0.10f, 0.08f, 0.10f) : new Color(0.95f, 0.94f, 0.97f, 0.08f);
            }
            if (worldBackingCube != null)
            {
                var r = worldBackingCube.GetComponent<Renderer>();
                if (r != null) r.material.color = new Color(winFill.r * 0.86f, winFill.g * 0.86f, winFill.b * 0.86f, 1f);
            }
            if (keyboardBackCube != null)
            {
                var r = keyboardBackCube.GetComponent<Renderer>();
                if (r != null) r.material.color = new Color(winFill.r * 0.86f, winFill.g * 0.86f, winFill.b * 0.86f, 1f);
            }
            if (backsideBg != null)
            {
                backsideBg.sprite = panelSp;
                backsideBg.type = Image.Type.Sliced;
                backsideBg.color = config.IsMaterialTheme
                    ? new Color(0.92f, 0.92f, 0.92f, 1f)
                    : new Color(winFill.r * 0.92f, winFill.g * 0.92f, winFill.b * 0.92f, 1f);
            }
            if (backsideBorder != null) { backsideBorder.enabled = showOut; if (showOut) { backsideBorder.sprite = winBdrSp; backsideBorder.type = Image.Type.Sliced; backsideBorder.color = outCol; } }
            if (backsideAccentBar != null) backsideAccentBar.color = config.GetAccentColor();
            if (backsideTitle != null) backsideTitle.color = config.GetPrimaryTextColor();
            if (backsideSub != null) backsideSub.color = config.GetMutedTextColor();
            ApplyInlineDrawerTheme();
            ApplyArcWindowsTheme();
        }

        private void RefreshVisuals()
        {
            RefreshSidebarLayout();
            Color acc = config.GetAccentColor();
            Color accContrast = config.GetAccentContrastTextColor();
            Color pri = config.GetPrimaryTextColor();
            Color sec = config.GetSecondaryTextColor();
            Color mut = config.GetMutedTextColor();
            bool isLight = config.IsLightTheme;
            Color subtleFill = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.08f) : new Color(0.95f, 0.94f, 0.97f, 0.06f);
            Color subtleIcon = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.36f) : new Color(0.95f, 0.94f, 0.97f, 0.28f);
            Color subtleIconHov = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.72f) : new Color(0.95f, 0.94f, 0.97f, 0.85f);
            Color subtleIconDim = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.48f) : new Color(0.95f, 0.94f, 0.97f, 0.48f);
            Color trackOff = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.20f) : new Color(0.95f, 0.94f, 0.97f, 0.16f);
            Color knobOff = isLight ? new Color(0.99f, 0.98f, 0.96f, 0.98f) : new Color(0.95f, 0.94f, 0.97f, 0.88f);

            if (config.IsRainbowAnimated) ApplyThemeColors();

            // Sidebar tabs + quiet count badge
            int activeBotCount = (bridge.Summoned ? 1 : 0) + (bridge.CopyMovement ? 1 : 0) + (bridge.FreezeBots ? 1 : 0) + (gun.ActiveMode != GunMode.Off ? 1 : 0);
            int activePoseCount = (bridge.BodyPoseMode != 0 ? 1 : 0) + (bridge.HeadPoseMode != 0 ? 1 : 0) + (bridge.RigPosePreset != 0 ? 1 : 0) + (bridge.HandGesture != 0 ? 1 : 0) + (bridge.OwlStareMode != 0 ? 1 : 0);
            int emoteBadge = bridge.ActiveEmote >= 0 ? 1 : 0;

            for (int i = 0; i < sidebarBtns.Count; i++)
            {
                var sb = sidebarBtns[i];
                bool isSel = sb.Tab == activeTab;
                string sideId = GetIndexedId(SideIds, i, "side_");
                bool isHov = hoveredId == sideId;
                bool isFlash = IsFlashing(sideId);
                Color fill = config.GetPillBgColor(isSel || isFlash, isHov);
                if (isFlash) fill = Color.Lerp(fill, acc, 0.25f);
                sb.Bg.color = (isSel || isHov || isFlash) ? fill : Color.clear;
                if (sb.Border != null) sb.Border.enabled = false;
                bool isPoppedTab = config.ShowRightPopoutWindow && config.RightPopoutTab == (int)sb.Tab;
                sb.Label.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
                sb.Label.color = (isSel || isFlash) ? acc : (isPoppedTab ? pri : (isHov ? pri : sec));
                SetText(sb.Label, GetTabShortLabel(sb.Tab));

                int bc = sb.Tab == SidebarTab.Bots ? activeBotCount : (sb.Tab == SidebarTab.Poses ? activePoseCount : (sb.Tab == SidebarTab.Emotes ? emoteBadge : 0));
                bool isAdminTab = sb.Tab == SidebarTab.Admin;
                bool isBetaTab = sb.Tab == SidebarTab.Beta;
                bool showB = isAdminTab || isBetaTab || bc > 0;
                sb.BadgeBg.enabled = showB;
                sb.BadgeText.enabled = showB;
                if (showB)
                {
                    sb.BadgeBg.color = (isAdminTab && BananaConsole.IsLocalSuperAdmin) || isBetaTab
                        ? MenuConfig.CyberGold
                        : acc;
                    sb.BadgeText.color = (isAdminTab && BananaConsole.IsLocalSuperAdmin) || isBetaTab
                        ? new Color(0.08f, 0.07f, 0.12f, 1f)
                        : accContrast;
                    SetText(sb.BadgeText, isAdminTab
                        ? (BananaConsole.IsLocalOwnerAdmin ? "O" : (BananaConsole.IsLocalSuperAdmin ? "S" : "A"))
                        : (isBetaTab ? "B" : (bc > 9 ? "9+" : bc.ToString())));
                }
            }

            // Search bar (recessed box with quiet neutral hairline)
            bool sFlash = IsFlashing("search");
            bool barActive = searchFocused || ttsInputFocused;
            searchBg.color = config.GetRecessedBgColor();
            if (searchBorder != null)
            {
                searchBorder.enabled = true;
                searchBorder.color = config.GetRecessedHairlineColor(barActive || sFlash);
            }
            if (ttsInputFocused)
            {
                bool hasT = !string.IsNullOrEmpty(ttsInputText);
                string displayTts = ttsInputText.Length > 52
                    ? "..." + ttsInputText.Substring(ttsInputText.Length - 50)
                    : ttsInputText;
                SetText(searchText, hasT ? $"TTS: {displayTts}|" : "Type a TTS message, press Enter to send");
                searchText.color = hasT ? acc : pri;
                searchClearText.color = pri;
            }
            else
            {
                bool hasQ = !string.IsNullOrEmpty(searchQuery);
                string placeholder = activeTab == SidebarTab.Emotes
                    ? $"Search {bridge.GetTotalEmoteCount()} emotes"
                    : (activeTab == SidebarTab.Sounds ? $"Search {bridge.GetSoundboardCount()} sounds" : "Search features");
                SetText(searchText, hasQ ? (searchFocused ? searchQuery + "|" : searchQuery) : (searchFocused ? "|" : placeholder));
                searchText.color = (hasQ || searchFocused) ? pri : mut;
                searchClearText.color = hasQ ? pri : new Color(mut.r, mut.g, mut.b, 0.45f);
            }

            // Pop Out Tab button
            if (popOutBtnBg != null)
            {
                bool activePopped = config.ShowRightPopoutWindow && config.RightPopoutTab == (int)activeTab;
                bool pHov = hoveredId == "popout_btn";
                bool pFlash = IsFlashing("popout_btn");
                Color pBg = config.GetPillBgColor(activePopped || pFlash, pHov);
                if (pFlash) pBg = Color.Lerp(pBg, acc, 0.25f);
                popOutBtnBg.color = pBg;
                if (popOutBtnBorder != null) popOutBtnBorder.enabled = false;
                if (popOutBtnText != null)
                {
                    popOutBtnText.fontStyle = activePopped ? FontStyle.Bold : FontStyle.Normal;
                    SetText(popOutBtnText, activePopped ? "Popped" : "Pop Out Tab");
                    popOutBtnText.color = (activePopped || pFlash) ? acc : (pHov ? pri : sec);
                }
            }

            // Status pill
            bool linked = bridge.ConnectedClientCount > 0;
            bool stFlash = IsFlashing("status");
            Color stBg = config.GetPillBgColor(stFlash, hoveredId == "status");
            if (stFlash) stBg = Color.Lerp(stBg, acc, 0.25f);
            statusPillBg.color = stBg;
            if (statusPillBorder != null) statusPillBorder.enabled = false;
            statusDot.color = linked ? acc : new Color(0.58f, 0.56f, 0.66f, 0.75f);
            float liveSc = BotBridgeClient.GetLocalPlayerScale();
            string scTag = "";
            if (Mathf.Abs(liveSc - 1f) > 0.04f && bridge.BotTrainShrink)
                scTag = $" · {liveSc:0.00}x · Tiny";
            else if (Mathf.Abs(liveSc - 1f) > 0.04f)
                scTag = $" · {liveSc:0.00}x";
            else if (bridge.BotTrainShrink)
                scTag = " · Tiny";
            SetText(statusPillText, (linked ? $"Linked ({bridge.EngineJoinedCount}/{bridge.EngineTotalBots})" : "Offline") + scTag);
            statusPillText.color = linked ? pri : mut;

            // Setup gear icon button (top right)
            if (setupGearBg != null)
            {
                bool isSetup = activeTab == SidebarTab.Setup;
                bool gHov = hoveredId == "setup_gear";
                bool gFlash = IsFlashing("setup_gear");
                Color gBg = config.GetPillBgColor(isSetup || gFlash, gHov);
                if (gFlash) gBg = Color.Lerp(gBg, acc, 0.25f);
                setupGearBg.color = gBg;
                if (setupGearBorder != null) setupGearBorder.enabled = false;
                if (setupGearIcon != null)
                    setupGearIcon.color = (isSetup || gFlash) ? acc : (gHov ? pri : sec);
            }

            // Filter chips
            for (int i = 0; i < chipBtns.Count; i++)
            {
                if (!chipBtns[i].Rect.gameObject.activeSelf) continue;
                bool isSel = i == activeFilterIdx;
                string chipId = GetIndexedId(ChipIds, i, "chip_");
                bool isHov = hoveredId == chipId;
                bool isFlash = IsFlashing(chipId);
                Color cBg = config.GetPillBgColor(isSel || isFlash, isHov);
                if (isFlash) cBg = Color.Lerp(cBg, acc, 0.25f);
                chipBtns[i].Bg.color = (isSel || isHov || isFlash) ? cBg : new Color(cBg.r, cBg.g, cBg.b, cBg.a * 0.65f);
                if (chipBtns[i].Border != null) chipBtns[i].Border.enabled = false;
                chipBtns[i].Label.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
                chipBtns[i].Label.color = (isSel || isFlash) ? acc : (isHov ? pri : sec);
            }

            // Section header
            string chipTitle = currentChipLabels.Length > activeFilterIdx ? currentChipLabels[activeFilterIdx].Split(' ')[0] : "All";
            string noun = (activeTab == SidebarTab.Emotes || activeTab == SidebarTab.Sounds) ? "items" : "features";
            if (config.IsOutlineRainbowAnimated)
            {
                Color rbOut = config.GetWindowOutlineColor();
                if (windowBorder != null && windowBorder.enabled) windowBorder.color = rbOut;
                if (backsideBorder != null && backsideBorder.enabled) backsideBorder.color = rbOut;
                if (dropdownBorder != null && dropdownBorder.enabled) dropdownBorder.color = rbOut;
                if (keyboardBorder != null && keyboardBorder.enabled) keyboardBorder.color = rbOut;
                if (leftWingBorder != null && leftWingBorder.enabled) leftWingBorder.color = rbOut;
                if (rightWingBorder != null && rightWingBorder.enabled) rightWingBorder.color = rbOut;
                if (leftWingBackBorder != null && leftWingBackBorder.enabled) leftWingBackBorder.color = rbOut;
                if (rightWingBackBorder != null && rightWingBackBorder.enabled) rightWingBackBorder.color = rbOut;
            }
            string rangeSuffix = currentFiltered.Count > VisibleCards
                ? $"  ·  {listScrollOffset + 1}-{Math.Min(currentFiltered.Count, listScrollOffset + VisibleCards)} / {currentFiltered.Count}"
                : "";
            SetText(sectionTitleText, $"{chipTitle}  {currentFiltered.Count} {noun}{rangeSuffix}");
            sectionTitleText.color = pri;

            bool stopMode = (activeTab == SidebarTab.Emotes && bridge.ActiveEmote >= 0) ||
                            (activeTab == SidebarTab.Sounds && !string.IsNullOrEmpty(bridge.SoundboardNowPlaying));
            bool saFlash = IsFlashing("showall");
            Color saBg = config.GetPillBgColor(stopMode || saFlash, hoveredId == "showall");
            if (saFlash) saBg = Color.Lerp(saBg, acc, 0.25f);
            showAllBg.color = saBg;
            if (showAllBorder != null) showAllBorder.enabled = false;
            if (footerHintText != null)
            {
                SetText(footerHintText, isPcMode
                    ? $"Scroll: Wheel  ·  {BananaKeybinds.GetDisplayLabel(BindAction.OpenPcMenu)}: Menu  ·  {BananaKeybinds.GetDisplayLabel(BindAction.OpenKeybindsPage)}: Keybinds"
                    : "Right stick: Scroll  ·  Grip: Move  ·  Trigger: Click  ·  Stick: Drive");
                footerHintText.color = mut;
            }
            showAllText.fontStyle = stopMode ? FontStyle.Bold : FontStyle.Normal;
            SetText(showAllText, stopMode ? (activeTab == SidebarTab.Sounds ? "Stop Sound" : "Stop Emote") : "Show All");
            showAllText.color = (stopMode || saFlash) ? acc : pri;

            int listMaxOff = Math.Max(0, currentFiltered.Count - VisibleCards);
            if (scrollPgUpBg != null)
            {
                bool pguFlash = IsFlashing("scroll_pgup");
                bool canUp = listScrollOffset > 0;
                Color ub = config.GetPillBgColor(pguFlash, hoveredId == "scroll_pgup");
                if (pguFlash) ub = Color.Lerp(ub, acc, 0.25f);
                scrollPgUpBg.color = canUp ? ub : new Color(ub.r, ub.g, ub.b, ub.a * 0.45f);
                if (scrollPgUpText != null) scrollPgUpText.color = canUp ? pri : mut;
            }
            if (scrollPgDnBg != null)
            {
                bool pgdFlash = IsFlashing("scroll_pgdn");
                bool canDn = listScrollOffset < listMaxOff;
                Color db = config.GetPillBgColor(pgdFlash, hoveredId == "scroll_pgdn");
                if (pgdFlash) db = Color.Lerp(db, acc, 0.25f);
                scrollPgDnBg.color = canDn ? db : new Color(db.r, db.g, db.b, db.a * 0.45f);
                if (scrollPgDnText != null) scrollPgDnText.color = canDn ? pri : mut;
            }
            if (scrollTopBg != null)
            {
                bool tFlash = IsFlashing("scroll_top");
                bool canTop = listScrollOffset > 0;
                Color tb = config.GetPillBgColor(tFlash, hoveredId == "scroll_top");
                if (tFlash) tb = Color.Lerp(tb, acc, 0.25f);
                scrollTopBg.color = canTop ? tb : new Color(tb.r, tb.g, tb.b, tb.a * 0.45f);
                if (scrollTopBorder != null) scrollTopBorder.enabled = false;
                if (scrollTopText != null) scrollTopText.color = canTop ? pri : mut;
            }
            if (scrollBotBg != null)
            {
                bool bFlash = IsFlashing("scroll_bot");
                bool canBot = listScrollOffset < listMaxOff;
                Color bb = config.GetPillBgColor(bFlash, hoveredId == "scroll_bot");
                if (bFlash) bb = Color.Lerp(bb, acc, 0.25f);
                scrollBotBg.color = canBot ? bb : new Color(bb.r, bb.g, bb.b, bb.a * 0.45f);
                if (scrollBotBorder != null) scrollBotBorder.enabled = false;
                if (scrollBotText != null) scrollBotText.color = canBot ? pri : mut;
            }

            // Cards (aligned fixed columns, zero borders, crisp plum-slate surface steps)
            for (int i = 0; i < VisibleCards; i++)
            {
                var row = cardRows[i];
                int dataIdx = listScrollOffset + i;
                bool visible = dataIdx >= 0 && dataIdx < currentFiltered.Count;
                if (row.Root.activeSelf != visible) row.Root.SetActive(visible);
                if (!visible) { row.Bound = null; continue; }

                var item = currentFiltered[dataIdx];
                row.Bound = item;
                bool on = item.IsToggle && item.IsOn != null && item.IsOn();
                bool hov = hoveredId == GetIndexedId(CardIds, i, "card_");
                bool flash = IsFlashing(item.Id);

                Color cardBg = config.GetCardBgColor(on || flash, hov);
                if (flash) cardBg = Color.Lerp(cardBg, acc, 0.22f);
                row.Bg.color = cardBg;
                if (row.Border != null) row.Border.enabled = false;

                if (on || flash)
                {
                    row.AvatarBg.color = acc;
                    row.AvatarText.color = accContrast;
                }
                else
                {
                    row.AvatarBg.color = config.GetCardAvatarColor(item.Category);
                    string catLow = (item.Category ?? "").ToLowerInvariant();
                    bool isGoldCat = catLow.Contains("admin") || catLow.Contains("super") || catLow.Contains("server") ||
                                     catLow.Contains("world") || catLow.Contains("users") || catLow.Contains("fx");
                    row.AvatarText.color = isGoldCat ? accContrast : sec;
                }
                SetText(row.AvatarText, item.Initial ?? "B");

                SetText(row.TitleText, item.Title ?? "");
                row.TitleText.color = pri;

                string catStr = item.Category ?? "";
                bool showCat = !string.IsNullOrEmpty(catStr);
                if (row.CatBg.gameObject.activeSelf != showCat) row.CatBg.gameObject.SetActive(showCat);
                if (showCat)
                {
                    row.CatBg.color = subtleFill;
                    SetText(row.CatText, catStr);
                    row.CatText.color = mut;
                }

                string st = item.StatusText != null ? item.StatusText() : "";
                SetText(row.StatusText, st);
                row.StatusText.color = st.Contains("Waiting") ? acc : mut;

                bool fav = item.CanFavorite && config.IsFavorite(item.Id);
                row.StarText.enabled = item.CanFavorite;
                if (item.CanFavorite)
                    row.StarText.color = fav ? acc : subtleIcon;

                bool hasOpt = item.DropdownFactory != null || item.InlineDrawerFactory != null;
                row.OptText.enabled = hasOpt;
                if (hasOpt)
                {
                    bool isExp = item.InlineDrawerFactory != null && string.Equals(expandedFeatureId, item.Id, StringComparison.Ordinal);
                    row.OptText.color = isExp ? acc : (hov ? subtleIconHov : subtleIconDim);
                }

                if (item.IsToggle)
                {
                    row.ToggleKnob.enabled = true;
                    row.ActionPillText.enabled = false;
                    row.ToggleTrack.color = on ? acc : trackOff;
                    row.ToggleKnob.color = on ? accContrast : knobOff;
                    Vector2 targetKnob = new Vector2(on ? 11f : -11f, 0f);
                    row.ToggleKnob.rectTransform.anchoredPosition = Vector2.Lerp(row.ToggleKnob.rectTransform.anchoredPosition, targetKnob, Time.deltaTime * 18f);
                }
                else
                {
                    row.ToggleKnob.enabled = false;
                    row.ActionPillText.enabled = true;
                    row.ToggleTrack.color = config.GetPillBgColor(false, hov);
                    row.ActionPillText.fontStyle = FontStyle.Normal;
                    row.ActionPillText.text = item.ActionLabel != null ? item.ActionLabel() : "Go";
                    row.ActionPillText.color = pri;
                }
            }

            // Scrollbar thumb (quiet neutral)
            bool canScroll = currentFiltered.Count > VisibleCards;
            scrollTrackRect.gameObject.SetActive(canScroll);
            if (canScroll)
            {
                float trackH = scrollTrackRect.sizeDelta.y;
                float frac = VisibleCards / (float)currentFiltered.Count;
                float thumbH = Mathf.Clamp(trackH * frac, 34f, trackH);
                float maxOff = currentFiltered.Count - VisibleCards;
                float posFrac = maxOff > 0 ? listScrollOffset / maxOff : 0f;
                float y = (trackH - thumbH) * 0.5f - posFrac * (trackH - thumbH);
                scrollThumb.rectTransform.sizeDelta = new Vector2(3f, thumbH);
                scrollThumb.rectTransform.anchoredPosition = new Vector2(0f, y);
                scrollThumb.color = isLight ? new Color(0.12f, 0.10f, 0.08f, 0.28f) : new Color(0.95f, 0.94f, 0.97f, 0.28f);
            }

            // Dropdown overlay
            if (activeDropdown != null && dropdownRoot != null && dropdownRoot.activeSelf)
            {
                dropdownTitleText.text = activeDropdown.Title ?? "Select";
                dropdownCloseBg.color = config.GetPillBgColor(false, hoveredId == "drop_close");
                dropdownCloseText.color = pri;
                if (dropdownTopBg != null)
                {
                    dropdownTopBg.color = config.GetPillBgColor(IsFlashing("drop_top"), hoveredId == "drop_top");
                    dropdownTopText.color = dropdownScrollOffset > 0 ? pri : mut;
                }
                if (dropdownBotBg != null)
                {
                    string[] dOptCheck = activeDropdown.GetOptions != null ? activeDropdown.GetOptions() : Array.Empty<string>();
                    int dMax = Math.Max(0, dOptCheck.Length - VisibleDropSlots);
                    dropdownBotBg.color = config.GetPillBgColor(IsFlashing("drop_bot"), hoveredId == "drop_bot");
                    dropdownBotText.color = dropdownScrollOffset < dMax ? pri : mut;
                }
                string[] opts = activeDropdown.GetOptions != null ? activeDropdown.GetOptions() : Array.Empty<string>();
                int sel = activeDropdown.GetSelectedIndex != null ? activeDropdown.GetSelectedIndex() : -1;
                for (int i = 0; i < dropdownRows.Count; i++)
                {
                    var dr = dropdownRows[i];
                    int idx = dropdownScrollOffset + i;
                    bool vis = idx >= 0 && idx < opts.Length;
                    if (dr.Root.activeSelf != vis) dr.Root.SetActive(vis);
                    if (!vis) continue;
                    bool isSel = idx == sel;
                    string dropId = GetIndexedId(DropIds, i, "drop_");
                    bool isHov = hoveredId == dropId;
                    bool isFlash = IsFlashing(dropId);
                    Color dBg = config.GetCardBgColor(isSel || isFlash, isHov);
                    if (isFlash) dBg = Color.Lerp(dBg, acc, 0.22f);
                    dr.Bg.color = dBg;
                    if (dr.Border != null) dr.Border.enabled = false;
                    Color? sw = activeDropdown.GetOptionSwatch != null ? activeDropdown.GetOptionSwatch(idx) : null;
                    Color? swAcc = activeDropdown.GetOptionAccentSwatch != null ? activeDropdown.GetOptionAccentSwatch(idx) : null;
                    bool showSw = sw.HasValue;
                    if (dr.SwatchBg != null)
                    {
                        if (dr.SwatchBg.gameObject.activeSelf != showSw) dr.SwatchBg.gameObject.SetActive(showSw);
                        if (showSw) dr.SwatchBg.color = sw.Value;
                    }
                    if (dr.SwatchAccent != null)
                    {
                        bool showAcc = showSw && swAcc.HasValue;
                        if (dr.SwatchAccent.gameObject.activeSelf != showAcc) dr.SwatchAccent.gameObject.SetActive(showAcc);
                        if (showAcc) dr.SwatchAccent.color = swAcc.Value;
                    }
                    dr.Label.rectTransform.anchoredPosition = showSw ? new Vector2(36f, 0f) : new Vector2(8f, 0f);
                    SetText(dr.Label, isSel ? $"•  {opts[idx]}" : opts[idx]);
                    dr.Label.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
                    dr.Label.color = (isSel || isFlash) ? acc : pri;
                }
            }

            // Virtual keyboard overlay
            RefreshKeyboardVisuals(acc, pri, mut);

            RefreshInlineDrawerLayoutAndVisuals(acc, pri, mut);
            RefreshArcWindowsVisuals();
        }

        private void RefreshKeyboardVisuals(Color acc, Color pri, Color mut)
        {
            if (activeKeyboard == null || keyboardRoot == null || !keyboardRoot.activeSelf) return;

            SetText(keyboardTitleText, activeKeyboard.Title ?? "Keyboard");
            bool closeHov = hoveredId == "kb_close" || leftKbHoverId == "kb_close" || rightKbHoverId == "kb_close";
            keyboardCloseBg.color = config.GetPillBgColor(IsFlashing("kb_close"), closeHov);
            keyboardCloseText.color = pri;

            bool showCaret = ((int)(Time.realtimeSinceStartup * 2.2f) % 2) == 0;
            if (keyboardText.Length > 0)
            {
                string tail = keyboardText.Length > 60
                    ? "..." + keyboardText.Substring(keyboardText.Length - 57)
                    : keyboardText;
                SetText(keyboardPreviewText, showCaret ? tail + "|" : tail);
                keyboardPreviewText.color = pri;
            }
            else if (Time.realtimeSinceStartup < keyboardLastSentUntil && !string.IsNullOrEmpty(keyboardLastSentNote))
            {
                SetText(keyboardPreviewText, keyboardLastSentNote);
                keyboardPreviewText.color = acc;
            }
            else
            {
                string ph = activeKeyboard.Placeholder ?? "Type a message";
                SetText(keyboardPreviewText, showCaret ? "|  " + ph : ph);
                keyboardPreviewText.color = mut;
            }

            SetText(keyboardCountText, $"{keyboardText.Length}/{activeKeyboard.MaxLength}");
            keyboardCountText.color = mut;

            for (int i = 0; i < keyboardKeys.Count; i++)
            {
                var k = keyboardKeys[i];
                if (!k.Root.activeSelf) continue;
                bool isHov = hoveredId == k.Id || leftKbHoverId == k.Id || rightKbHoverId == k.Id;
                bool isFlash = IsFlashing(k.Id);
                bool isSubmit = k.Kind == KeyKind.Submit;
                bool isShiftOn = k.Kind == KeyKind.Shift && keyboardShift;
                bool isDanger = k.Kind == KeyKind.StopTts || k.Kind == KeyKind.Clear;

                if (k.Kind == KeyKind.Char)
                    k.Label.text = (keyboardShift && !string.IsNullOrEmpty(k.ShiftText)) ? k.ShiftText : k.NormalText;

                Color fill;
                if (isSubmit)
                {
                    fill = isFlash ? Color.Lerp(acc, Color.white, 0.25f) : (isHov ? Color.Lerp(acc, Color.white, 0.12f) : acc);
                }
                else if (isShiftOn)
                {
                    fill = config.GetCardBgColor(true, isHov);
                }
                else if (isDanger)
                {
                    Color dangerFill = new Color(0.36f, 0.17f, 0.22f, 0.90f);
                    fill = isFlash ? Color.Lerp(dangerFill, new Color(0.65f, 0.28f, 0.34f, 1f), 0.5f) : (isHov ? Color.Lerp(dangerFill, Color.white, 0.10f) : dangerFill);
                }
                else
                {
                    fill = config.GetCardBgColor(isFlash, isHov);
                    if (isFlash) fill = Color.Lerp(fill, acc, 0.22f);
                }
                k.Bg.color = fill;
                if (k.Border != null) k.Border.enabled = false;
                if (isSubmit)
                    k.Label.color = config.GetAccentContrastTextColor();
                else if (isShiftOn || isFlash)
                    k.Label.color = acc;
                else if (isDanger)
                    k.Label.color = new Color(0.95f, 0.80f, 0.82f, 1f);
                else
                    k.Label.color = pri;
            }
        }

        private static GameObject CreateUiObject(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
            return go;
        }

        private Text CreateText(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size, string content, int fontSize, FontStyle style, TextAnchor align)
        {
            var go = CreateUiObject(name, parent, anchoredPos, size);
            var txt = go.AddComponent<Text>();
            txt.font = uiFont;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.text = content;
            txt.color = Color.white;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            return txt;
        }

        private void ApplyBackdropVisuals()
        {
            int rWin = config.ResolveRadius(16);
            Color tint = config.GetBackdropTint();
            if (windowBackdropImg != null)
            {
                if (config.BackdropEnabled && !string.IsNullOrEmpty(config.BackdropFileName))
                {
                    var sp = MenuBackdropManager.GetBackdropSprite(baseDir, config.BackdropFileName, (int)CanvasW, (int)CanvasH, rWin, config.BackdropBlur, "main");
                    if (sp != null)
                    {
                        windowBackdropImg.sprite = sp;
                        windowBackdropImg.color = tint;
                        windowBackdropImg.enabled = true;
                    }
                    else
                    {
                        windowBackdropImg.enabled = false;
                    }
                }
                else
                {
                    windowBackdropImg.enabled = false;
                }
            }
            ApplyArcWingBackdrop(rWin, tint);
        }

        private void OpenBackdropsFolderInExplorer()
        {
            try
            {
                string dir = MenuPaths.GetBackdropsFolder(baseDir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + dir + "\"")
                {
                    UseShellExecute = true
                });
                console?.ShowToast("Opened BananaBotMenu/Backdrops", 1.8f);
            }
            catch
            {
                console?.ShowToast("Folder: BananaBotMenu/Backdrops", 2.0f);
            }
        }

        private InlineDrawerSpec CreateBackdropInlineDrawer()
        {
            return new InlineDrawerSpec
            {
                Sliders = new[]
                {
                    new InlineSliderDef
                    {
                        Label = "Opacity",
                        Min = 0.05f,
                        Max = 1.00f,
                        Step = 0.05f,
                        Get = () => config.BackdropOpacity,
                        Set = v => { config.BackdropOpacity = Mathf.Clamp(v, 0.05f, 1.00f); config.Save(baseDir); ApplyBackdropVisuals(); },
                        Format = v => $"{Mathf.RoundToInt(v * 100f)}%"
                    },
                    new InlineSliderDef
                    {
                        Label = "Dim",
                        Min = 0.00f,
                        Max = 0.85f,
                        Step = 0.05f,
                        Get = () => config.BackdropDim,
                        Set = v => { config.BackdropDim = Mathf.Clamp(v, 0f, 0.85f); config.Save(baseDir); ApplyBackdropVisuals(); },
                        Format = v => $"{Mathf.RoundToInt(v * 100f)}%"
                    },
                    new InlineSliderDef
                    {
                        Label = "Blur",
                        Min = 0f,
                        Max = 4f,
                        Step = 1f,
                        Get = () => config.BackdropBlur,
                        Set = v =>
                        {
                            int nb = Mathf.Clamp(Mathf.RoundToInt(v), 0, MenuConfig.BackdropBlurLabels.Length - 1);
                            if (nb != config.BackdropBlur)
                            {
                                config.BackdropBlur = nb;
                                config.Save(baseDir);
                                ApplyBackdropVisuals();
                            }
                        },
                        Format = v => MenuConfig.BackdropBlurLabels[Mathf.Clamp(Mathf.RoundToInt(v), 0, MenuConfig.BackdropBlurLabels.Length - 1)]
                    }
                },
                Pills = new[]
                {
                    new InlineSubPillDef
                    {
                        Label = "Wings",
                        IsOn = () => config.BackdropOnWings,
                        OnClick = () => { config.BackdropOnWings = !config.BackdropOnWings; config.Save(baseDir); ApplyBackdropVisuals(); }
                    },
                    new InlineSubPillDef
                    {
                        Label = "Refresh",
                        IsOn = () => false,
                        OnClick = () => { MenuBackdropManager.ClearCache(); var files = MenuBackdropManager.ListBackdropFiles(baseDir); ApplyBackdropVisuals(); console?.ShowToast($"Found {files.Length} backdrop image(s)", 1.8f); }
                    },
                    new InlineSubPillDef
                    {
                        Label = "Folder",
                        IsOn = () => false,
                        OnClick = () => OpenBackdropsFolderInExplorer()
                    },
                    new InlineSubPillDef
                    {
                        Label = "Reset",
                        IsOn = () => false,
                        OnClick = () => { config.BackdropOpacity = 0.45f; config.BackdropDim = 0.40f; config.BackdropBlur = 1; config.BackdropOnWings = true; config.Save(baseDir); ApplyBackdropVisuals(); }
                    }
                }
            };
        }

        public void Dispose()
        {
            UnhookTextInput();
            RestoreCursorIfSaved();
            MenuBackdropManager.ClearCache();
            if (canvasObj != null) UnityEngine.Object.Destroy(canvasObj);
            if (keyboardRoot != null) UnityEngine.Object.Destroy(keyboardRoot);
            DisposeArcWindows();
            if (pokeLeft != null) UnityEngine.Object.Destroy(pokeLeft);
            if (pokeRight != null) UnityEngine.Object.Destroy(pokeRight);
            if (menuLaserDot != null) UnityEngine.Object.Destroy(menuLaserDot);
            if (menuLaserLine != null) UnityEngine.Object.Destroy(menuLaserLine.gameObject);
            if (sfxObj != null) UnityEngine.Object.Destroy(sfxObj);
            if (openPopClip != null) UnityEngine.Object.Destroy(openPopClip);
            if (closePopClip != null) UnityEngine.Object.Destroy(closePopClip);
            radarHud?.Dispose();
            pipCamera?.Dispose();
            miniHud?.Dispose();
            cinematicCam?.Dispose();
            if (qWheelObj != null) UnityEngine.Object.Destroy(qWheelObj);
        }

        // #34: Scene Presets Helper & #35: 8-Slice VR / PC Quick-Wheel Radial Menu

        private GameObject qWheelObj;
        private readonly Image[] qWheelBgs = new Image[8];
        private readonly Text[] qWheelLabels = new Text[8];
        private bool qWheelActive;
        private int qWheelSelected = -1;

        private static readonly string[] QuickWheelNames =
        {
            "Follow", "Orbit", "Helicopter", "Giant Mech",
            "Party Bus", "Freeze", "Dance", "Recall"
        };

        private ScenePreset CaptureScenePreset(string name) => new ScenePreset
        {
            Name = name,
            Mode = bridge.Mode,
            ControlMode = bridge.FormationControlMode,
            OrbitYOffset = bridge.OrbitYOffset,
            Radius = bridge.Radius,
            Emote = bridge.EmotePresetIdx,
            ColorMode = bridge.ColorMode,
            BotCount = bridge.BotCount,
            CustomColorR = bridge.CustomBotColor.r,
            CustomColorG = bridge.CustomBotColor.g,
            CustomColorB = bridge.CustomBotColor.b,
            AiListenEnabled = bridge.AiListenEnabled,
            AiListenMode = bridge.AiListenMode,
            Visualizer = bridge.VisualizerMode,
            VisualizerStrength = bridge.VisualizerStrength
        };

        private void ApplyScenePreset(int idx)
        {
            if (config.ScenePresets == null || idx < 0 || idx >= config.ScenePresets.Count) return;
            var sp = config.ScenePresets[idx];
            bridge.FormationControlMode = Mathf.Clamp(sp.ControlMode, 0, 1);
            bridge.OrbitYOffset = sp.OrbitYOffset;
            bridge.Radius = Mathf.Clamp(sp.Radius, 1, 15);
            bridge.ColorMode = sp.ColorMode;
            if (sp.BotCount >= 1 && sp.BotCount <= 20) bridge.BotCount = sp.BotCount;
            bridge.CustomBotColor = new Color(Mathf.Clamp01(sp.CustomColorR), Mathf.Clamp01(sp.CustomColorG), Mathf.Clamp01(sp.CustomColorB), 1f);
            bridge.AiListenEnabled = sp.AiListenEnabled;
            bridge.AiListenMode = Mathf.Clamp(sp.AiListenMode, 0, 2);
            bridge.VisualizerMode = Mathf.Clamp(sp.Visualizer, 0, 2);
            bridge.VisualizerEnabled = bridge.VisualizerMode > 0;
            if (sp.VisualizerStrength >= 1 && sp.VisualizerStrength <= 5) bridge.VisualizerStrength = sp.VisualizerStrength;
            if (sp.Emote >= 0) bridge.EmotePresetIdx = sp.Emote;
            SetMode(sp.Mode);
        }

        private void UpdateVrGestures()
        {
            if (config == null || !config.VrGesturesEnabled || bridge == null) return;
            float now = Time.realtimeSinceStartup;

            // PC fallback: Alt+G summon, Alt+T cycle target
            try
            {
                bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (alt && Input.GetKeyDown(KeyCode.G) && now >= nextClapSummonAt)
                {
                    nextClapSummonAt = now + 1.0f;
                    bridge.TeleportBotsToMe();
                    console?.ShowToast("Summoned bots", 1.5f);
                }
                if (alt && Input.GetKeyDown(KeyCode.T))
                {
                    bridge.CycleTargetNextPlayer();
                    console?.ShowToast($"Gesture Target: {bridge.TargetLabel}", 1.5f);
                }
            }
            catch { }

            if (isOpen && !isPcMode && draggingMenu) return;

            // VR Clap-to-Summon & Left Double-Grip target cycle
            try
            {
                if (GorillaTagger.Instance != null && GorillaTagger.Instance.leftHandTransform != null && GorillaTagger.Instance.rightHandTransform != null)
                {
                    float dist = Vector3.Distance(GorillaTagger.Instance.leftHandTransform.position, GorillaTagger.Instance.rightHandTransform.position);
                    float closingSpeed = (prevVrHandDist - dist) / Mathf.Max(0.005f, Time.unscaledDeltaTime);
                    prevVrHandDist = dist;
                    if (dist < 0.13f && closingSpeed > 0.75f && now >= nextClapSummonAt)
                    {
                        nextClapSummonAt = now + 1.2f;
                        bridge.TeleportBotsToMe();
                        PlayMenuPopSound(true);
                        console?.ShowToast("Summoning bots", 1.5f);
                    }
                }

                if (!isOpen && ControllerInputPoller.instance != null)
                {
                    bool lGrip = ControllerInputPoller.instance.leftControllerGripFloat > 0.65f;
                    if (lGrip && !prevLeftGripGesture)
                    {
                        if (now - lastLeftGripRiseAt <= 0.38f)
                        {
                            lastLeftGripRiseAt = -10f;
                            bridge.CycleTargetNextPlayer();
                            console?.ShowToast($"Target -> {bridge.TargetLabel}", 1.5f);
                        }
                        else lastLeftGripRiseAt = now;
                    }
                    prevLeftGripGesture = lGrip;
                }
            }
            catch { }
        }

        private void ExecuteQuickWheelSlice(int slice)
        {
            switch (slice)
            {
                case 0: SetMode(5); break; // WalkSim Follow
                case 1: SetMode(2); break; // Orbit
                case 2: bridge.FormationControlMode = 0; SetMode(15); break; // Helicopter
                case 3: bridge.FormationControlMode = 0; SetMode(17); break; // Giant Mech
                case 4: bridge.FormationControlMode = 0; SetMode(62); break; // Party Bus
                case 5: bridge.FreezeBots = !bridge.FreezeBots; bridge.PushStateImmediate(); break;
                case 6: bridge.EmoteSeq++; bridge.PushStateImmediate(); break;
                case 7: bridge.TeleportBotsToMe(); break;
            }
        }

        private void EnsureQuickWheelBuilt()
        {
            if (qWheelObj != null) return;
            qWheelObj = new GameObject("YellowBotMenu_QuickWheel");
            UnityEngine.Object.DontDestroyOnLoad(qWheelObj);
            var cv = qWheelObj.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = 1400;
            var rt = qWheelObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(520f, 520f);

            var font = Resources.GetBuiltinResource<Font>("Arial.ttf") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < 8; i++)
            {
                float ang = (90f - i * 45f) * Mathf.Deg2Rad;
                var seg = new GameObject($"Slice_{i}");
                seg.transform.SetParent(rt, false);
                var srt = seg.AddComponent<RectTransform>();
                srt.sizeDelta = new Vector2(138f, 46f);
                srt.anchoredPosition = new Vector2(Mathf.Cos(ang) * 165f, Mathf.Sin(ang) * 165f);
                var img = seg.AddComponent<Image>();
                img.sprite = MenuSprites.GetRoundFill(10);
                img.type = Image.Type.Sliced;
                img.color = config != null ? config.GetWindowFillColor() : new Color(0.125f, 0.110f, 0.175f, 0.90f);
                qWheelBgs[i] = img;

                var tGo = new GameObject("Lbl");
                tGo.transform.SetParent(srt, false);
                var trt = tGo.AddComponent<RectTransform>();
                trt.sizeDelta = new Vector2(132f, 42f);
                var txt = tGo.AddComponent<Text>();
                txt.font = font;
                txt.fontSize = 15;
                txt.fontStyle = FontStyle.Normal;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
                txt.text = QuickWheelNames[i];
                txt.raycastTarget = false;
                qWheelLabels[i] = txt;
            }
            qWheelObj.SetActive(false);
        }

        private void TickQuickWheel()
        {
            if (!config.QuickWheelEnabled)
            {
                if (qWheelObj != null && qWheelObj.activeSelf) qWheelObj.SetActive(false);
                qWheelActive = false;
                return;
            }
            var poller = ControllerInputPoller.instance;
            bool vrHold = poller != null && poller.leftGrab && poller.leftControllerSecondaryButton;
            bool pcHold = BananaKeybinds.IsHeld(BindAction.QuickWheelHold);
            bool holding = vrHold || pcHold;

            if (holding)
            {
                EnsureQuickWheelBuilt();
                var cv = qWheelObj.GetComponent<Canvas>();
                if (vrHold && Camera.main != null)
                {
                    cv.renderMode = RenderMode.WorldSpace;
                    qWheelObj.transform.localScale = Vector3.one * 0.0014f;
                    qWheelObj.transform.position = Camera.main.transform.position + Camera.main.transform.forward * 0.92f;
                    qWheelObj.transform.rotation = Quaternion.LookRotation(qWheelObj.transform.position - Camera.main.transform.position, Vector3.up);
                }
                else
                {
                    cv.renderMode = RenderMode.ScreenSpaceOverlay;
                    qWheelObj.transform.localScale = Vector3.one;
                }
                if (!qWheelObj.activeSelf) qWheelObj.SetActive(true);
                qWheelActive = true;

                Vector2 stick = Vector2.zero;
                if (vrHold && poller != null)
                    stick = poller.leftControllerPrimary2DAxis;
                else if (pcHold && Mouse.current != null)
                    stick = Mouse.current.position.ReadValue() - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

                if (stick.magnitude > (vrHold ? 0.25f : 32f))
                {
                    float deg = Mathf.Atan2(stick.y, stick.x) * Mathf.Rad2Deg;
                    float cw = Mathf.Repeat(90f - deg + 22.5f, 360f);
                    qWheelSelected = Mathf.Clamp(Mathf.FloorToInt(cw / 45f), 0, 7);
                }
                else
                {
                    qWheelSelected = -1;
                }

                Color qwAcc = config != null ? config.GetAccentColor() : MenuConfig.NeonYellow;
                Color qwBg = config != null ? config.GetWindowFillColor() : new Color(0.125f, 0.110f, 0.175f, 0.90f);
                Color qwText = config != null ? config.GetPrimaryTextColor() : new Color(0.95f, 0.94f, 0.97f, 1f);
                for (int i = 0; i < 8; i++)
                {
                    bool sel = i == qWheelSelected;
                    if (qWheelBgs[i] != null)
                        qWheelBgs[i].color = sel ? qwAcc : qwBg;
                    if (qWheelLabels[i] != null)
                    {
                        qWheelLabels[i].fontStyle = sel ? FontStyle.Bold : FontStyle.Normal;
                        qWheelLabels[i].color = sel ? (config != null ? config.GetAccentContrastTextColor() : new Color(0.08f, 0.07f, 0.12f, 1f)) : qwText;
                    }
                }
            }
            else if (qWheelActive)
            {
                qWheelActive = false;
                if (qWheelObj != null) qWheelObj.SetActive(false);
                if (qWheelSelected >= 0) ExecuteQuickWheelSlice(qWheelSelected);
                qWheelSelected = -1;
            }
        }
    }
}
