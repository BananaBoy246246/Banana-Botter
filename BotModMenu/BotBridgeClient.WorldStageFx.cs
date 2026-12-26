using System;
using System.Collections.Generic;
using System.Reflection;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        public static readonly string[] WearableLightshowLabels =
        {
            "Off", "Strobe Wave", "Slot Chase", "Binary Ripple", "Beat Sync"
        };

        public static readonly string[] JamBandModeLabels =
        {
            "Off", "Acoustic Jam", "Rock Groove", "Drumline Cascade", "Bongo Rhythm"
        };

        // Public Beta state flags & mode selectors (31 approved features: #1-25, #29, #31-35)
        public bool PaperPlaneSquadLoop;
        public bool ArtilleryBarrageLoop;
        public bool PhotoBoothLoop;
        public bool LckCameraDirectorOn;
        public bool ArcadeCabinetLoop;
        public bool GrFlashStrobeLoop;
        public bool GrLanternLoop;
        public bool GrShieldLoop;
        public bool SiGadgetShowLoop;
        public bool SpinnerTurboLoop;
        public bool MetroSpotlightLoop;
        public bool BubbleCloudLoop;
        public bool PartyWizardLoop;
        public int WearableLightshowMode;
        public int JamBandMode;
        public bool ToyCarFleetLoop;
        public bool FishingFlockLoop;
        public bool InsectSwarmLoop;
        public bool KitePinwheelLoop;
        public bool ShoppingCartLoop;
        public bool XRaySkeletonOn;
        public int XRayMaterialIndex;
        public bool GhostPalLoop;
        public bool BatteryCrankLoop;
        public bool IdCardScannerLoop;
        public bool DashYoyoLoop;
        public bool AtmKioskSparkleLoop;
        public bool FlagCauldronLoop;
        public bool VotingCardLoop;
        public bool FingerFlagLoop;
        public bool WorldClockLoop;

        private int paperPlaneSquadSeq;
        private int cachedDrumCount = 2;
        private float lastDrumCountScanAt = -100f;
        private int localDrumCursor;
        private int localWearableLastApplied = -1;
        private bool fishReelToggle;
        private int flagCauldronCursor;
        private bool votingCardState;
        private int batteryPhaseCursor;
        private float spinnerAngleAccum;
        private GameObject swarmGuideGo;

        // Per-feature rate-limit timestamps
        private float lastPaperPlaneAt = -10f;
        private float lastArtilleryAt = -10f;
        private float lastPhotoBoothAt = -10f;
        private float lastArcadeDemoAt = -10f;
        private float lastGrFlashAt = -10f;
        private float lastGrLanternAt = -10f;
        private float lastGrShieldAt = -10f;
        private float lastSiGadgetAt = -10f;
        private float lastSpinnerAt = -10f;
        private float lastSpotlightAt = -10f;
        private float lastBubbleCloudAt = -10f;
        private float lastPartyWizardAt = -10f;
        private float lastWearableSyncAt = -10f;
        private float lastLocalDrumAt = -10f;
        private float lastToyCarAt = -10f;
        private float lastFishingFlockAt = -10f;
        private float lastInsectSwarmAt = -10f;
        private float lastKitePinwheelAt = -10f;
        private float lastShoppingCartAt = -10f;
        private float lastSecondLookAt = -10f;
        private float lastGhostPalAt = -10f;
        private float lastBatteryCrankAt = -10f;
        private float lastIdScannerAt = -10f;
        private float lastDashYoyoAt = -10f;
        private float lastAtmKioskAt = -10f;
        private float lastFlagCauldronAt = -10f;
        private float lastVotingCardAt = -10f;
        private float lastFingerFlagAt = -10f;
        private float lastWorldClockAt = -10f;

        // Cached defaults restored on disable
        private readonly Dictionary<int, float> origPinwheelMaxSpin = new Dictionary<int, float>();
        private readonly Dictionary<int, float> origPinwheelMult = new Dictionary<int, float>();
        private readonly Dictionary<int, float> origClockDeflection = new Dictionary<int, float>();
        private readonly Dictionary<int, float> origClockSpeed = new Dictionary<int, float>();

        // Cached reflection lookups (never access private game fields directly)
        private static readonly Dictionary<string, Type> wsTypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MethodInfo> wsMethodCache = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, FieldInfo> wsFieldCache = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, PropertyInfo> wsPropCache = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, UnityEngine.Object[]> wsObjCache = new Dictionary<string, UnityEngine.Object[]>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> wsObjCacheAt = new Dictionary<string, float>(StringComparer.Ordinal);

        private static Type WsFindType(string typeName)
        {
            if (wsTypeCache.TryGetValue(typeName, out var cached)) return cached;
            var t = AccessTools.TypeByName(typeName);
            wsTypeCache[typeName] = t;
            return t;
        }

        private static MethodInfo WsMethod(Type t, string name)
        {
            if (t == null) return null;
            string key = t.FullName + "::" + name;
            if (wsMethodCache.TryGetValue(key, out var mi)) return mi;
            mi = AccessTools.Method(t, name);
            wsMethodCache[key] = mi;
            return mi;
        }

        private static FieldInfo WsField(Type t, string name)
        {
            if (t == null) return null;
            string key = t.FullName + "." + name;
            if (wsFieldCache.TryGetValue(key, out var fi)) return fi;
            const BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            for (Type cur = t; cur != null; cur = cur.BaseType)
            {
                fi = cur.GetField(name, bf);
                if (fi != null) break;
            }
            wsFieldCache[key] = fi;
            return fi;
        }

        private static PropertyInfo WsProp(Type t, string name)
        {
            if (t == null) return null;
            string key = t.FullName + "#" + name;
            if (wsPropCache.TryGetValue(key, out var pi)) return pi;
            const BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            for (Type cur = t; cur != null; cur = cur.BaseType)
            {
                pi = cur.GetProperty(name, bf);
                if (pi != null) break;
            }
            wsPropCache[key] = pi;
            return pi;
        }

        private static UnityEngine.Object[] WsFindObjects(string typeName, float maxAgeSec = 3.0f)
        {
            float now = Time.realtimeSinceStartup;
            if (wsObjCache.TryGetValue(typeName, out var cached) &&
                wsObjCacheAt.TryGetValue(typeName, out var at) &&
                (now - at) < maxAgeSec && cached != null)
            {
                return cached;
            }
            var t = WsFindType(typeName);
            if (t == null || !typeof(UnityEngine.Object).IsAssignableFrom(t))
            {
                wsObjCache[typeName] = Array.Empty<UnityEngine.Object>();
                wsObjCacheAt[typeName] = now;
                return Array.Empty<UnityEngine.Object>();
            }
            UnityEngine.Object[] arr;
            try { arr = UnityEngine.Object.FindObjectsByType(t, FindObjectsInactive.Exclude, FindObjectsSortMode.None) ?? Array.Empty<UnityEngine.Object>(); }
            catch { arr = Array.Empty<UnityEngine.Object>(); }
            wsObjCache[typeName] = arr;
            wsObjCacheAt[typeName] = now;
            return arr;
        }

        private static object WsGetMember(object target, string name)
        {
            if (target == null) return null;
            var t = target.GetType();
            var fi = WsField(t, name);
            if (fi != null) { try { return fi.GetValue(target); } catch { return null; } }
            var pi = WsProp(t, name);
            if (pi != null && pi.CanRead) { try { return pi.GetValue(target, null); } catch { return null; } }
            return null;
        }

        private static bool WsSetMember(object target, string name, object value)
        {
            if (target == null) return false;
            var t = target.GetType();
            var fi = WsField(t, name);
            if (fi != null && !fi.IsInitOnly) { try { fi.SetValue(target, value); return true; } catch { return false; } }
            var pi = WsProp(t, name);
            if (pi != null && pi.CanWrite) { try { pi.SetValue(target, value, null); return true; } catch { return false; } }
            return false;
        }

        private static bool WsInvoke(object target, string methodName, params object[] args)
        {
            if (target == null) return false;
            try
            {
                var t = target.GetType();
                var methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                int argc = args != null ? args.Length : 0;
                for (int i = 0; i < methods.Length; i++)
                {
                    var m = methods[i];
                    if (m.Name != methodName) continue;
                    var ps = m.GetParameters();
                    if (ps.Length != argc) continue;
                    m.Invoke(target, args);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static void WsPulseChildFx(Component comp, bool playAudio = true)
        {
            if (comp == null) return;
            try
            {
                var pss = comp.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < pss.Length; i++)
                {
                    var ps = pss[i];
                    if (ps == null) continue;
                    if (!ps.gameObject.activeSelf) ps.gameObject.SetActive(true);
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Play(true);
                }
            }
            catch { }
            if (playAudio)
            {
                try
                {
                    var audios = comp.GetComponentsInChildren<AudioSource>(true);
                    for (int i = 0; i < audios.Length; i++)
                    {
                        var a = audios[i];
                        if (a != null && a.clip != null && a.gameObject.activeInHierarchy)
                        {
                            a.time = 0f;
                            a.Play();
                            break;
                        }
                    }
                }
                catch { }
            }
        }

        private static bool WsHasLocalAuthority(object target)
        {
            if (target == null) return false;
            try
            {
                object ge = WsGetMember(target, "gameEntity");
                if (ge != null)
                {
                    var mi = WsMethod(ge.GetType(), "IsAuthority");
                    if (mi != null && mi.GetParameters().Length == 0)
                        return Convert.ToBoolean(mi.Invoke(ge, null));
                    object heldObj = WsGetMember(ge, "heldByActorNumber");
                    if (heldObj != null && PhotonNetwork.LocalPlayer != null)
                        return Convert.ToInt32(heldObj) == PhotonNetwork.LocalPlayer.ActorNumber;
                }
            }
            catch { }
            return false;
        }

        private int GetLocalMusicDrumCount()
        {
            float now = Time.realtimeSinceStartup;
            if (now - lastDrumCountScanAt < 5.0f) return cachedDrumCount;
            lastDrumCountScanAt = now;
            try
            {
                var gt = WsFindType("GorillaTagger");
                object inst = gt != null ? WsProp(gt, "Instance")?.GetValue(null, null) : null;
                object offlineRig = inst != null ? WsGetMember(inst, "offlineVRRig") : null;
                if (offlineRig != null && WsGetMember(offlineRig, "musicDrums") is Array arr && arr.Length > 0)
                {
                    cachedDrumCount = Mathf.Clamp(arr.Length, 1, 16);
                    return cachedDrumCount;
                }
            }
            catch { }
            return cachedDrumCount;
        }

        private Vector3 GetLocalRigAnchorPos()
        {
            var cam = Camera.main;
            if (cam != null) return cam.transform.position;
            return Vector3.zero;
        }

        private Vector3 GetActiveBotCentroidOrLocal()
        {
            try
            {
                var myPos = GetLocalRigAnchorPos();
                var actors = GetOwnBotActorsSnapshot();
                if (actors != null && actors.Length > 0)
                {
                    var rigType = WsFindType("VRRigCache");
                    if (rigType != null)
                    {
                        var objs = WsFindObjects("VRRig", 2.0f);
                        Vector3 sum = Vector3.zero;
                        int hits = 0;
                        for (int i = 0; i < objs.Length; i++)
                        {
                            var c = objs[i] as Component;
                            if (c == null) continue;
                            object creator = WsGetMember(c, "creator");
                            if (creator == null) continue;
                            object anObj = WsGetMember(creator, "ActorNumber");
                            if (anObj == null) continue;
                            int an = Convert.ToInt32(anObj);
                            for (int j = 0; j < actors.Length; j++)
                            {
                                if (actors[j] == an)
                                {
                                    sum += c.transform.position;
                                    hits++;
                                    break;
                                }
                            }
                        }
                        if (hits > 0) return sum / hits;
                    }
                }
                return myPos;
            }
            catch { return GetLocalRigAnchorPos(); }
        }

        private void ResetWorldStageFx()
        {
            PaperPlaneSquadLoop = false;
            ArtilleryBarrageLoop = false;
            PhotoBoothLoop = false;
            LckCameraDirectorOn = false;
            ArcadeCabinetLoop = false;
            GrFlashStrobeLoop = false;
            GrLanternLoop = false;
            GrShieldLoop = false;
            SiGadgetShowLoop = false;
            SpinnerTurboLoop = false;
            MetroSpotlightLoop = false;
            BubbleCloudLoop = false;
            PartyWizardLoop = false;
            WearableLightshowMode = 0;
            JamBandMode = 0;
            ToyCarFleetLoop = false;
            FishingFlockLoop = false;
            InsectSwarmLoop = false;
            KitePinwheelLoop = false;
            ShoppingCartLoop = false;
            XRaySkeletonOn = false;
            GhostPalLoop = false;
            BatteryCrankLoop = false;
            IdCardScannerLoop = false;
            DashYoyoLoop = false;
            AtmKioskSparkleLoop = false;
            FlagCauldronLoop = false;
            VotingCardLoop = false;
            FingerFlagLoop = false;
            WorldClockLoop = false;

            ApplyLocalWearableStateBits(0);
            RestorePinwheelDefaults();
            RestoreClockDefaults();
            CleanupSwarmGuide();
        }

        private void TickWorldStageFx(float now)
        {
            if (PaperPlaneSquadLoop && now - lastPaperPlaneAt >= 1.65f) TriggerPaperPlaneSquadron();
            if (ArtilleryBarrageLoop && now - lastArtilleryAt >= 1.25f) TriggerArtilleryBarrage();
            if (PhotoBoothLoop && now - lastPhotoBoothAt >= 1.60f) TriggerPhotoBoothSnap();
            if (LckCameraDirectorOn) TickLckCameraDirector();
            if (ArcadeCabinetLoop && now - lastArcadeDemoAt >= 1.40f) TriggerArcadeCabinetDemo();
            if (GrFlashStrobeLoop && now - lastGrFlashAt >= 1.05f) TriggerGrFlashStrobe();
            if (GrLanternLoop && now - lastGrLanternAt >= 1.25f) TriggerGrLanternPulse();
            if (GrShieldLoop && now - lastGrShieldAt >= 0.95f) TriggerGrShieldDeflect();
            if (SiGadgetShowLoop && now - lastSiGadgetAt >= 1.05f) TriggerSiGadgetShow();
            if (SpinnerTurboLoop && now - lastSpinnerAt >= 0.85f) TriggerSpinnerTurbo();
            if (MetroSpotlightLoop && now - lastSpotlightAt >= 0.08f) TriggerMetroSpotlightShow(true);
            if (BubbleCloudLoop && now - lastBubbleCloudAt >= 0.95f) TriggerBubbleCloudParade();
            if (PartyWizardLoop && now - lastPartyWizardAt >= 1.25f) TriggerPartyWizardFanfare();
            if (WearableLightshowMode > 0 && now - lastWearableSyncAt >= 0.25f)
            {
                lastWearableSyncAt = now;
                ApplyLocalWearableStateBits(ComputeLocalWearableBits(WearableLightshowMode, now));
            }
            if (ToyCarFleetLoop && now - lastToyCarAt >= 1.55f) TriggerToyCarFleet();
            if (FishingFlockLoop && now - lastFishingFlockAt >= 1.25f) TriggerFishingFlock();
            if (InsectSwarmLoop && now - lastInsectSwarmAt >= 1.05f) TriggerInsectSwarmDirect();
            if (KitePinwheelLoop && now - lastKitePinwheelAt >= 1.10f) TriggerKitePinwheelWind();
            if (ShoppingCartLoop && now - lastShoppingCartAt >= 1.05f) TriggerShoppingCartDerby();
            if (GhostPalLoop && now - lastGhostPalAt >= 1.05f) TriggerGhostPalBounce();
            if (BatteryCrankLoop && now - lastBatteryCrankAt >= 1.25f) TriggerBatteryCrankSurge();
            if (IdCardScannerLoop && now - lastIdScannerAt >= 1.05f) TriggerIdCardScanner();
            if (DashYoyoLoop && now - lastDashYoyoAt >= 1.05f) TriggerDashYoyoTricks();
            if (AtmKioskSparkleLoop && now - lastAtmKioskAt >= 1.55f) TriggerAtmKioskSparkle();
            if (FlagCauldronLoop && now - lastFlagCauldronAt >= 1.05f) TriggerFlagCauldronWave();
            if (VotingCardLoop && now - lastVotingCardAt >= 1.05f) TriggerVotingCardApplause();
            if (FingerFlagLoop && now - lastFingerFlagAt >= 1.05f) TriggerFingerFlagTwirl();
            if (WorldClockLoop && now - lastWorldClockAt >= 1.05f) TriggerWorldClockSweep();
        }

        // #1 Paper Plane Air Squadron (Photon Event 176, 5-element validated payload)
        public void TriggerPaperPlaneSquadron()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastPaperPlaneAt < 1.60f) return;
            lastPaperPlaneAt = now;
            paperPlaneSquadSeq++;

            var objs = WsFindObjects("PaperPlaneThrowable", 2.0f);
            bool sentEvent = false;
            try
            {
                var ppType = WsFindType("PaperPlaneThrowable");
                var kField = ppType != null ? WsField(ppType, "kProjectileEvent") : null;
                int projEvent = kField != null ? Convert.ToInt32(kField.GetValue(null)) : 0;

                for (int i = 0; i < objs.Length; i++)
                {
                    var comp = objs[i] as Component;
                    if (comp == null) continue;
                    object isLocalObj = WsInvokeReturn(comp, "IsLocalObject");
                    bool isLocal = isLocalObj is bool b && b;
                    if (!isLocal) continue;

                    WsPulseChildFx(comp, true);
                    if (PhotonNetwork.InRoom && projEvent != 0)
                    {
                        var heldStateObj = WsGetMember(comp, "currentState");
                        if (heldStateObj == null || !heldStateObj.GetType().IsEnum) continue;
                        var cam = Camera.main;
                        Vector3 launchPos = comp.transform.position;
                        Vector3 fwd = cam != null ? cam.transform.forward : comp.transform.forward;
                        Quaternion launchRot = Quaternion.LookRotation(fwd.sqrMagnitude > 0.01f ? fwd : Vector3.forward, Vector3.up);
                        Vector3 releaseVel = launchRot * Vector3.forward * 14f;
                        object[] evArgs = { projEvent, heldStateObj, launchPos, launchRot, releaseVel };
                        PhotonNetwork.RaiseEvent(176, evArgs, RaiseEventOptions.Default, SendOptions.SendReliable);
                        sentEvent = true;
                        break;
                    }
                }
            }
            catch { }
            PushStateImmediate();
            StatusMessage = sentEvent ? "Paper Plane Squadron launched" : "Paper Plane volley pulsed (equip plane for Event 176)";
        }

        private static object WsInvokeReturn(object target, string methodName, params object[] args)
        {
            if (target == null) return null;
            try
            {
                var t = target.GetType();
                var mi = WsMethod(t, methodName);
                if (mi != null) return mi.Invoke(target, args);
            }
            catch { }
            return null;
        }

        // #2 Artillery Cannon Barrage
        public void TriggerArtilleryBarrage()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastArtilleryAt < 1.20f) return;
            lastArtilleryAt = now;
            var objs = WsFindObjects("ArtilleryCannon");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                if (WsInvoke(c, "Fire")) count++;
                WsPulseChildFx(c, false);
            }
            StatusMessage = count > 0 ? $"Fired {count} artillery cannon(s)" : "No ArtilleryCannon in scene";
        }

        // #3 Photo Booth Remote Shutter & Print (never alters disk-save preference)
        public void TriggerPhotoBoothSnap()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastPhotoBoothAt < 1.50f) return;
            lastPhotoBoothAt = now;
            var objs = WsFindObjects("PhotoBoothCamera");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                if (WsInvoke(c, "Capture", 60f)) count++;
                WsPulseChildFx(c, true);
            }
            StatusMessage = count > 0 ? $"Photo booth shutter snapped ({count})" : "No PhotoBoothCamera in scene";
        }

        public void TriggerPhotoBoothPrint()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastPhotoBoothAt < 1.50f) return;
            lastPhotoBoothAt = now;
            var objs = WsFindObjects("PhotoBoothCamera");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                if (WsInvoke(c, "Print")) count++;
            }
            StatusMessage = count > 0 ? $"Photo booth print triggered ({count})" : "No PhotoBoothCamera in scene";
        }

        // #4 LIV / LCK Social Camera Bot Director
        public void ToggleLckCameraDirector()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            LckCameraDirectorOn = !LckCameraDirectorOn;
            var mgrs = WsFindObjects("LckSocialCameraManager");
            for (int i = 0; i < mgrs.Length; i++)
            {
                WsSetMember(mgrs[i], "cameraActive", LckCameraDirectorOn);
                WsInvoke(mgrs[i], "SetForceHidden", !LckCameraDirectorOn);
            }
            StatusMessage = LckCameraDirectorOn ? "LCK Social Camera Director ON" : "LCK Social Camera Director OFF";
        }

        public void TriggerLckCameraFocusBots()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            Vector3 target = GetActiveBotCentroidOrLocal();
            var followers = WsFindObjects("LCKSocialCameraFollower");
            int count = 0;
            for (int i = 0; i < followers.Length; i++)
            {
                var c = followers[i] as Component;
                if (c == null) continue;
                Vector3 dir = target - c.transform.position;
                if (dir.sqrMagnitude > 0.04f)
                {
                    c.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                    count++;
                }
            }
            StatusMessage = count > 0 ? "Social camera aimed at bot squad" : "No LCKSocialCameraFollower in scene";
        }

        private void TickLckCameraDirector()
        {
            Vector3 target = GetActiveBotCentroidOrLocal();
            var followers = WsFindObjects("LCKSocialCameraFollower", 4.0f);
            for (int i = 0; i < followers.Length; i++)
            {
                var c = followers[i] as Component;
                if (c == null) continue;
                Vector3 dir = target - c.transform.position;
                if (dir.sqrMagnitude > 0.04f)
                    c.transform.rotation = Quaternion.Slerp(c.transform.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), Time.deltaTime * 4f);
            }
        }

        // #5 Arcade Cabinet Sync & Demo Mode
        public void TriggerArcadeCabinetDemo()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastArcadeDemoAt < 1.35f) return;
            lastArcadeDemoAt = now;
            var objs = WsFindObjects("ArcadeMachine");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "BroadcastGameState");
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Arcade demo pulsed ({count} cabinet(s))" : "No ArcadeMachine in scene";
        }

        // #6 Ghost Reactor Flash Strobe
        public void TriggerGrFlashStrobe()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGrFlashAt < 1.00f) return;
            lastGrFlashAt = now;
            var objs = WsFindObjects("GRToolFlash");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                if (WsGetMember(c, "flash") is GameObject flashGo) flashGo.SetActive(true);
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"GR Flash strobed ({count})" : "No GRToolFlash in scene";
        }

        // #7 Ghost Reactor Lantern Pulse (authority-checked for RequestState)
        public void TriggerGrLanternPulse()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGrLanternAt < 1.20f) return;
            lastGrLanternAt = now;
            var objs = WsFindObjects("GRToolLantern");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                if (WsHasLocalAuthority(c))
                {
                    object ge = WsGetMember(c, "gameEntity");
                    object id = ge != null ? WsGetMember(ge, "id") : null;
                    if (ge != null && id != null) WsInvoke(ge, "RequestState", id, 1L);
                }
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"GR Lantern pulsed ({count})" : "No GRToolLantern in scene";
        }

        // #8 Ghost Reactor Directional Shield Wall
        public void TriggerGrShieldDeflect()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGrShieldAt < 0.90f) return;
            lastGrShieldAt = now;
            var objs = WsFindObjects("GRToolDirectionalShield");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "OnEnemyBlocked", c.transform.position + c.transform.forward);
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"GR Shield deflect pulsed ({count})" : "No GRToolDirectionalShield in scene";
        }

        // #9 Super Infection Laser Zipline & Wing Show
        public void TriggerSiGadgetShow()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastSiGadgetAt < 1.00f) return;
            lastSiGadgetAt = now;
            int count = 0;
            string[] names = { "SIGadgetLaserZipline", "SIGadgetWing", "SIGadgetTapTeleporter" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c == null) continue;
                    WsInvoke(c, "UpdateNextSelectionDisplay");
                    WsPulseChildFx(c, true);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"SI gadget show pulsed ({count})" : "No Super Infection gadgets in scene";
        }

        // #10 Manipulatable Spinner Turbo Spin
        public void TriggerSpinnerTurbo()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastSpinnerAt < 0.80f) return;
            lastSpinnerAt = now;
            spinnerAngleAccum = (spinnerAngleAccum + 135f) % 360f;
            var objs = WsFindObjects("ManipulatableSpinner");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "SetVelocity", 720f);
                WsInvoke(c, "SetAngle", spinnerAngleAccum);
                count++;
            }
            StatusMessage = count > 0 ? $"Spinner turbo boosted ({count})" : "No ManipulatableSpinner in scene";
        }

        // #11 Metropolis Spotlight Stage Show
        public void TriggerMetroSpotlightShow(bool silent = false)
        {
            if (!BananaConsole.IsLocalBetaUser) { if (!silent) StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastSpotlightAt < 0.06f) return;
            lastSpotlightAt = now;
            var objs = WsFindObjects("MetroSpotlight");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                float pan = Mathf.Sin(now * 1.4f + i * 1.1f) * 38f;
                float tilt = 18f + Mathf.Cos(now * 0.9f + i * 0.7f) * 20f;
                c.transform.localRotation = Quaternion.Euler(tilt, pan, 0f);
                WsInvoke(c, "Tick");
                count++;
            }
            if (!silent) StatusMessage = count > 0 ? $"Spotlights sweeping ({count})" : "No MetroSpotlight in scene";
        }

        // #12 Bubble Blower & Cloud Umbrella Parade
        public void TriggerBubbleCloudParade()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastBubbleCloudAt < 0.90f) return;
            lastBubbleCloudAt = now;
            int count = 0;
            string[] names = { "Bubbler", "CloudUmbrellaCloud" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c == null) continue;
                    WsPulseChildFx(c, true);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"Bubble & cloud FX pulsed ({count})" : "No Bubbler/CloudUmbrella in scene";
        }

        // #13 Party Horn & Wizard Staff Fanfare
        public void TriggerPartyWizardFanfare()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastPartyWizardAt < 1.20f) return;
            lastPartyWizardAt = now;
            int count = 0;
            string[] names = { "PartyHornTransferableObject", "WizardStaffHoldable", "ElfLauncher" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c == null) continue;
                    WsPulseChildFx(c, true);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"Party fanfare fired ({count})" : "No PartyHorn/WizardStaff/ElfLauncher in scene";
        }

        // #14 Wearable Transferrable State Lightshow
        public void SetWearableLightshowMode(int mode)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            WearableLightshowMode = Mathf.Clamp(mode, 0, WearableLightshowLabels.Length - 1);
            if (WearableLightshowMode == 0) ApplyLocalWearableStateBits(0);
            PushStateImmediate();
            StatusMessage = $"Wearable Lightshow -> {WearableLightshowLabels[WearableLightshowMode]}";
        }

        private static int ComputeLocalWearableBits(int mode, float now)
        {
            return mode switch
            {
                1 => (((int)(now * 2.5f) % 3) == 0 ? 0x00010101 : (((int)(now * 2.5f) % 3) == 1 ? 0x00020202 : 0)),
                2 => 1 << ((int)(now * 3.0f) & 7),
                3 => ((int)(now * 4.0f) & 0xFF) | 0x01,
                4 => (Mathf.Sin(now * 6.283185f) > 0.25f) ? 0x00030303 : 0x00010100,
                _ => 0
            };
        }

        private void ApplyLocalWearableStateBits(int bits)
        {
            if (bits == localWearableLastApplied) return;
            localWearableLastApplied = bits;
            try
            {
                var gt = WsFindType("GorillaTagger");
                object inst = gt != null ? WsProp(gt, "Instance")?.GetValue(null, null) : null;
                object offlineRig = inst != null ? WsGetMember(inst, "offlineVRRig") : null;
                object rs = offlineRig != null ? WsGetMember(offlineRig, "reliableState") : null;
                if (rs != null)
                {
                    WsSetMember(rs, "wearablesPackedStates", bits);
                    WsInvoke(rs, "SetIsDirty");
                }
            }
            catch { }
        }

        // #15 One-String Guitar & Drum Jam Band
        public void SetJamBandMode(int mode)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            JamBandMode = Mathf.Clamp(mode, 0, JamBandModeLabels.Length - 1);
            PushStateImmediate();
            StatusMessage = $"Jam Band -> {JamBandModeLabels[JamBandMode]}";
        }

        public void TriggerLocalDrumHit()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastLocalDrumAt < 0.60f) return;
            lastLocalDrumAt = now;
            int drumCount = GetLocalMusicDrumCount();
            int drumIdx = (localDrumCursor++) % Math.Max(1, drumCount);
            bool sent = false;
            try
            {
                if (PhotonNetwork.InRoom)
                {
                    var gt = WsFindType("GorillaTagger");
                    object inst = gt != null ? WsProp(gt, "Instance")?.GetValue(null, null) : null;
                    object rigSer = inst != null ? WsGetMember(inst, "myVRRig") : null;
                    if (rigSer != null && WsGetMember(rigSer, "View") is PhotonView pv)
                    {
                        pv.RPC("RPC_PlayDrum", RpcTarget.All, drumIdx, 0.72f);
                        sent = true;
                    }
                    else if (rigSer is PhotonView directPv)
                    {
                        directPv.RPC("RPC_PlayDrum", RpcTarget.All, drumIdx, 0.72f);
                        sent = true;
                    }
                }
            }
            catch { }
            StatusMessage = sent ? $"Drum hit #{drumIdx}" : "Join a room to play drums";
        }

        // #16 Crankable Toy Car Fleet
        public void TriggerToyCarFleet()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastToyCarAt < 1.50f) return;
            lastToyCarAt = now;
            int count = 0;
            var objs = WsFindObjects("CrankableToyCarHoldable");
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "OnCarDeployed");
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Toy car fleet triggered ({count})" : "No CrankableToyCarHoldable in scene";
        }

        // #17 Fishing Rod & Fish Flock
        public void TriggerFishingFlock()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastFishingFlockAt < 1.20f) return;
            lastFishingFlockAt = now;
            fishReelToggle = !fishReelToggle;
            int count = 0;
            var rods = WsFindObjects("FishingRod");
            for (int i = 0; i < rods.Length; i++)
            {
                var c = rods[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "SetBobFloat", fishReelToggle);
                WsInvoke(c, fishReelToggle ? "ReelIn" : "ReelOut");
                count++;
            }
            var flocks = WsFindObjects("FlockingManager");
            for (int i = 0; i < flocks.Length; i++)
            {
                var c = flocks[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, false);
                count++;
            }
            StatusMessage = count > 0 ? $"Fishing & fish flock pulsed ({count})" : "No FishingRod/FlockingManager in scene";
        }

        // #18 Butterfly & Angry Bee Swarm Director
        public void TriggerInsectSwarmDirect()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastInsectSwarmAt < 1.00f) return;
            lastInsectSwarmAt = now;
            EnsureSwarmGuide();
            swarmGuideGo.transform.position = GetActiveBotCentroidOrLocal() + Vector3.up * 1.1f;
            int count = 0;
            string[] names = { "ButterflySwarmManager", "BeeSwarmManager" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    WsInvoke(objs[i], "RegisterAvoidPoint", swarmGuideGo);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"Swarm director updated ({count})" : "No butterfly/bee swarm manager in scene";
        }

        private void EnsureSwarmGuide()
        {
            if (swarmGuideGo != null) return;
            swarmGuideGo = new GameObject("BananaSwarmGuide");
            UnityEngine.Object.DontDestroyOnLoad(swarmGuideGo);
        }

        private void CleanupSwarmGuide()
        {
            if (swarmGuideGo == null) return;
            string[] names = { "ButterflySwarmManager", "BeeSwarmManager" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n], 10f);
                for (int i = 0; i < objs.Length; i++)
                    WsInvoke(objs[i], "UnregisterAvoidPoint", swarmGuideGo);
            }
            UnityEngine.Object.Destroy(swarmGuideGo);
            swarmGuideGo = null;
        }

        // #19 Kite & Pinwheel Wind Parade
        public void TriggerKitePinwheelWind()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastKitePinwheelAt < 1.00f) return;
            lastKitePinwheelAt = now;
            int count = 0;
            var kites = WsFindObjects("KiteDynamics");
            for (int i = 0; i < kites.Length; i++)
            {
                var c = kites[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "EnableDynamics", true, false, false);
                count++;
            }
            var pins = WsFindObjects("PinwheelAnimator");
            for (int i = 0; i < pins.Length; i++)
            {
                var c = pins[i] as Component;
                if (c == null) continue;
                int id = c.GetInstanceID();
                if (!origPinwheelMaxSpin.ContainsKey(id) && WsGetMember(c, "maxSpinSpeed") is float ms)
                    origPinwheelMaxSpin[id] = ms;
                if (!origPinwheelMult.ContainsKey(id) && WsGetMember(c, "spinSpeedMultiplier") is float sm)
                    origPinwheelMult[id] = sm;
                WsSetMember(c, "maxSpinSpeed", 18f);
                WsSetMember(c, "spinSpeedMultiplier", 18f);
                count++;
            }
            StatusMessage = count > 0 ? $"Kite & pinwheel gust ({count})" : "No KiteDynamics/PinwheelAnimator in scene";
        }

        private void RestorePinwheelDefaults()
        {
            var pins = WsFindObjects("PinwheelAnimator", 10f);
            for (int i = 0; i < pins.Length; i++)
            {
                var c = pins[i] as Component;
                if (c == null) continue;
                int id = c.GetInstanceID();
                if (origPinwheelMaxSpin.TryGetValue(id, out var ms)) WsSetMember(c, "maxSpinSpeed", ms);
                if (origPinwheelMult.TryGetValue(id, out var sm)) WsSetMember(c, "spinSpeedMultiplier", sm);
            }
        }

        // #20 Shopping Cart Convoy Derby
        public void TriggerShoppingCartDerby()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastShoppingCartAt < 1.00f) return;
            lastShoppingCartAt = now;
            int count = 0;
            string[] names = { "ShoppingCart", "FakeWheelDriver" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c == null) continue;
                    WsPulseChildFx(c, true);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"Shopping cart derby pulsed ({count})" : "No ShoppingCart in scene";
        }

        // #21 Second-Look Skeleton Summon (authority/master-checked RPC with safe local fallback)
        public void TriggerSecondLookSkeleton()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastSecondLookAt < 2.00f) return;
            lastSecondLookAt = now;
            int count = 0;
            bool rpcSent = false;
            var synchs = WsFindObjects("SecondLookSkeletonSynchValues");
            for (int i = 0; i < synchs.Length; i++)
            {
                var c = synchs[i] as Component;
                if (c == null) continue;
                bool isMine = WsGetMember(c, "IsMine") is bool bm && bm;
                if (PhotonNetwork.InRoom && (isMine || PhotonNetwork.IsMasterClient))
                {
                    WsInvoke(c, "SendRPC", "RemoteActivateGhost", RpcTarget.MasterClient);
                    rpcSent = true;
                }
                count++;
            }
            var ghosts = WsFindObjects("SecondLookSkeleton");
            for (int i = 0; i < ghosts.Length; i++)
            {
                var c = ghosts[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = rpcSent ? "Second-Look Skeleton activated (Master)" : (count > 0 ? "Second-Look Skeleton local FX pulsed" : "No SecondLookSkeleton in scene");
        }

        // #22 X-Ray Skeleton Overlay
        public void ToggleXRaySkeletonOverlay()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            XRaySkeletonOn = !XRaySkeletonOn;
            var objs = WsFindObjects("XRaySkeleton");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "SetMaterialIndex", XRaySkeletonOn ? XRayMaterialIndex : 0);
                WsInvoke(c, "SimpleWork");
                count++;
            }
            StatusMessage = count > 0 ? $"X-Ray Skeleton {(XRaySkeletonOn ? "ON" : "OFF")} ({count})" : "No XRaySkeleton in scene";
        }

        public void CycleXRayMaterial()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            XRayMaterialIndex = (XRayMaterialIndex + 1) % 4;
            var objs = WsFindObjects("XRaySkeleton");
            for (int i = 0; i < objs.Length; i++)
                WsInvoke(objs[i], "SetMaterialIndex", XRayMaterialIndex);
            StatusMessage = $"X-Ray Material #{XRayMaterialIndex}";
        }

        // #23 Ghost Pal Bouncer
        public void TriggerGhostPalBounce()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastGhostPalAt < 1.00f) return;
            lastGhostPalAt = now;
            var objs = WsFindObjects("GhostPal");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Ghost Pal bounced ({count})" : "No GhostPal in scene";
        }

        // #24 Battery Charger Crank Surge
        public void TriggerBatteryCrankSurge()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastBatteryCrankAt < 1.20f) return;
            lastBatteryCrankAt = now;
            batteryPhaseCursor = (batteryPhaseCursor + 1) % 4;
            var objs = WsFindObjects("BatteryCharger");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "SetEventPhase", batteryPhaseCursor);
                WsInvoke(c, "SetChargePerCrankDegree", 0.05f);
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Battery charger phase {batteryPhaseCursor} ({count})" : "No BatteryCharger in scene";
        }

        // #25 ID Card Scanner Beep & Flash (authority-checked)
        public void TriggerIdCardScanner()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastIdScannerAt < 1.00f) return;
            lastIdScannerAt = now;
            var objs = WsFindObjects("IDCardScanner");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                bool reqAuth = WsGetMember(c, "requireAuthority") is bool ra && ra;
                if (!reqAuth || WsHasLocalAuthority(c))
                {
                    WsPulseChildFx(c, true);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"ID Scanner beeped ({count})" : "No accessible IDCardScanner in scene";
        }

        // #29 Super Infection Dash Yo-Yo Tricks
        public void TriggerDashYoyoTricks()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastDashYoyoAt < 1.00f) return;
            lastDashYoyoAt = now;
            var objs = WsFindObjects("SIGadgetDashYoyo");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Dash Yo-Yo trick pulsed ({count})" : "No SIGadgetDashYoyo in scene";
        }

        // #31 Geode ATM & Builder Kiosk Sparkle Pop (visual & refresh only - NEVER calls any purchase method)
        public void TriggerAtmKioskSparkle()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastAtmKioskAt < 1.50f) return;
            lastAtmKioskAt = now;
            int count = 0;
            var atms = WsFindObjects("GeodeAtm");
            for (int i = 0; i < atms.Length; i++)
            {
                var c = atms[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "RefreshGeodeBalance");
                WsPulseChildFx(c, true);
                count++;
            }
            var kiosks = WsFindObjects("BuilderKiosk");
            for (int i = 0; i < kiosks.Length; i++)
            {
                var c = kiosks[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "UpdateDiorama");
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"ATM & Kiosk sparkle pulsed ({count})" : "No GeodeAtm/BuilderKiosk in scene";
        }

        // #32 Flag Cauldron Color-Sync Wave
        public void TriggerFlagCauldronWave()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastFlagCauldronAt < 1.00f) return;
            lastFlagCauldronAt = now;
            flagCauldronCursor = (flagCauldronCursor + 1) % 4;
            var objs = WsFindObjects("FlagCauldronColorer");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                var fi = WsField(c.GetType(), "mode");
                if (fi != null && fi.FieldType.IsEnum)
                {
                    var vals = Enum.GetValues(fi.FieldType);
                    if (vals.Length > 0) fi.SetValue(c, vals.GetValue(flagCauldronCursor % vals.Length));
                }
                WsPulseChildFx(c, false);
                count++;
            }
            StatusMessage = count > 0 ? $"Flag Cauldron color wave ({count})" : "No FlagCauldronColorer in scene";
        }

        // #33 Voting Card Applause Squad
        public void TriggerVotingCardApplause()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastVotingCardAt < 1.00f) return;
            lastVotingCardAt = now;
            votingCardState = !votingCardState;
            var objs = WsFindObjects("VotingCard");
            int count = 0;
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "SetVisible", votingCardState, false);
                count++;
            }
            StatusMessage = count > 0 ? $"Voting cards {(votingCardState ? "shown" : "hidden")} ({count})" : "No VotingCard in scene";
        }

        // #34 Finger Flag Twirl Cheerleaders
        public void TriggerFingerFlagTwirl()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastFingerFlagAt < 1.00f) return;
            lastFingerFlagAt = now;
            int count = 0;
            var objs = WsFindObjects("FingerFlagWearable");
            for (int i = 0; i < objs.Length; i++)
            {
                var c = objs[i] as Component;
                if (c == null) continue;
                WsInvoke(c, "OnExtendStateChanged", true);
                WsPulseChildFx(c, false);
                count++;
            }
            StatusMessage = count > 0 ? $"Finger flags twirled ({count})" : "No FingerFlagWearable in scene";
        }

        // #35 World Clock Chime & Hand Sweep
        public void TriggerWorldClockSweep()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastWorldClockAt < 1.00f) return;
            lastWorldClockAt = now;
            int count = 0;
            var clocks = WsFindObjects("ClockController");
            for (int i = 0; i < clocks.Length; i++)
            {
                var c = clocks[i] as Component;
                if (c == null) continue;
                int id = c.GetInstanceID();
                if (!origClockDeflection.ContainsKey(id) && WsGetMember(c, "MaxAngleDeflection") is float defl)
                    origClockDeflection[id] = defl;
                if (!origClockSpeed.ContainsKey(id) && WsGetMember(c, "SpeedOfPendulum") is float spd)
                    origClockSpeed[id] = spd;
                WsSetMember(c, "MaxAngleDeflection", 42f);
                WsSetMember(c, "SpeedOfPendulum", 4.5f);
                WsPulseChildFx(c, true);
                count++;
            }
            var c3 = WsFindObjects("Clock3x3");
            for (int i = 0; i < c3.Length; i++)
            {
                var c = c3[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, false);
                count++;
            }
            StatusMessage = count > 0 ? $"World clock chime sweep ({count})" : "No ClockController/Clock3x3 in scene";
        }

        private void RestoreClockDefaults()
        {
            var clocks = WsFindObjects("ClockController", 10f);
            for (int i = 0; i < clocks.Length; i++)
            {
                var c = clocks[i] as Component;
                if (c == null) continue;
                int id = c.GetInstanceID();
                if (origClockDeflection.TryGetValue(id, out var defl)) WsSetMember(c, "MaxAngleDeflection", defl);
                if (origClockSpeed.TryGetValue(id, out var spd)) WsSetMember(c, "SpeedOfPendulum", spd);
            }
        }
    }
}
