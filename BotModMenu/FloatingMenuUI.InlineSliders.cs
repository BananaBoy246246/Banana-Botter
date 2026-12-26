using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        private const float InlineDrawerH = 136f;
        private const float InlineDrawerGap = 142f;
        private const float SliderTrackW = 472f;
        private const float SliderTrackH = 6f;
        private const int MaxInlineSliders = 3;
        private const int MaxInlinePills = 4;

        private sealed class InlineSliderDef
        {
            public string Label;
            public float Min;
            public float Max;
            public float Step;
            public Func<float> Get;
            public Action<float> Set;
            public Func<float, string> Format;
            public Func<Sprite> TrackSprite;
            public Func<Color> TrackColor;
            public Func<Color> FillColor;
            public bool HideFill;
        }

        private sealed class InlineSubPillDef
        {
            public string Label;
            public Func<bool> IsOn;
            public Action OnClick;
        }

        private sealed class InlineDrawerSpec
        {
            public InlineSliderDef[] Sliders;
            public InlineSubPillDef[] Pills;
            public Func<Color> SwatchColor;
        }

        private sealed class InlineSliderUi
        {
            public GameObject Root;
            public RectTransform HitRect;
            public Text LabelText;
            public Image TrackBg;
            public Image FillBg;
            public RectTransform KnobRect;
            public Image KnobImg;
            public Text ValueText;
        }

        private sealed class InlinePillUi
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Bg;
            public Image Border;
            public Text Label;
        }

        private GameObject inlineDrawerRoot;
        private RectTransform inlineDrawerRect;
        private Image inlineDrawerBg;
        private Image inlineDrawerBorder;
        private GameObject inlineSwatchRoot;
        private RectTransform inlineSwatchRect;
        private Image inlineSwatchBg;
        private Image inlineSwatchBorder;
        private Text inlineSwatchHexText;
        private readonly List<InlineSliderUi> inlineSliderUis = new List<InlineSliderUi>(MaxInlineSliders);
        private readonly List<InlinePillUi> inlinePillUis = new List<InlinePillUi>(MaxInlinePills);

        private string expandedFeatureId = "";
        private InlineDrawerSpec activeInlineSpec;
        private int draggingInlineSliderIdx = -1;
        private bool colorPickerHsvMode = true;

        private void BuildInlineDrawerOverlay()
        {
            inlineDrawerRoot = CreateUiObject("InlineSliderDrawer", panelRoot, Vector2.zero, new Vector2(CardW, InlineDrawerH));
            inlineDrawerRect = inlineDrawerRoot.GetComponent<RectTransform>();

            inlineDrawerBg = inlineDrawerRoot.AddComponent<Image>();
            inlineDrawerBg.sprite = MenuSprites.GetRoundFill(10);
            inlineDrawerBg.type = Image.Type.Sliced;
            inlineDrawerBg.raycastTarget = false;

            var bGo = CreateUiObject("Border", inlineDrawerRect, Vector2.zero, new Vector2(CardW, InlineDrawerH));
            inlineDrawerBorder = bGo.AddComponent<Image>();
            inlineDrawerBorder.sprite = MenuSprites.GetRoundBorder(10, 1.0f);
            inlineDrawerBorder.type = Image.Type.Sliced;
            inlineDrawerBorder.raycastTarget = false;
            inlineDrawerBorder.enabled = false;

            inlineSliderUis.Clear();
            const float firstSliderY = 44f;
            const float sliderStepY = 28f;
            for (int i = 0; i < MaxInlineSliders; i++)
            {
                float y = firstSliderY - i * sliderStepY;
                var rowGo = CreateUiObject($"InSlider_{i}", inlineDrawerRect, new Vector2(0f, y), new Vector2(CardW - 28f, 24f));
                var rowRt = rowGo.GetComponent<RectTransform>();

                var lbl = CreateText("Label", rowRt, new Vector2(-304f, 0f), new Vector2(148f, 22f),
                    "", 12, FontStyle.Normal, TextAnchor.MiddleLeft);

                var hitGo = CreateUiObject("TrackHit", rowRt, new Vector2(26f, 0f), new Vector2(SliderTrackW + 20f, 24f));
                var hitRt = hitGo.GetComponent<RectTransform>();

                var trkGo = CreateUiObject("Track", hitRt, Vector2.zero, new Vector2(SliderTrackW, SliderTrackH));
                var trkImg = trkGo.AddComponent<Image>();
                trkImg.sprite = MenuSprites.GetRoundFill(3);
                trkImg.type = Image.Type.Sliced;
                trkImg.raycastTarget = false;

                var fillGo = CreateUiObject("Fill", hitRt, new Vector2(-SliderTrackW * 0.5f, 0f), new Vector2(0f, SliderTrackH));
                var fillRt = fillGo.GetComponent<RectTransform>();
                fillRt.pivot = new Vector2(0f, 0.5f);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.sprite = MenuSprites.GetRoundFill(3);
                fillImg.type = Image.Type.Sliced;
                fillImg.raycastTarget = false;

                var knobGo = CreateUiObject("Knob", hitRt, Vector2.zero, new Vector2(16f, 16f));
                var knobRt = knobGo.GetComponent<RectTransform>();
                var knobImg = knobGo.AddComponent<Image>();
                knobImg.sprite = MenuSprites.Circle;
                knobImg.raycastTarget = false;

                var valTxt = CreateText("Value", rowRt, new Vector2(334f, 0f), new Vector2(96f, 22f),
                    "", 12, FontStyle.Normal, TextAnchor.MiddleRight);

                inlineSliderUis.Add(new InlineSliderUi
                {
                    Root = rowGo,
                    HitRect = hitRt,
                    LabelText = lbl,
                    TrackBg = trkImg,
                    FillBg = fillImg,
                    KnobRect = knobRt,
                    KnobImg = knobImg,
                    ValueText = valTxt
                });
            }

            inlinePillUis.Clear();
            const float pillY = -44f;
            const float pillW = 178f;
            const float pillH = 28f;
            const float pillGap = 12f;
            for (int i = 0; i < MaxInlinePills; i++)
            {
                float x = (i - 1.5f) * (pillW + pillGap);
                BuildSmallPill(inlineDrawerRect, $"InPill_{i}", new Vector2(x, pillY), new Vector2(pillW, pillH), "", 11,
                    out RectTransform pRt, out Image pBg, out Image pBd, out Text pTxt);
                inlinePillUis.Add(new InlinePillUi
                {
                    Root = pRt.gameObject,
                    Rect = pRt,
                    Bg = pBg,
                    Border = pBd,
                    Label = pTxt
                });
            }

            inlineSwatchRoot = CreateUiObject("ColorSwatch", inlineDrawerRect, new Vector2(325f, pillY), new Vector2(118f, pillH));
            inlineSwatchRect = inlineSwatchRoot.GetComponent<RectTransform>();
            inlineSwatchBg = inlineSwatchRoot.AddComponent<Image>();
            inlineSwatchBg.sprite = MenuSprites.GetRoundFill(8);
            inlineSwatchBg.type = Image.Type.Sliced;
            inlineSwatchBg.raycastTarget = false;
            var swBdrGo = CreateUiObject("Bdr", inlineSwatchRect, Vector2.zero, new Vector2(118f, pillH));
            inlineSwatchBorder = swBdrGo.AddComponent<Image>();
            inlineSwatchBorder.sprite = MenuSprites.GetRoundBorder(8, 1.0f);
            inlineSwatchBorder.type = Image.Type.Sliced;
            inlineSwatchBorder.raycastTarget = false;
            inlineSwatchHexText = CreateText("Hex", inlineSwatchRect, Vector2.zero, new Vector2(110f, pillH - 2f),
                "#FFFFFF", 11, FontStyle.Normal, TextAnchor.MiddleCenter);
            inlineSwatchRoot.SetActive(false);

            inlineDrawerRoot.SetActive(false);
        }

        private void ApplyInlineDrawerTheme()
        {
            int rCard = config.ResolveRadius(10);
            int rPill = config.ResolveRadius(8);
            Sprite cardSp = MenuSprites.GetRoundFill(rCard);
            Sprite pillSp = MenuSprites.GetRoundFill(rPill);
            if (inlineDrawerBg != null) { inlineDrawerBg.sprite = cardSp; inlineDrawerBg.type = Image.Type.Sliced; }
            if (inlineSwatchBg != null) { inlineSwatchBg.sprite = pillSp; inlineSwatchBg.type = Image.Type.Sliced; }
            if (inlineSwatchBorder != null) { inlineSwatchBorder.sprite = MenuSprites.GetRoundBorder(rPill, 1.0f); inlineSwatchBorder.type = Image.Type.Sliced; }
            for (int i = 0; i < inlinePillUis.Count; i++)
                if (inlinePillUis[i].Bg != null) { inlinePillUis[i].Bg.sprite = pillSp; inlinePillUis[i].Bg.type = Image.Type.Sliced; }
        }

        private void ToggleInlineDrawerById(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < currentFiltered.Count; i++)
            {
                if (string.Equals(currentFiltered[i].Id, id, StringComparison.Ordinal))
                {
                    ToggleInlineDrawer(currentFiltered[i]);
                    return;
                }
            }
        }

        private void ToggleInlineDrawer(FeatureItem item)
        {
            if (item == null || item.InlineDrawerFactory == null)
            {
                expandedFeatureId = "";
                activeInlineSpec = null;
                draggingInlineSliderIdx = -1;
                return;
            }
            if (string.Equals(expandedFeatureId, item.Id, StringComparison.Ordinal))
            {
                expandedFeatureId = "";
                activeInlineSpec = null;
                draggingInlineSliderIdx = -1;
            }
            else
            {
                expandedFeatureId = item.Id;
                activeInlineSpec = item.InlineDrawerFactory();
                draggingInlineSliderIdx = -1;
            }
        }

        private bool IsPointOverInlineDrawer(Vector2 lp, out string hovId)
        {
            hovId = "";
            if (inlineDrawerRoot == null || !inlineDrawerRoot.activeSelf || activeInlineSpec == null)
                return false;
            if (!HitRect(inlineDrawerRect, lp)) return false;

            var sliders = activeInlineSpec.Sliders;
            if (sliders != null)
            {
                for (int i = 0; i < Math.Min(sliders.Length, MaxInlineSliders); i++)
                {
                    var s = inlineSliderUis[i];
                    if (s.Root.activeSelf && HitChildRect(inlineDrawerRect, s.Root.GetComponent<RectTransform>(), lp))
                    {
                        hovId = $"inslider_{i}";
                        return true;
                    }
                }
            }
            var pills = activeInlineSpec.Pills;
            if (pills != null)
            {
                for (int i = 0; i < Math.Min(pills.Length, MaxInlinePills); i++)
                {
                    var p = inlinePillUis[i];
                    if (p.Root.activeSelf && HitChildRect(inlineDrawerRect, p.Rect, lp))
                    {
                        hovId = $"inpill_{i}";
                        return true;
                    }
                }
            }
            hovId = "indrawer";
            return true;
        }

        private bool HandleInlineDrawerClick(Vector2 lp)
        {
            if (inlineDrawerRoot == null || !inlineDrawerRoot.activeSelf || activeInlineSpec == null)
                return false;
            if (!HitRect(inlineDrawerRect, lp)) return false;

            var sliders = activeInlineSpec.Sliders;
            if (sliders != null)
            {
                for (int i = 0; i < Math.Min(sliders.Length, MaxInlineSliders); i++)
                {
                    var su = inlineSliderUis[i];
                    var rowRt = su.Root.GetComponent<RectTransform>();
                    if (su.Root.activeSelf && HitChildRect(inlineDrawerRect, rowRt, lp))
                    {
                        draggingInlineSliderIdx = i;
                        ApplyInlineSliderFromPointer(i, lp);
                        return true;
                    }
                }
            }
            var pills = activeInlineSpec.Pills;
            if (pills != null)
            {
                for (int i = 0; i < Math.Min(pills.Length, MaxInlinePills); i++)
                {
                    var pu = inlinePillUis[i];
                    if (pu.Root.activeSelf && HitChildRect(inlineDrawerRect, pu.Rect, lp))
                    {
                        FlashClick($"inpill_{i}");
                        pills[i].OnClick?.Invoke();
                        YellowBotPlugin.MarkConfigDirty();
                        return true;
                    }
                }
            }
            return true;
        }

        private void UpdateInlineSliderDrag(bool pointerHeld)
        {
            if (draggingInlineSliderIdx < 0) return;
            if (!pointerHeld || activeInlineSpec == null || inlineDrawerRoot == null || !inlineDrawerRoot.activeSelf)
            {
                draggingInlineSliderIdx = -1;
                SaveAllConfig();
                bridge.PushStateImmediate();
                return;
            }
            if (hasPointer)
                ApplyInlineSliderFromPointer(draggingInlineSliderIdx, pointerLocal);
        }

        private void ApplyInlineSliderFromPointer(int idx, Vector2 lpCanvas)
        {
            if (activeInlineSpec?.Sliders == null || idx < 0 || idx >= activeInlineSpec.Sliders.Length) return;
            var def = activeInlineSpec.Sliders[idx];
            var su = inlineSliderUis[idx];
            Vector2 inDrawer = lpCanvas - inlineDrawerRect.anchoredPosition;
            Vector2 inRow = inDrawer - su.Root.GetComponent<RectTransform>().anchoredPosition;
            Vector2 inHit = inRow - su.HitRect.anchoredPosition;
            float norm = Mathf.Clamp01((inHit.x + SliderTrackW * 0.5f) / SliderTrackW);
            float raw = Mathf.Lerp(def.Min, def.Max, norm);
            if (def.Step > 0.0001f)
                raw = Mathf.Round(raw / def.Step) * def.Step;
            raw = Mathf.Clamp(raw, def.Min, def.Max);
            def.Set?.Invoke(raw);
            YellowBotPlugin.MarkConfigDirty();
            bridge.PushStateImmediate();
        }

        private void RefreshInlineDrawerLayoutAndVisuals(Color acc, Color pri, Color mut)
        {
            if (inlineDrawerRoot == null) return;
            int expandedVisIdx = -1;
            if (!string.IsNullOrEmpty(expandedFeatureId))
            {
                for (int i = 0; i < VisibleCards; i++)
                {
                    var row = cardRows[i];
                    if (row.Root.activeSelf && row.Bound != null &&
                        string.Equals(row.Bound.Id, expandedFeatureId, StringComparison.Ordinal) &&
                        row.Bound.InlineDrawerFactory != null)
                    {
                        expandedVisIdx = i;
                        if (activeInlineSpec == null) activeInlineSpec = row.Bound.InlineDrawerFactory();
                        break;
                    }
                }
            }

            if (expandedVisIdx < 0 || activeInlineSpec == null)
            {
                if (inlineDrawerRoot.activeSelf) inlineDrawerRoot.SetActive(false);
                draggingInlineSliderIdx = -1;
                for (int i = 0; i < VisibleCards; i++)
                {
                    cardRows[i].Rect.anchoredPosition = new Vector2(CardStartX, CardFirstY - i * CardStep);
                }
                return;
            }

            // Position cards: shift rows after expanded row down and hide any rows pushed past the footer
            const float minRowY = -222f;
            for (int i = 0; i < VisibleCards; i++)
            {
                float y = CardFirstY - i * CardStep;
                if (i > expandedVisIdx) y -= InlineDrawerGap;
                cardRows[i].Rect.anchoredPosition = new Vector2(CardStartX, y);
                if (y < minRowY && cardRows[i].Root.activeSelf)
                {
                    cardRows[i].Root.SetActive(false);
                }
            }

            // Highlight expanded row with elevated plum surface (no outline box)
            if (cardRows[expandedVisIdx].Border != null) cardRows[expandedVisIdx].Border.enabled = false;
            cardRows[expandedVisIdx].Bg.color = config.GetCardBgColor(true, false);

            float drawerY = (CardFirstY - expandedVisIdx * CardStep) - (CardH * 0.5f) - (InlineDrawerH * 0.5f) - 4f;
            inlineDrawerRect.anchoredPosition = new Vector2(CardStartX, drawerY);
            if (!inlineDrawerRoot.activeSelf) inlineDrawerRoot.SetActive(true);
            inlineDrawerRoot.transform.SetAsLastSibling();
            if (dropdownRoot != null && dropdownRoot.activeSelf) dropdownRoot.transform.SetAsLastSibling();

            inlineDrawerBg.color = config.GetRecessedBgColor();
            inlineDrawerBorder.enabled = false;

            Color sec = config.GetSecondaryTextColor();
            var sliders = activeInlineSpec.Sliders ?? Array.Empty<InlineSliderDef>();
            for (int i = 0; i < MaxInlineSliders; i++)
            {
                var su = inlineSliderUis[i];
                bool vis = i < sliders.Length;
                if (su.Root.activeSelf != vis) su.Root.SetActive(vis);
                if (!vis) continue;
                var def = sliders[i];
                float val = def.Get != null ? def.Get() : def.Min;
                float norm = def.Max > def.Min ? Mathf.Clamp01((val - def.Min) / (def.Max - def.Min)) : 0f;
                su.LabelText.text = def.Label ?? "";
                su.LabelText.color = sec;
                Sprite trkSp = def.TrackSprite != null ? def.TrackSprite() : MenuSprites.GetRoundFill(3);
                if (su.TrackBg.sprite != trkSp) su.TrackBg.sprite = trkSp;
                su.TrackBg.type = def.TrackSprite != null ? Image.Type.Simple : Image.Type.Sliced;
                su.TrackBg.rectTransform.sizeDelta = new Vector2(SliderTrackW, def.HideFill ? 12f : SliderTrackH);
                su.TrackBg.color = def.TrackColor != null ? def.TrackColor() : new Color(0.95f, 0.94f, 0.97f, 0.12f);
                su.FillBg.enabled = !def.HideFill;
                if (!def.HideFill)
                {
                    su.FillBg.color = def.FillColor != null ? def.FillColor() : new Color(acc.r, acc.g, acc.b, 0.96f);
                    su.FillBg.rectTransform.sizeDelta = new Vector2(SliderTrackW * norm, SliderTrackH);
                }
                su.KnobRect.anchoredPosition = new Vector2(-SliderTrackW * 0.5f + SliderTrackW * norm, 0f);
                su.KnobImg.color = Color.white;
                su.ValueText.text = def.Format != null ? def.Format(val) : $"{val:0.0}";
                su.ValueText.color = pri;
            }

            bool hasSwatch = activeInlineSpec.SwatchColor != null;
            if (inlineSwatchRoot != null)
            {
                if (inlineSwatchRoot.activeSelf != hasSwatch) inlineSwatchRoot.SetActive(hasSwatch);
                if (hasSwatch)
                {
                    Color sc = activeInlineSpec.SwatchColor();
                    sc.a = 1f;
                    inlineSwatchBg.color = sc;
                    inlineSwatchBorder.color = new Color(0.95f, 0.94f, 0.97f, 0.14f);
                    float lum = 0.299f * sc.r + 0.587f * sc.g + 0.114f * sc.b;
                    inlineSwatchHexText.text = MenuConfig.ToHexRgb(sc);
                    inlineSwatchHexText.color = lum > 0.58f ? new Color(0.08f, 0.08f, 0.12f, 1f) : Color.white;
                }
            }

            var pills = activeInlineSpec.Pills ?? Array.Empty<InlineSubPillDef>();
            float pillLayoutY = -44f;
            float pillLayoutW = hasSwatch ? 148f : 178f;
            float pillLayoutGap = hasSwatch ? 10f : 12f;
            float pillStartX = hasSwatch ? -302f : -285f;
            for (int i = 0; i < MaxInlinePills; i++)
            {
                var pu = inlinePillUis[i];
                bool vis = i < pills.Length;
                if (pu.Root.activeSelf != vis) pu.Root.SetActive(vis);
                if (!vis) continue;
                pu.Rect.sizeDelta = new Vector2(pillLayoutW, 28f);
                pu.Border.rectTransform.sizeDelta = new Vector2(pillLayoutW, 28f);
                pu.Label.rectTransform.sizeDelta = new Vector2(pillLayoutW - 8f, 24f);
                pu.Rect.anchoredPosition = new Vector2(pillStartX + i * (pillLayoutW + pillLayoutGap), pillLayoutY);
                var pd = pills[i];
                bool on = pd.IsOn != null && pd.IsOn();
                pu.Label.text = pd.Label ?? "";
                StylePill(pu.Bg, pu.Border, pu.Label, on, hoveredId == $"inpill_{i}", IsFlashing($"inpill_{i}"), acc, pri, mut);
            }
        }

        private InlineDrawerSpec CreateLiveColorPickerDrawer(
            Func<Color> getColor,
            Action<Color> setColor,
            string matchLabel,
            Func<Color> getMatchColor,
            Func<DropdownSpec> presetsDropdown,
            Action onReset)
        {
            InlineSliderDef[] sliders;
            if (colorPickerHsvMode)
            {
                sliders = new[]
                {
                    new InlineSliderDef
                    {
                        Label = "Hue",
                        Min = 0f, Max = 360f, Step = 1f,
                        Get = () => { Color.RGBToHSV(getColor(), out float h, out _, out _); return h * 360f; },
                        Set = v =>
                        {
                            Color cur = getColor();
                            Color.RGBToHSV(cur, out _, out float s, out float val);
                            if (s < 0.05f) s = 1f;
                            if (val < 0.05f) val = 1f;
                            setColor(Color.HSVToRGB(Mathf.Clamp01(v / 360f), s, val));
                        },
                        Format = v => $"{Mathf.RoundToInt(v)} deg",
                        TrackSprite = MenuSprites.GetHueSpectrumSprite,
                        TrackColor = () => Color.white,
                        HideFill = true
                    },
                    new InlineSliderDef
                    {
                        Label = "Saturation",
                        Min = 0f, Max = 100f, Step = 1f,
                        Get = () => { Color.RGBToHSV(getColor(), out _, out float s, out _); return s * 100f; },
                        Set = v =>
                        {
                            Color cur = getColor();
                            Color.RGBToHSV(cur, out float h, out _, out float val);
                            setColor(Color.HSVToRGB(h, Mathf.Clamp01(v / 100f), val));
                        },
                        Format = v => $"{Mathf.RoundToInt(v)}%",
                        FillColor = () =>
                        {
                            Color.RGBToHSV(getColor(), out float h, out _, out _);
                            return Color.HSVToRGB(h, 1f, 1f);
                        }
                    },
                    new InlineSliderDef
                    {
                        Label = "Brightness",
                        Min = 0f, Max = 100f, Step = 1f,
                        Get = () => { Color.RGBToHSV(getColor(), out _, out _, out float val); return val * 100f; },
                        Set = v =>
                        {
                            Color cur = getColor();
                            Color.RGBToHSV(cur, out float h, out float s, out _);
                            setColor(Color.HSVToRGB(h, s, Mathf.Clamp01(v / 100f)));
                        },
                        Format = v => $"{Mathf.RoundToInt(v)}%",
                        FillColor = getColor
                    }
                };
            }
            else
            {
                sliders = new[]
                {
                    new InlineSliderDef
                    {
                        Label = "Red",
                        Min = 0f, Max = 255f, Step = 1f,
                        Get = () => getColor().r * 255f,
                        Set = v => { Color c = getColor(); c.r = Mathf.Clamp01(v / 255f); c.a = 1f; setColor(c); },
                        Format = v => $"{Mathf.RoundToInt(v)}",
                        FillColor = () => new Color(1f, 0.25f, 0.25f, 0.96f)
                    },
                    new InlineSliderDef
                    {
                        Label = "Green",
                        Min = 0f, Max = 255f, Step = 1f,
                        Get = () => getColor().g * 255f,
                        Set = v => { Color c = getColor(); c.g = Mathf.Clamp01(v / 255f); c.a = 1f; setColor(c); },
                        Format = v => $"{Mathf.RoundToInt(v)}",
                        FillColor = () => new Color(0.25f, 0.96f, 0.35f, 0.96f)
                    },
                    new InlineSliderDef
                    {
                        Label = "Blue",
                        Min = 0f, Max = 255f, Step = 1f,
                        Get = () => getColor().b * 255f,
                        Set = v => { Color c = getColor(); c.b = Mathf.Clamp01(v / 255f); c.a = 1f; setColor(c); },
                        Format = v => $"{Mathf.RoundToInt(v)}",
                        FillColor = () => new Color(0.28f, 0.56f, 1f, 0.96f)
                    }
                };
            }

            var pills = new[]
            {
                new InlineSubPillDef
                {
                    Label = colorPickerHsvMode ? "Mode: HSV" : "Mode: RGB",
                    IsOn = () => true,
                    OnClick = () =>
                    {
                        colorPickerHsvMode = !colorPickerHsvMode;
                        activeInlineSpec = CreateLiveColorPickerDrawer(getColor, setColor, matchLabel, getMatchColor, presetsDropdown, onReset);
                    }
                },
                new InlineSubPillDef
                {
                    Label = "Presets",
                    IsOn = () => false,
                    OnClick = () => { if (presetsDropdown != null) OpenDropdown(presetsDropdown()); }
                },
                new InlineSubPillDef
                {
                    Label = matchLabel,
                    IsOn = () => false,
                    OnClick = () => { if (getMatchColor != null) setColor(getMatchColor()); SaveAllConfig(); }
                },
                new InlineSubPillDef
                {
                    Label = "Reset",
                    IsOn = () => false,
                    OnClick = () => { onReset?.Invoke(); SaveAllConfig(); }
                }
            };

            return new InlineDrawerSpec
            {
                Sliders = sliders,
                Pills = pills,
                SwatchColor = getColor
            };
        }

        private InlineDrawerSpec CreateOrbitRigInlineDrawer(bool includeBridgeSlope = false)
        {
            var sliders = new List<InlineSliderDef>(3)
            {
                new InlineSliderDef
                {
                    Label = "Orbit Height",
                    Min = -2f, Max = 12f, Step = 0.2f,
                    Get = () => bridge.OrbitYOffset,
                    Set = v => bridge.OrbitYOffset = v,
                    Format = v => $"{v:0.0} m"
                },
                new InlineSliderDef
                {
                    Label = "Orbit Radius",
                    Min = 1f, Max = 12f, Step = 0.5f,
                    Get = () => bridge.Radius,
                    Set = v => bridge.Radius = Mathf.RoundToInt(v),
                    Format = v => $"{Mathf.RoundToInt(v)} m"
                },
                includeBridgeSlope
                    ? new InlineSliderDef
                    {
                        Label = "Bridge Slope",
                        Min = 0f, Max = 0.65f, Step = 0.05f,
                        Get = () => bridge.BridgeSlope,
                        Set = v => bridge.BridgeSlope = v,
                        Format = v => v <= 0.02f ? "Flat" : $"{v:0.00}"
                    }
                    : new InlineSliderDef
                    {
                        Label = "Speed",
                        Min = 1f, Max = 20f, Step = 1f,
                        Get = () => bridge.OrbitSpeed,
                        Set = v => { bridge.OrbitSpeed = Mathf.RoundToInt(v); bridge.WalkSpeed = Mathf.RoundToInt(v); },
                        Format = v => $"{Mathf.RoundToInt(v)}"
                    }
            };
            var pills = new[]
            {
                new InlineSubPillDef { Label = "Follow Target", IsOn = () => bridge.FormationControlMode == 0, OnClick = () => { bridge.FormationControlMode = 0; SaveAllConfig(); bridge.PushStateImmediate(); } },
                new InlineSubPillDef { Label = "Joystick Only", IsOn = () => bridge.FormationControlMode == 1, OnClick = () => { bridge.FormationControlMode = 1; SaveAllConfig(); bridge.PushStateImmediate(); } },
                new InlineSubPillDef { Label = "Spacing +", IsOn = () => false, OnClick = () => { bridge.FollowSpacing = bridge.FollowSpacing >= 2.2f ? 0.52f : bridge.FollowSpacing + 0.25f; SaveAllConfig(); bridge.PushStateImmediate(); } },
                new InlineSubPillDef { Label = "Reset Defaults", IsOn = () => false, OnClick = () => { bridge.OrbitYOffset = 0f; bridge.Radius = 3; bridge.OrbitSpeed = 6; bridge.WalkSpeed = 6; bridge.BridgeSlope = 0.28f; SaveAllConfig(); bridge.PushStateImmediate(); } }
            };
            return new InlineDrawerSpec { Sliders = sliders.ToArray(), Pills = pills };
        }

        private InlineDrawerSpec CreateTagAuraInlineDrawer()
        {
            var sliders = new[]
            {
                new InlineSliderDef
                {
                    Label = "Aura Radius",
                    Min = 1.5f, Max = 10.0f, Step = 0.5f,
                    Get = () => bridge.TagAuraRadius,
                    Set = v => { bridge.TagAuraRadius = Mathf.Clamp(v, 1.5f, 10.0f); config.TagAuraRadius = bridge.TagAuraRadius; SaveAllConfig(); bridge.PushStateImmediate(); },
                    Format = v => $"{v:0.0} m"
                }
            };
            var pills = new[]
            {
                new InlineSubPillDef { Label = "Never Tag Me", IsOn = () => bridge.TagNeverMe, OnClick = () => { bridge.TagNeverMe = !bridge.TagNeverMe; config.TagNeverMe = bridge.TagNeverMe; SaveAllConfig(); bridge.PushStateImmediate(); } },
                new InlineSubPillDef { Label = "Auto-Infect", IsOn = () => bridge.AutoInfectBots, OnClick = () => { bridge.AutoInfectBots = !bridge.AutoInfectBots; bridge.PushStateImmediate(); } }
            };
            return new InlineDrawerSpec { Sliders = sliders, Pills = pills };
        }
    }
}
