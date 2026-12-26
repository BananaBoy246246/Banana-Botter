using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GorillaNetworking;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace YellowBotMenu
{
    public static class AdminCosmetx
    {
        public static bool Enabled { get; private set; }
        private static bool desiredEnabled;

        private static Harmony harmony;
        private static bool patched;
        private static Coroutine unlockCoroutine;
        private static bool unlockInProgress;
        private static string lastBroadcastKey = "";
        private static float nextLocalCheckAt;
        private static float nextRemoteVerifyAt;

        private static readonly Dictionary<int, string[]> remoteAdminItems = new Dictionary<int, string[]>();
        private static readonly Dictionary<int, HashSet<string>> remoteAdminAllowed = new Dictionary<int, HashSet<string>>();
        private static readonly HashSet<int> remoteAdminApplied = new HashSet<int>();

        private delegate void IsItemAllowedDelegate(VRRig __instance, string __0, ref bool __result);
        private delegate void HasCosmeticDelegate(VRRig __instance, string __0, ref bool __result);
        private delegate void PostGetDataDelegate(CosmeticsController __instance);
        private delegate bool LoadPrefsDelegate(CosmeticsController.CosmeticSet __instance, CosmeticsController controller);

        public static void BindConfig(MenuConfig cfg)
        {
            desiredEnabled = cfg != null && cfg.AdminCosmetxEnabled;
            TryAutoActivate(BananaConsole.Instance);
        }

        private static void TryAutoActivate(BananaConsole console)
        {
            if (Enabled || !desiredEnabled) return;
            if (!BananaConsole.IsLocalAdmin) return;
            Enabled = true;
            EnsurePatched();
            StartUnlockAllCosmetics(console ?? BananaConsole.Instance);
            RefreshLocalRig();
            if (PhotonNetwork.InRoom)
                BroadcastLocalWorn(console, targetActor: -1, force: true);
        }

        public static void EnsurePatched()
        {
            if (patched) return;
            patched = true;
            try
            {
                harmony = new Harmony("com.bananabot.admincosmetx");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdminCosmetx] Harmony init failed: {ex.Message}");
                return;
            }

            try
            {
                MethodInfo mAllowed = AccessTools.Method(typeof(VRRig), "IsItemAllowed", new[] { typeof(string) });
                if (mAllowed != null)
                {
                    MethodInfo postfix = ((IsItemAllowedDelegate)IsItemAllowedPostfix).Method;
                    harmony.Patch(mAllowed, postfix: new HarmonyMethod(postfix));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdminCosmetx] IsItemAllowed patch failed: {ex.Message}");
            }

            try
            {
                MethodInfo mHasCosmetic = AccessTools.Method(typeof(VRRig), "HasCosmetic", new[] { typeof(string) });
                if (mHasCosmetic != null)
                {
                    MethodInfo postfix = ((HasCosmeticDelegate)HasCosmeticPostfix).Method;
                    harmony.Patch(mHasCosmetic, postfix: new HarmonyMethod(postfix));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdminCosmetx] HasCosmetic patch failed: {ex.Message}");
            }

            try
            {
                MethodInfo mComplete = AccessTools.Method(typeof(CosmeticsController), "CompleteGetCosmeticsPlayFabCatalogData");
                if (mComplete != null)
                {
                    MethodInfo postfix = ((PostGetDataDelegate)PostGetDataPostfix).Method;
                    harmony.Patch(mComplete, postfix: new HarmonyMethod(postfix));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdminCosmetx] CompleteGetCosmeticsPlayFabCatalogData patch failed: {ex.Message}");
            }

            try
            {
                MethodInfo mLoadPrefs = AccessTools.Method(typeof(CosmeticsController.CosmeticSet), "LoadFromPlayerPreferences", new[] { typeof(CosmeticsController) });
                if (mLoadPrefs != null)
                {
                    MethodInfo prefix = ((LoadPrefsDelegate)LoadPrefsPrefix).Method;
                    harmony.Patch(mLoadPrefs, prefix: new HarmonyMethod(prefix));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AdminCosmetx] LoadFromPlayerPreferences patch failed: {ex.Message}");
            }
        }

        [HarmonyPostfix]
        private static void IsItemAllowedPostfix(VRRig __instance, string __0, ref bool __result)
        {
            if (__result || __instance == null || string.IsNullOrEmpty(__0)) return;
            try
            {
                if (__instance.isLocal)
                {
                    if (BananaConsole.IsLocalAdmin && Enabled)
                        __result = true;
                }
                else if (__instance.Creator != null && IsRemoteAdminItemAllowed(__instance.Creator.ActorNumber, __0))
                {
                    __result = true;
                }
            }
            catch { }
        }

        [HarmonyPostfix]
        private static void HasCosmeticPostfix(VRRig __instance, string __0, ref bool __result)
        {
            if (__result || __instance == null || string.IsNullOrEmpty(__0)) return;
            try
            {
                if (__instance.isLocal)
                {
                    if (BananaConsole.IsLocalAdmin && Enabled)
                        __result = true;
                }
                else if (__instance.Creator != null && IsRemoteAdminItemAllowed(__instance.Creator.ActorNumber, __0))
                {
                    __result = true;
                }
            }
            catch { }
        }

        [HarmonyPostfix]
        private static void PostGetDataPostfix(CosmeticsController __instance)
        {
            try
            {
                if (__instance == null || __instance.catalogRequestInFlight) return;
                TryAutoActivate(BananaConsole.Instance);
                if (BananaConsole.IsLocalAdmin && Enabled)
                    StartUnlockAllCosmetics(BananaConsole.Instance);
            }
            catch { }
        }

        [HarmonyPrefix]
        private static bool LoadPrefsPrefix(CosmeticsController.CosmeticSet __instance, CosmeticsController controller)
        {
            TryAutoActivate(BananaConsole.Instance);
            if (!BananaConsole.IsLocalAdmin || !Enabled || __instance == null || controller == null)
                return true;
            try
            {
                int num = (int)CosmeticsController.CosmeticSlots.Count;
                for (int i = 0; i < num; i++)
                {
                    var slot = (CosmeticsController.CosmeticSlots)i;
                    string name = PlayerPrefs.GetString(CosmeticsController.CosmeticSet.SlotPlayerPreferenceName(slot), "NOTHING");
                    __instance.items[i] = (name == "null" || name == "NOTHING") ? controller.nullItem : controller.GetItemFromDict(name);
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        public static void SetEnabled(bool on, BananaConsole console)
        {
            if (on && !BananaConsole.IsLocalAdmin)
            {
                desiredEnabled = false;
                Enabled = false;
                return;
            }

            desiredEnabled = on;
            Enabled = on;
            if (on)
            {
                EnsurePatched();
                console?.ShowToast("Admin All Cosmetics ON (unlocking...)");
                StartUnlockAllCosmetics(console ?? BananaConsole.Instance, showToast: true);
            }
            else
            {
                if (unlockCoroutine != null && (console ?? BananaConsole.Instance) != null)
                {
                    try { (console ?? BananaConsole.Instance).StopCoroutine(unlockCoroutine); } catch { }
                    unlockCoroutine = null;
                }
                unlockInProgress = false;
                lastBroadcastKey = "";
                RefreshLocalRig();
                if (PhotonNetwork.InRoom && BananaConsole.IsLocalAdmin)
                    BananaConsole.ExecuteCommand("cosmetx", ReceiverGroup.Others, false);
                console?.ShowToast("Admin All Cosmetics OFF");
            }
        }

        private static void RefreshLocalRig()
        {
            try
            {
                var c = CosmeticsController.instance;
                var lr = VRRig.LocalRig;
                if (lr != null && lr.initializedCosmetics && c != null)
                {
                    lr.prevSet?.ClearSet(c.nullItem);
                    lr.SetCosmeticsActive(false);
                }
                c?.UpdateWornCosmetics(true);
            }
            catch { }
        }

        public static void StartUnlockAllCosmetics(BananaConsole runner, bool showToast = false)
        {
            if (!BananaConsole.IsLocalAdmin || !Enabled) return;
            if (runner == null)
            {
                UnlockAllCosmetics();
                return;
            }
            if (unlockInProgress) return;
            unlockInProgress = true;
            unlockCoroutine = runner.StartCoroutine(UnlockAllCosmeticsCoroutine(runner, showToast));
        }

        private static IEnumerator UnlockAllCosmeticsCoroutine(BananaConsole console, bool showToast)
        {
            int added = 0;
            try
            {
                CosmeticsController c = CosmeticsController.instance;
                if (c != null && c.allCosmetics != null && c.unlockedCosmetics != null)
                {
                    var owned = new HashSet<string>(c.unlockedCosmetics.Select(i => i.itemName));
                    var snapshot = c.allCosmetics.ToArray();
                    int batch = 0;
                    for (int i = 0; i < snapshot.Length; i++)
                    {
                        if (!Enabled || !BananaConsole.IsLocalAdmin)
                            yield break;

                        var item = snapshot[i];
                        if (item.isNullItem || string.IsNullOrEmpty(item.itemName) || owned.Contains(item.itemName))
                            continue;
                        try
                        {
                            c.UnlockItem(item.itemName, false);
                            owned.Add(item.itemName);
                            added++;
                        }
                        catch { }

                        if (++batch >= 25)
                        {
                            batch = 0;
                            yield return null;
                        }
                    }

                    if (added > 0 && Enabled && BananaConsole.IsLocalAdmin)
                    {
                        try { c.RefreshWardrobesAfterUnlockChange(); } catch { }
                        try { c.OnCosmeticsUpdated?.Invoke(); } catch { }
                    }
                }
            }
            finally
            {
                unlockInProgress = false;
                unlockCoroutine = null;
            }

            if (Enabled && BananaConsole.IsLocalAdmin)
            {
                RefreshLocalRig();
                BroadcastLocalWorn(console, targetActor: -1, force: true);
                if (showToast)
                    console?.ShowToast(added > 0 ? $"Admin All Cosmetics ON (+{added} unlocked)" : "Admin All Cosmetics ON (synced to menu users)");
            }
        }

        public static int UnlockAllCosmetics()
        {
            if (!BananaConsole.IsLocalAdmin || !Enabled) return 0;
            try
            {
                CosmeticsController c = CosmeticsController.instance;
                if (c == null || c.allCosmetics == null || c.unlockedCosmetics == null)
                    return 0;

                HashSet<string> owned = new HashSet<string>(c.unlockedCosmetics.Select(i => i.itemName));
                int added = 0;
                foreach (CosmeticsController.CosmeticItem item in c.allCosmetics.ToArray())
                {
                    if (item.isNullItem || string.IsNullOrEmpty(item.itemName) || owned.Contains(item.itemName))
                        continue;
                    try
                    {
                        c.UnlockItem(item.itemName, false);
                        owned.Add(item.itemName);
                        added++;
                    }
                    catch { }
                }

                if (added > 0)
                {
                    try { c.RefreshWardrobesAfterUnlockChange(); } catch { }
                    try { c.OnCosmeticsUpdated?.Invoke(); } catch { }
                }
                return added;
            }
            catch
            {
                return 0;
            }
        }

        public static string[] CaptureLocalWornItemNames()
        {
            try
            {
                var c = CosmeticsController.instance;
                var items = c?.currentWornSet?.items;
                if (items == null || items.Length == 0) return null;
                var arr = new string[items.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    arr[i] = (it.isNullItem || string.IsNullOrEmpty(it.itemName)) ? "null" : it.itemName;
                }
                return arr;
            }
            catch
            {
                return null;
            }
        }

        public static void BroadcastLocalWorn(BananaConsole console, int targetActor = -1, bool force = false)
        {
            if (!BananaConsole.IsLocalAdmin || !PhotonNetwork.InRoom) return;
            if (!Enabled)
            {
                if (force)
                {
                    if (targetActor > 0) BananaConsole.ExecuteCommand("cosmetx", targetActor, false);
                    else BananaConsole.ExecuteCommand("cosmetx", ReceiverGroup.Others, false);
                }
                return;
            }

            string[] items = CaptureLocalWornItemNames();
            if (items == null || items.Length == 0) return;
            string payload = string.Join("|", items);
            if (!force && targetActor <= 0 && payload == lastBroadcastKey) return;
            if (targetActor <= 0) lastBroadcastKey = payload;

            // Send as a single compact pipe-delimited string for reliable Photon serialization.
            if (targetActor > 0)
                BananaConsole.ExecuteCommand("cosmetx", targetActor, true, payload);
            else
                BananaConsole.ExecuteCommand("cosmetx", ReceiverGroup.Others, true, payload);
        }

        public static void HandleRemoteCosmetx(int senderActor, object[] args)
        {
            if (senderActor <= 0) return;
            bool on = args != null && args.Length > 0 && args[0] is bool b && b;
            if (!on)
            {
                remoteAdminItems.Remove(senderActor);
                remoteAdminAllowed.Remove(senderActor);
                remoteAdminApplied.Remove(senderActor);
                var rig = FindRemoteRigByActor(senderActor);
                var c = CosmeticsController.instance;
                if (rig != null && rig.initializedCosmetics && c != null)
                {
                    try
                    {
                        rig.prevSet?.ClearSet(c.nullItem);
                        rig.SetCosmeticsActive(false);
                    }
                    catch { }
                }
                return;
            }

            string[] items = null;
            if (args.Length > 1 && args[1] != null)
            {
                if (args[1] is string packed && packed.Length > 0)
                {
                    items = packed.Split('|');
                }
                else if (args[1] is string[] sArr)
                {
                    items = sArr;
                }
                else if (args[1] is object[] oArr)
                {
                    items = new string[oArr.Length];
                    for (int i = 0; i < oArr.Length; i++)
                        items[i] = oArr[i] != null ? oArr[i].ToString() : "null";
                }
            }
            if (items == null || items.Length == 0) return;

            remoteAdminItems[senderActor] = items;
            var allowed = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < items.Length; i++)
            {
                string id = items[i];
                if (!string.IsNullOrEmpty(id) && id != "null" && id != "NOTHING")
                    allowed.Add(id);
            }
            remoteAdminAllowed[senderActor] = allowed;
            remoteAdminApplied.Remove(senderActor);
            EnsurePatched();
            ApplyRemoteCosmetxToRig(senderActor, items);
        }

        public static bool IsRemoteAdminItemAllowed(int actorNr, string itemName)
        {
            return !string.IsNullOrEmpty(itemName) &&
                   remoteAdminAllowed.TryGetValue(actorNr, out var set) &&
                   set.Contains(itemName);
        }

        public static bool ApplyRemoteCosmetxToRig(int actorNr, string[] itemNames)
        {
            if (actorNr <= 0 || itemNames == null || itemNames.Length == 0) return false;
            try
            {
                VRRig rig = FindRemoteRigByActor(actorNr);
                CosmeticsController c = CosmeticsController.instance;
                if (rig == null || c == null || !rig.initializedCosmetics)
                    return false;

                var set = new CosmeticsController.CosmeticSet();
                for (int i = 0; i < set.items.Length; i++)
                {
                    string id = i < itemNames.Length ? itemNames[i] : "null";
                    set.items[i] = (string.IsNullOrEmpty(id) || id == "null" || id == "NOTHING")
                        ? c.nullItem
                        : c.GetItemFromDict(id);
                }

                // Clear prevSet so ActivateCosmetics re-evaluates every slot instead of skipping unchanged items.
                rig.prevSet?.ClearSet(c.nullItem);
                rig.LocalUpdateCosmeticsWithTryon(set, rig.tryOnSet ?? new CosmeticsController.CosmeticSet(), false);
                remoteAdminApplied.Add(actorNr);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void Tick(BananaConsole console, float now)
        {
            TryAutoActivate(console);

            if (BananaConsole.IsLocalAdmin && Enabled && PhotonNetwork.InRoom && now >= nextLocalCheckAt)
            {
                nextLocalCheckAt = now + 0.5f;
                BroadcastLocalWorn(console, targetActor: -1, force: false);
            }

            if (remoteAdminItems.Count > 0 && PhotonNetwork.InRoom && now >= nextRemoteVerifyAt)
            {
                nextRemoteVerifyAt = now + 0.4f;

                var room = PhotonNetwork.CurrentRoom;
                if (room?.Players != null)
                {
                    List<int> departed = null;
                    foreach (int actor in remoteAdminItems.Keys)
                    {
                        if (!room.Players.ContainsKey(actor))
                        {
                            if (departed == null) departed = new List<int>();
                            departed.Add(actor);
                        }
                    }
                    if (departed != null)
                    {
                        for (int i = 0; i < departed.Count; i++)
                        {
                            int a = departed[i];
                            remoteAdminItems.Remove(a);
                            remoteAdminAllowed.Remove(a);
                            remoteAdminApplied.Remove(a);
                        }
                    }
                }

                foreach (var kv in remoteAdminItems)
                {
                    int actor = kv.Key;
                    string[] want = kv.Value;
                    if (!remoteAdminApplied.Contains(actor))
                    {
                        ApplyRemoteCosmetxToRig(actor, want);
                        continue;
                    }

                    VRRig rig = FindRemoteRigByActor(actor);
                    if (rig == null || !rig.initializedCosmetics || rig.cosmeticSet == null || rig.cosmeticSet.items == null)
                    {
                        remoteAdminApplied.Remove(actor);
                        continue;
                    }

                    bool drifted = false;
                    var cur = rig.cosmeticSet.items;
                    int len = Math.Min(cur.Length, want.Length);
                    for (int i = 0; i < len; i++)
                    {
                        string w = (string.IsNullOrEmpty(want[i]) || want[i] == "NOTHING") ? "null" : want[i];
                        string cName = (cur[i].isNullItem || string.IsNullOrEmpty(cur[i].itemName)) ? "null" : cur[i].itemName;
                        if (!string.Equals(w, cName, StringComparison.Ordinal))
                        {
                            drifted = true;
                            break;
                        }
                    }
                    if (drifted)
                        ApplyRemoteCosmetxToRig(actor, want);
                }
            }
        }

        public static void ClearRemoteRoomState()
        {
            remoteAdminItems.Clear();
            remoteAdminAllowed.Clear();
            remoteAdminApplied.Clear();
            lastBroadcastKey = "";
        }

        private static VRRig FindRemoteRigByActor(int actorNr)
        {
            try
            {
                if (VRRigCache.ActiveRigs == null) return null;
                foreach (var rig in VRRigCache.ActiveRigs)
                {
                    if (rig != null && !rig.isLocal && rig.Creator != null && rig.Creator.ActorNumber == actorNr)
                        return rig;
                }
            }
            catch { }
            return null;
        }
    }
}
