using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Photon.Pun;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        private static readonly Regex RichTagRegex = new Regex("<[^>]+>", RegexOptions.Compiled);

        private static string StripRichTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = RichTagRegex.Replace(s, "").Replace("\r", " ").Replace("\n", " ").Trim();
            return clean.Length > 120 ? clean.Substring(0, 120) : clean;
        }

        private List<(string TabName, FeatureItem Item)> CollectAllRemoteFeatures()
        {
            var all = new List<(string, FeatureItem)>(180);
            SidebarTab[] tabs =
            {
                SidebarTab.Home,
                SidebarTab.Bots,
                SidebarTab.Poses,
                SidebarTab.Players,
                SidebarTab.Setup,
                SidebarTab.Admin,
                SidebarTab.Beta
            };

            for (int t = 0; t < tabs.Length; t++)
            {
                SidebarTab tab = tabs[t];
                if (tab == SidebarTab.Admin && !BananaConsole.IsLocalAdmin) continue;
                if (tab == SidebarTab.Beta && !BananaConsole.IsLocalBetaUser) continue;

                List<FeatureItem> items;
                try { items = BuildItemsForTab(tab, out _); }
                catch { continue; }
                if (items == null) continue;

                string tabName = tab.ToString();
                for (int i = 0; i < items.Count; i++)
                {
                    FeatureItem it = items[i];
                    if (it == null || string.IsNullOrEmpty(it.Id)) continue;
                    all.Add((tabName, it));
                }
            }
            return all;
        }

        public string BuildEngineFeatureCatalogJson()
        {
            try
            {
                var featuresArr = new JArray();
                var collected = CollectAllRemoteFeatures();

                for (int i = 0; i < collected.Count; i++)
                {
                    string tabName = collected[i].TabName;
                    FeatureItem it = collected[i].Item;

                    bool isOn = false;
                    if (it.IsToggle && it.IsOn != null)
                    {
                        try { isOn = it.IsOn(); } catch { isOn = false; }
                    }

                    string status = "";
                    if (it.StatusText != null)
                    {
                        try { status = StripRichTags(it.StatusText()); } catch { status = ""; }
                    }

                    string actionLabel = "";
                    if (it.ActionLabel != null)
                    {
                        try { actionLabel = StripRichTags(it.ActionLabel()); } catch { actionLabel = ""; }
                    }
                    if (string.IsNullOrEmpty(actionLabel))
                        actionLabel = it.IsToggle ? (isOn ? "ON" : "OFF") : "Run";

                    bool hasDd = false;
                    string ddTitle = "";
                    int ddIdx = 0;
                    JArray ddOptsArr = null;
                    if (it.DropdownFactory != null)
                    {
                        try
                        {
                            DropdownSpec dd = it.DropdownFactory();
                            if (dd != null && dd.GetOptions != null)
                            {
                                string[] opts = dd.GetOptions();
                                if (opts != null && opts.Length > 0)
                                {
                                    hasDd = true;
                                    ddTitle = StripRichTags(dd.Title ?? "");
                                    ddIdx = dd.GetSelectedIndex != null ? dd.GetSelectedIndex() : 0;
                                    int cap = Math.Min(opts.Length, 80);
                                    ddOptsArr = new JArray();
                                    for (int j = 0; j < cap; j++)
                                        ddOptsArr.Add(StripRichTags(opts[j] ?? ""));
                                }
                            }
                        }
                        catch { hasDd = false; }
                    }

                    var obj = new JObject
                    {
                        ["id"] = it.Id,
                        ["tab"] = tabName,
                        ["cat"] = StripRichTags(it.Category ?? "General"),
                        ["title"] = StripRichTags(it.Title ?? it.Id),
                        ["status"] = status,
                        ["isToggle"] = it.IsToggle,
                        ["isOn"] = isOn,
                        ["action"] = actionLabel,
                        ["hasDd"] = hasDd
                    };
                    if (hasDd && ddOptsArr != null)
                    {
                        obj["ddTitle"] = ddTitle;
                        obj["ddIdx"] = ddIdx;
                        obj["ddOpts"] = ddOptsArr;
                    }
                    featuresArr.Add(obj);
                }

                string room = "";
                try { if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null) room = PhotonNetwork.CurrentRoom.Name ?? ""; } catch { }

                var root = new JObject
                {
                    ["t"] = "menu_catalog",
                    ["isAdmin"] = BananaConsole.IsLocalAdmin,
                    ["isBeta"] = BananaConsole.IsLocalBetaUser,
                    ["room"] = room,
                    ["features"] = featuresArr
                };
                return root.ToString(Formatting.None);
            }
            catch
            {
                return "";
            }
        }

        public bool ExecuteEngineFeatureAction(string featureId, string action, int dropdownIndex = -1)
        {
            if (string.IsNullOrEmpty(featureId)) return false;
            try
            {
                var collected = CollectAllRemoteFeatures();
                FeatureItem target = null;
                for (int i = 0; i < collected.Count; i++)
                {
                    if (string.Equals(collected[i].Item.Id, featureId, StringComparison.Ordinal))
                    {
                        target = collected[i].Item;
                        break;
                    }
                }
                if (target == null) return false;

                if (string.Equals(action, "dropdown", StringComparison.OrdinalIgnoreCase) && target.DropdownFactory != null)
                {
                    DropdownSpec dd = target.DropdownFactory();
                    string[] opts = dd?.GetOptions?.Invoke();
                    if (dd != null && opts != null && opts.Length > 0 && dd.OnSelectIndex != null)
                    {
                        int clamped = Math.Max(0, Math.Min(opts.Length - 1, dropdownIndex));
                        dd.OnSelectIndex(clamped);
                        SaveAllConfig();
                        return true;
                    }
                    return false;
                }

                if (target.OnPrimary != null)
                {
                    target.OnPrimary();
                    SaveAllConfig();
                    return true;
                }

                if (target.DropdownFactory != null && dropdownIndex >= 0)
                {
                    DropdownSpec dd = target.DropdownFactory();
                    string[] opts = dd?.GetOptions?.Invoke();
                    if (dd != null && opts != null && opts.Length > 0 && dd.OnSelectIndex != null)
                    {
                        int clamped = Math.Max(0, Math.Min(opts.Length - 1, dropdownIndex));
                        dd.OnSelectIndex(clamped);
                        SaveAllConfig();
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal List<NullAgentLib.MenuEntry> BuildNullAgentMenuEntries()
        {
            var list = new List<NullAgentLib.MenuEntry>(160);
            try
            {
                var collected = CollectAllRemoteFeatures();
                for (int i = 0; i < collected.Count; i++)
                {
                    FeatureItem it = collected[i].Item;
                    if (it == null || string.IsNullOrEmpty(it.Id)) continue;
                    if (it.Id.StartsWith("ai_null_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (it.OnPrimary == null) continue;
                    string cleanTitle = StripRichTags(it.Title ?? it.Id);
                    if (string.IsNullOrWhiteSpace(cleanTitle)) continue;
                    FeatureItem captured = it;
                    list.Add(new NullAgentLib.MenuEntry
                    {
                        Name = cleanTitle,
                        Known = captured.IsToggle,
                        State = captured.IsToggle && captured.IsOn != null ? captured.IsOn : null,
                        Toggle = () =>
                        {
                            captured.OnPrimary?.Invoke();
                            SaveAllConfig();
                        }
                    });
                }
            }
            catch { }
            return list;
        }

        internal void SetModeFromAgent(int modeId)
        {
            SetMode(modeId);
        }
    }
}
