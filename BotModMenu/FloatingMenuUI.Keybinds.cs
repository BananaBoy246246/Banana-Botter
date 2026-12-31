using System;
using System.Collections.Generic;
using UnityEngine;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        public void OpenKeybindsPage()
        {
            BananaKeybinds.CancelCapture();

            // Pressing L-Ctrl+K while already viewing Setup -> Keybinds toggles the menu closed cleanly
            if (isOpen && isPcMode && activeTab == SidebarTab.Setup && activeFilterIdx == 1)
            {
                CloseMenu();
                return;
            }

            if (!isOpen || !isPcMode)
            {
                isPcMode = true;
                CloseKeyboard();
                CloseDropdown();
                HookTextInput();
                SaveAndUnlockCursor();
                ConfigureCanvasRenderMode();
                menuOpenedAt = Time.realtimeSinceStartup;
                isOpen = true;
                SetVisible(true);
                Canvas.ForceUpdateCanvases();
                StartOpenAnimation();
                HideVrPointerVisuals();
            }
            else
            {
                CloseKeyboard();
                CloseDropdown();
            }

            if (activeTab != SidebarTab.Setup)
                lastNonSetupTab = activeTab;
            activeTab = SidebarTab.Setup;
            activeFilterIdx = 1; // "Keybinds" chip index
            tabLastFilterMemory[SidebarTab.Setup] = 1;
            searchQuery = "";
            searchFocused = false;
            ttsInputFocused = false;
            expandedFeatureId = "";
            activeInlineSpec = null;
            draggingInlineSliderIdx = -1;
            RebuildFilteredList(resetScroll: true);
            ApplyThemeColors();
            console?.ShowToast("Keybinds — click any row to rewrite (ESC cancel)", 2.8f);
        }

        private List<FeatureItem> BuildKeybindItems()
        {
            var list = new List<FeatureItem>(BananaKeybinds.AllMeta.Length + 1);

            list.Add(new FeatureItem
            {
                Id = "kb_reset_all",
                Title = "Reset All Keybinds to Default",
                Category = "Keybinds",
                Initial = "R",
                IsToggle = false,
                ActionLabel = () => "Reset",
                StatusText = () => $"Shortcut: {BananaKeybinds.GetDisplayLabel(BindAction.OpenKeybindsPage)} · Click any bind below to rewrite",
                OnPrimary = () =>
                {
                    BananaKeybinds.CancelCapture();
                    BananaKeybinds.ResetAll(config);
                    YellowBotPlugin.LogInfo("All keybinds reset to defaults.");
                    SaveAllConfig();
                    console?.ShowToast("All keybinds reset to defaults.", 2.2f);
                },
                CanFavorite = false
            });

            for (int i = 0; i < BananaKeybinds.AllMeta.Length; i++)
            {
                var meta = BananaKeybinds.AllMeta[i];
                BindAction act = meta.Action;
                list.Add(new FeatureItem
                {
                    Id = $"kb_{act}",
                    Title = meta.Title,
                    Category = "Keybinds",
                    Initial = meta.Initial,
                    IsToggle = false,
                    ActionLabel = () =>
                        (BananaKeybinds.IsCapturing && BananaKeybinds.CapturingAction == act)
                            ? "PRESS KEY..."
                            : BananaKeybinds.GetDisplayLabel(act),
                    StatusText = () =>
                        (BananaKeybinds.IsCapturing && BananaKeybinds.CapturingAction == act)
                            ? "Listening — press key or combo (ESC cancel, Backspace unbind)"
                            : $"Click row & press any key (or ≡ for presets) · Default: {BananaKeybinds.FormatDisplay(meta.DefaultBind)}",
                    OnPrimary = () =>
                    {
                        if (BananaKeybinds.IsCapturing && BananaKeybinds.CapturingAction == act)
                        {
                            BananaKeybinds.CancelCapture();
                            console?.ShowToast("Keybind edit cancelled.", 1.8f);
                            return;
                        }
                        BananaKeybinds.StartCapture(act, msg =>
                        {
                            BananaKeybinds.WriteToConfig(config);
                            SaveAllConfig();
                            YellowBotPlugin.MarkConfigDirty();
                            RebuildFilteredList(resetScroll: false);
                            console?.ShowToast(msg, 2.4f);
                        });
                        console?.ShowToast($"Press any key for {meta.Title} (ESC cancel)", 3.0f);
                    },
                    DropdownFactory = () =>
                    {
                        string[] rawOpts = BananaKeybinds.GetQuickPresetBinds(act);
                        string[] labels = new string[rawOpts.Length];
                        for (int k = 0; k < rawOpts.Length; k++)
                        {
                            string lbl = BananaKeybinds.FormatDisplay(rawOpts[k]);
                            if (string.Equals(rawOpts[k], meta.DefaultBind, StringComparison.OrdinalIgnoreCase))
                                lbl += " (Default)";
                            labels[k] = lbl;
                        }
                        return new DropdownSpec
                        {
                            Title = $"KEYBIND: {meta.Title.ToUpperInvariant()}",
                            GetOptions = () => labels,
                            GetSelectedIndex = () =>
                            {
                                string cur = BananaKeybinds.GetRawBind(act);
                                for (int k = 0; k < rawOpts.Length; k++)
                                {
                                    if (string.Equals(rawOpts[k], cur, StringComparison.OrdinalIgnoreCase))
                                        return k;
                                }
                                return 0;
                            },
                            OnSelectIndex = idx =>
                            {
                                int ci = Mathf.Clamp(idx, 0, rawOpts.Length - 1);
                                BananaKeybinds.CancelCapture();
                                BananaKeybinds.SetBind(act, rawOpts[ci]);
                                YellowBotPlugin.LogInfo($"Keybind preset selected: {act} = {BananaKeybinds.GetRawBind(act)} ({BananaKeybinds.GetDisplayLabel(act)})");
                                BananaKeybinds.WriteToConfig(config);
                                SaveAllConfig();
                                YellowBotPlugin.MarkConfigDirty();
                                RebuildFilteredList(resetScroll: false);
                                console?.ShowToast($"Bound {meta.Title} to {BananaKeybinds.GetDisplayLabel(act)}", 2.2f);
                            }
                        };
                    },
                    CanFavorite = false
                });
            }

            return list;
        }
    }
}
