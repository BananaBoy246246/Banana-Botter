using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        // Public Overhead Symbols, Badges, HUD & Extra ESP flags (for everyone)
        public bool OverheadModSymbolsEnabled = true;
        public bool OverheadModSymbolsShowSelf;
        public bool OfficialGtBadgesEnabled = true;
        public bool OfficialGtBadgeJoinToast = true;
        public bool FlaggedModJoinToast = true;
        public bool RoomSummaryHudEnabled;
        public bool BoxEspEnabled;
        public bool TracersEspEnabled;
        public bool SkeletonEspEnabled;
        public bool GamesenseRingsEnabled;
        public bool GhostReactorEspEnabled;

        private readonly Dictionary<VRRig, OverheadSymbolEntry> activeOverheadSymbols = new Dictionary<VRRig, OverheadSymbolEntry>();
        private readonly Dictionary<VRRig, BoxEspEntry> activeBoxEsp = new Dictionary<VRRig, BoxEspEntry>();
        private readonly Dictionary<VRRig, LineRenderer> activeTracersEsp = new Dictionary<VRRig, LineRenderer>();
        private readonly Dictionary<VRRig, SkeletonEspEntry> activeSkeletonEsp = new Dictionary<VRRig, SkeletonEspEntry>();
        private readonly List<ObjectEspMarker> activeObjectEspMarkers = new List<ObjectEspMarker>();
        private readonly HashSet<string> announcedGtBadges = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> announcedFlaggedMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private string lastTrackedRoomName = "";
        private float roomJoinedAtTime;
        private float lastOverheadRefreshAt = -10f;
        private float lastRoomHudRefreshAt = -10f;
        private float lastObjectEspScanAt = -10f;
        private float lastVisualEspExPruneAt = -10f;

        private GameObject roomHudRoot;
        private Text roomHudText;
        private RectTransform roomHudPlateRt;
        private Image roomHudPlateBg;

        private static readonly Dictionary<string, Texture2D> sModIconCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Texture2D> sGtBadgeIconCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static Mesh sUnitBoxLineMesh;
        private static readonly int[] sSkeletonEdgeIndices = { 0, 1, 1, 2, 1, 3, 3, 4, 1, 5, 5, 6 };

        // Static Gamesense Ring queue (written from Harmony postfix on VRRig.PlayHandTapLocal)
        private struct PendingRingSpawn
        {
            public Vector3 Position;
            public Color Color;
        }

        private sealed class ActiveRingEntry
        {
            public GameObject Go;
            public LineRenderer Line;
            public Material Mat;
            public Vector3 Center;
            public Color BaseColor;
            public float SpawnTime;
        }

        private static bool sGamesenseRingsEnabledStatic;
        private static readonly Queue<PendingRingSpawn> sPendingRings = new Queue<PendingRingSpawn>(24);
        private readonly List<ActiveRingEntry> activeRings = new List<ActiveRingEntry>(24);
        private const int MaxActiveRings = 24;
        private const int RingSegments = 24;
        private const float RingLifetime = 0.85f;

        // Cached reflection for Ghost Reactor / Critters / Super Infection ESP (zero per-frame TypeByName)
        private static bool sVisualEspExReflInit;
        private static Type sCrittersMgrType;
        private static MemberInfo sCrittersMgrInstanceMember;
        private static MemberInfo sCrittersPawnsMember;
        private static Type sGhostReactorType;
        private static MemberInfo sGhostReactorInstanceMember;
        private static MemberInfo sGhostReactorEntityMgrMember;
        private static MemberInfo sGhostReactorEntitiesMember;
        private static Type sSuperInfMgrType;
        private static MemberInfo sSuperInfMgrInstanceMember;
        private static MemberInfo sSuperInfEntityMgrMember;
        private static MemberInfo sSuperInfEntitiesMember;
        private static Type sGameEntityMgrType;
        private static MemberInfo sGameEntityListMember;

        private static Harmony sHandTapHarmony;
        private static bool sHandTapPatched;

        public static void EnsureHandTapRingPatchInstalled()
        {
            if (sHandTapPatched) return;
            sHandTapPatched = true;
            try
            {
                MethodInfo target = AccessTools.Method(typeof(VRRig), "PlayHandTapLocal", new[] { typeof(int), typeof(bool), typeof(float) });
                if (target == null) return;
                MethodInfo postfix = ((Action<VRRig, bool>)OnPlayHandTapLocalPostfix).Method;
                if (postfix == null) return;
                sHandTapHarmony = new Harmony("com.bananabot.yellowbotmenu.handtaprings");
                sHandTapHarmony.Patch(target, postfix: new HarmonyMethod(postfix));
            }
            catch { }
        }

        private static void OnPlayHandTapLocalPostfix(VRRig __instance, bool isLeftHand)
        {
            NotifyHandTapRing(__instance, isLeftHand);
        }

        public static void NotifyHandTapRing(VRRig rig, bool isLeftHand)
        {
            if (!sGamesenseRingsEnabledStatic || rig == null || rig.isLocal) return;
            try
            {
                Transform handTf = isLeftHand ? rig.leftHandTransform : rig.rightHandTransform;
                Vector3 pos = handTf != null ? handTf.position : rig.transform.position;
                Camera cam = Camera.main;
                if (cam != null && Vector3.Distance(cam.transform.position, pos) > 22f) return;

                Color c = rig.playerColor;
                if (c.maxColorComponent < 0.08f) c = MenuConfig.NeonYellow;
                c.a = 1f;

                lock (sPendingRings)
                {
                    if (sPendingRings.Count < MaxActiveRings)
                        sPendingRings.Enqueue(new PendingRingSpawn { Position = pos, Color = c });
                }
            }
            catch { }
        }

        private sealed class OverheadSymbolEntry
        {
            public GameObject Root;
            public RectTransform PlateRect;
            public Image PlateBg;
            public RawImage IconImg;
            public Text Label;
            public RawImage BadgeIconImg;
            public Text BadgeLabel;
            public GameObject ModRow;
            public GameObject BadgeRow;
            public string LastSignature = "";
        }

        private sealed class BoxEspEntry
        {
            public GameObject Go;
            public MeshRenderer Renderer;
            public Material Mat;
        }

        private sealed class SkeletonEspEntry
        {
            public GameObject Go;
            public Mesh LineMesh;
            public MeshRenderer Renderer;
            public Material Mat;
            public readonly Vector3[] Verts = new Vector3[7];
        }

        private sealed class ObjectEspMarker
        {
            public GameObject Go;
            public MeshRenderer Renderer;
            public Material Mat;
            public Transform Target;
        }

        private static void EnsureVisualEspExReflection()
        {
            if (sVisualEspExReflInit) return;
            sVisualEspExReflInit = true;
            try
            {
                sCrittersMgrType = AccessTools.TypeByName("CrittersManager");
                if (sCrittersMgrType != null)
                {
                    sCrittersMgrInstanceMember = FindMember(sCrittersMgrType, "instance") ?? FindMember(sCrittersMgrType, "Instance");
                    sCrittersPawnsMember = FindMember(sCrittersMgrType, "crittersPawns");
                }

                sGameEntityMgrType = AccessTools.TypeByName("GameEntityManager");
                if (sGameEntityMgrType != null)
                    sGameEntityListMember = FindMember(sGameEntityMgrType, "entities");

                sGhostReactorType = AccessTools.TypeByName("GhostReactor");
                if (sGhostReactorType != null)
                {
                    sGhostReactorInstanceMember = FindMember(sGhostReactorType, "instance") ?? FindMember(sGhostReactorType, "Instance");
                    sGhostReactorEntityMgrMember = FindMember(sGhostReactorType, "gameEntityManager") ?? FindMember(sGhostReactorType, "GameEntityManager");
                    if (sGhostReactorEntityMgrMember != null)
                    {
                        Type gemType = GetMemberValueType(sGhostReactorEntityMgrMember);
                        if (gemType != null) sGhostReactorEntitiesMember = FindMember(gemType, "entities");
                    }
                    if (sGhostReactorEntitiesMember == null) sGhostReactorEntitiesMember = sGameEntityListMember;
                }

                sSuperInfMgrType = AccessTools.TypeByName("SuperInfectionManager");
                if (sSuperInfMgrType != null)
                {
                    sSuperInfMgrInstanceMember = FindMember(sSuperInfMgrType, "activeSuperInfectionManager")
                        ?? FindMember(sSuperInfMgrType, "instance")
                        ?? FindMember(sSuperInfMgrType, "Instance");
                    sSuperInfEntityMgrMember = FindMember(sSuperInfMgrType, "gameEntityManager") ?? FindMember(sSuperInfMgrType, "GameEntityManager");
                    if (sSuperInfEntityMgrMember != null)
                    {
                        Type siGemType = GetMemberValueType(sSuperInfEntityMgrMember);
                        if (siGemType != null) sSuperInfEntitiesMember = FindMember(siGemType, "entities");
                    }
                    if (sSuperInfEntitiesMember == null) sSuperInfEntitiesMember = sGameEntityListMember;
                }
            }
            catch { }
        }

        private static MemberInfo FindMember(Type t, string name)
        {
            if (t == null || string.IsNullOrEmpty(name)) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            FieldInfo fi = t.GetField(name, flags);
            if (fi != null) return fi;
            return t.GetProperty(name, flags);
        }

        private static object ReadMember(MemberInfo m, object target)
        {
            if (m == null) return null;
            try
            {
                if (m is FieldInfo fi) return fi.GetValue(target);
                if (m is PropertyInfo pi) return pi.GetValue(target, null);
            }
            catch { }
            return null;
        }

        private static Type GetMemberValueType(MemberInfo m)
        {
            if (m is FieldInfo fi) return fi.FieldType;
            if (m is PropertyInfo pi) return pi.PropertyType;
            return null;
        }

        private void ResetVisualEspEx()
        {
            OverheadModSymbolsEnabled = true;
            OverheadModSymbolsShowSelf = false;
            OfficialGtBadgesEnabled = true;
            OfficialGtBadgeJoinToast = true;
            FlaggedModJoinToast = true;
            RoomSummaryHudEnabled = false;
            BoxEspEnabled = false;
            TracersEspEnabled = false;
            SkeletonEspEnabled = false;
            GamesenseRingsEnabled = false;
            GhostReactorEspEnabled = false;
            sGamesenseRingsEnabledStatic = false;

            ClearOverheadSymbols();
            ClearBoxEsp();
            ClearTracersEsp();
            ClearSkeletonEsp();
            ClearActiveRings();
            ClearObjectEspMarkers();
            if (roomHudRoot != null)
            {
                UnityEngine.Object.Destroy(roomHudRoot);
                roomHudRoot = null;
                roomHudText = null;
                roomHudPlateRt = null;
                roomHudPlateBg = null;
            }
            announcedGtBadges.Clear();
            announcedFlaggedMods.Clear();
            lock (sPendingRings) { sPendingRings.Clear(); }
        }

        private void ClearOverheadSymbols()
        {
            foreach (var kv in activeOverheadSymbols)
                if (kv.Value?.Root != null) UnityEngine.Object.Destroy(kv.Value.Root);
            activeOverheadSymbols.Clear();
        }

        private void ClearBoxEsp()
        {
            foreach (var kv in activeBoxEsp)
            {
                if (kv.Value?.Mat != null) UnityEngine.Object.Destroy(kv.Value.Mat);
                if (kv.Value?.Go != null) UnityEngine.Object.Destroy(kv.Value.Go);
            }
            activeBoxEsp.Clear();
        }

        private void ClearTracersEsp()
        {
            foreach (var kv in activeTracersEsp)
            {
                if (kv.Value != null)
                {
                    if (kv.Value.material != null) UnityEngine.Object.Destroy(kv.Value.material);
                    UnityEngine.Object.Destroy(kv.Value.gameObject);
                }
            }
            activeTracersEsp.Clear();
        }

        private void ClearSkeletonEsp()
        {
            foreach (var kv in activeSkeletonEsp)
            {
                if (kv.Value?.LineMesh != null) UnityEngine.Object.Destroy(kv.Value.LineMesh);
                if (kv.Value?.Mat != null) UnityEngine.Object.Destroy(kv.Value.Mat);
                if (kv.Value?.Go != null) UnityEngine.Object.Destroy(kv.Value.Go);
            }
            activeSkeletonEsp.Clear();
        }

        private void ClearActiveRings()
        {
            for (int i = 0; i < activeRings.Count; i++)
            {
                var r = activeRings[i];
                if (r?.Mat != null) UnityEngine.Object.Destroy(r.Mat);
                if (r?.Go != null) UnityEngine.Object.Destroy(r.Go);
            }
            activeRings.Clear();
        }

        private void ClearObjectEspMarkers()
        {
            for (int i = 0; i < activeObjectEspMarkers.Count; i++)
            {
                var m = activeObjectEspMarkers[i];
                if (m?.Mat != null) UnityEngine.Object.Destroy(m.Mat);
                if (m?.Go != null) UnityEngine.Object.Destroy(m.Go);
            }
            activeObjectEspMarkers.Clear();
        }

        private static Mesh GetUnitBoxLineMesh()
        {
            if (sUnitBoxLineMesh != null) return sUnitBoxLineMesh;
            var m = new Mesh();
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f, -0.5f, -0.5f),
                new Vector3( 0.5f, -0.5f,  0.5f),
                new Vector3(-0.5f, -0.5f,  0.5f),
                new Vector3(-0.5f,  0.5f, -0.5f),
                new Vector3( 0.5f,  0.5f, -0.5f),
                new Vector3( 0.5f,  0.5f,  0.5f),
                new Vector3(-0.5f,  0.5f,  0.5f)
            };
            m.SetIndices(new[]
            {
                0,1, 1,2, 2,3, 3,0,
                4,5, 5,6, 6,7, 7,4,
                0,4, 1,5, 2,6, 3,7
            }, MeshTopology.Lines, 0);
            m.RecalculateBounds();
            sUnitBoxLineMesh = m;
            return sUnitBoxLineMesh;
        }

        private static Color GetRigEspColor(VRRig rig)
        {
            if (rig == null) return MenuConfig.NeonYellow;
            try
            {
                string matName = rig.mainSkin != null && rig.mainSkin.sharedMaterial != null ? rig.mainSkin.sharedMaterial.name : "";
                if (!string.IsNullOrEmpty(matName))
                {
                    string low = matName.ToLowerInvariant();
                    if (low.Contains("infected") || low.Contains("lava") || low.Contains("tagger") || low.Contains("ice"))
                        return new Color(1f, 0.23f, 0.18f, 1f);
                }
            }
            catch { }
            Color c = rig.playerColor;
            if (c.maxColorComponent < 0.06f) c = MenuConfig.NeonYellow;
            c.a = 1f;
            return c;
        }

        private static Material CreateEspLineMaterial(Color c, int renderQueue)
        {
            Shader sh = GetEspOverlayShader();
            var mat = sh != null ? new Material(sh) : new Material(Shader.Find("Unlit/Color"));
            mat.color = c;
            mat.renderQueue = renderQueue;
            return mat;
        }

        private void TickVisualEspEx(float now)
        {
            sGamesenseRingsEnabledStatic = GamesenseRingsEnabled;

            // Track room changes for GT Badge join toast dedup & Room HUD playtime
            string curRoom = "";
            try { if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null) curRoom = PhotonNetwork.CurrentRoom.Name ?? ""; } catch { }
            if (!string.Equals(curRoom, lastTrackedRoomName, StringComparison.Ordinal))
            {
                lastTrackedRoomName = curRoom;
                roomJoinedAtTime = now;
                announcedGtBadges.Clear();
                announcedFlaggedMods.Clear();
            }

            bool wantSymbols = OverheadModSymbolsEnabled || OfficialGtBadgesEnabled;
            if (!wantSymbols && activeOverheadSymbols.Count > 0) ClearOverheadSymbols();
            if (!BoxEspEnabled && activeBoxEsp.Count > 0) ClearBoxEsp();
            if (!TracersEspEnabled && activeTracersEsp.Count > 0) ClearTracersEsp();
            if (!SkeletonEspEnabled && activeSkeletonEsp.Count > 0) ClearSkeletonEsp();
            if (!GamesenseRingsEnabled && activeRings.Count > 0)
            {
                ClearActiveRings();
                lock (sPendingRings) { sPendingRings.Clear(); }
            }
            if (!GhostReactorEspEnabled && activeObjectEspMarkers.Count > 0) ClearObjectEspMarkers();
            if (!RoomSummaryHudEnabled && roomHudRoot != null) roomHudRoot.SetActive(false);

            Camera cam = GetActiveEspCamera();
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            Material overlayMat = NametagThroughWalls ? GetEspUiOverlayMaterial() : null;

            bool needRigLoop = wantSymbols || BoxEspEnabled || TracersEspEnabled || SkeletonEspEnabled;
            if (needRigLoop)
            {
                bool refreshSymbols = (now - lastOverheadRefreshAt) >= 0.35f;
                if (refreshSymbols) lastOverheadRefreshAt = now;

                UnityEngine.Object[] objs = WsFindObjects("VRRig", 1.25f);
                var seenRigs = new HashSet<VRRig>();

                Vector3 tracerStart = camPos;
                Transform rHand = GorillaTagger.Instance?.rightHandTransform;
                if (rHand != null) tracerStart = rHand.position;
                else if (cam != null) tracerStart = camPos - cam.transform.up * 0.25f + cam.transform.forward * 0.4f;

                for (int i = 0; i < objs.Length; i++)
                {
                    var rig = objs[i] as VRRig;
                    if (rig == null || !rig.gameObject.activeInHierarchy) continue;
                    seenRigs.Add(rig);

                    float rScale = Mathf.Clamp(rig.scaleFactor, 0.15f, 6.0f);
                    Vector3 headPos = rig.headMesh != null ? rig.headMesh.transform.position : rig.transform.position;
                    Color espCol = GetRigEspColor(rig);
                    bool isOwnLegBot = IsOwnLegBotRig(rig);

                    if (wantSymbols)
                    {
                        bool skipSelf = (rig.isLocal || isOwnLegBot) && !OverheadModSymbolsShowSelf;
                        if (skipSelf)
                        {
                            RemoveOverheadSymbol(rig);
                        }
                        else
                        {
                            UpdateOverheadSymbolForRig(rig, headPos, rScale, cam, camPos, overlayMat, refreshSymbols, curRoom);
                        }
                    }

                    if (!rig.isLocal && !isOwnLegBot && BoxEspEnabled)
                        UpdateBoxEspForRig(rig, rScale, espCol);

                    if (!rig.isLocal && !isOwnLegBot && TracersEspEnabled)
                        UpdateTracerForRig(rig, tracerStart, espCol);

                    if (!rig.isLocal && !isOwnLegBot && SkeletonEspEnabled)
                        UpdateSkeletonEspForRig(rig, rScale, espCol);
                }

                if (now - lastVisualEspExPruneAt >= 1.0f)
                {
                    lastVisualEspExPruneAt = now;
                    PruneVisualEspExDictionaries(seenRigs);
                }
            }

            if (GamesenseRingsEnabled)
                TickGamesenseRings(now);

            if (GhostReactorEspEnabled)
                TickGhostReactorEsp(now);

            if (RoomSummaryHudEnabled)
                TickRoomSummaryHud(now, cam, overlayMat);
        }

        private void RemoveOverheadSymbol(VRRig rig)
        {
            if (activeOverheadSymbols.TryGetValue(rig, out var old))
            {
                if (old?.Root != null) UnityEngine.Object.Destroy(old.Root);
                activeOverheadSymbols.Remove(rig);
            }
        }

        private void UpdateOverheadSymbolForRig(
            VRRig rig, Vector3 headPos, float rScale, Camera cam, Vector3 camPos,
            Material overlayMat, bool refreshInfo, string curRoom)
        {
            activeOverheadSymbols.TryGetValue(rig, out var entry);
            if (refreshInfo || entry == null)
            {
                NetPlayer creator = (sRigCreatorField?.GetValue(rig) as NetPlayer) ?? rig.Creator;
                int actorNr = creator != null ? creator.ActorNumber : -1;
                Player photonPlayer = null;
                if (actorNr > 0 && PhotonNetwork.CurrentRoom != null)
                    photonPlayer = PhotonNetwork.CurrentRoom.GetPlayer(actorNr);

                string userId = photonPlayer?.UserId ?? creator?.UserId ?? "";
                string nick = photonPlayer?.NickName ?? creator?.NickName ?? "Player";

                bool hasMod = false;
                string modKey = "";
                string modLabel = "";
                Color modColor = MenuConfig.NeonYellow;
                if (OverheadModSymbolsEnabled)
                    hasMod = DetectPlayerPrimaryMod(photonPlayer, userId, out modKey, out modLabel, out modColor);
                if (hasMod && !string.IsNullOrEmpty(userId) && BananaConsole.IsOwnerAdmin(userId) &&
                    string.Equals(modKey, "yellowbotmenu", StringComparison.OrdinalIgnoreCase))
                    hasMod = false;

                bool hasBadge = false;
                string badgeKey = "";
                string badgeLabel = "";
                Color badgeColor = Color.white;
                if (OfficialGtBadgesEnabled)
                    hasBadge = DetectOfficialGtBadge(rig, out badgeKey, out badgeLabel, out badgeColor);

                if (hasMod && FlaggedModJoinToast && !rig.isLocal && !string.IsNullOrEmpty(curRoom) &&
                    (IsFlaggedModKeyOrName(modKey) || IsFlaggedModKeyOrName(modLabel)))
                {
                    string modToastKey = $"{curRoom}:{userId}:{modKey}";
                    if (announcedFlaggedMods.Add(modToastKey))
                    {
                        BananaConsole.Instance?.SendConsoleNotification("MOD", "FF5555", $"{SanitizeRichText(nick)} using {modLabel}", 4.5f);
                    }
                }

                if (hasBadge && OfficialGtBadgeJoinToast && !rig.isLocal && !string.IsNullOrEmpty(curRoom))
                {
                    string toastKey = $"{curRoom}:{userId}:{badgeKey}";
                    if (announcedGtBadges.Add(toastKey))
                    {
                        string hex = ColorUtility.ToHtmlStringRGB(badgeColor);
                        BananaConsole.Instance?.SendConsoleNotification("BADGE", hex, $"{SanitizeRichText(nick)} has {badgeLabel}", 5.0f);
                    }
                }

                if (!hasMod && !hasBadge)
                {
                    if (entry != null) RemoveOverheadSymbol(rig);
                    return;
                }

                if (entry == null || entry.Root == null)
                {
                    entry = CreateOverheadSymbolEntry();
                    activeOverheadSymbols[rig] = entry;
                }

                string sig = $"{hasMod}|{modKey}|{modLabel}|{hasBadge}|{badgeKey}|{badgeLabel}";
                if (entry.LastSignature != sig)
                {
                    entry.LastSignature = sig;
                    if (hasMod)
                    {
                        entry.ModRow.SetActive(true);
                        entry.IconImg.texture = GetModSymbolIcon(modKey);
                        entry.Label.text = modLabel;
                        entry.Label.color = modColor;
                    }
                    else
                    {
                        entry.ModRow.SetActive(false);
                    }

                    if (hasBadge)
                    {
                        entry.BadgeRow.SetActive(true);
                        entry.BadgeIconImg.texture = GetGtBadgeIcon(badgeKey);
                        entry.BadgeLabel.text = badgeLabel;
                        entry.BadgeLabel.color = badgeColor;
                    }
                    else
                    {
                        entry.BadgeRow.SetActive(false);
                    }

                    float h = (hasMod && hasBadge) ? 74f : 40f;
                    float prefW = 0f;
                    if (hasMod) prefW = Mathf.Max(prefW, entry.Label.preferredWidth + 52f);
                    if (hasBadge) prefW = Mathf.Max(prefW, entry.BadgeLabel.preferredWidth + 52f);
                    entry.PlateRect.sizeDelta = new Vector2(Mathf.Clamp(prefW, 130f, 360f), h);
                }

                Material spriteMat = NametagThroughWalls ? GetEspSpriteOverlayMaterial() : null;
                entry.PlateBg.material = spriteMat;
                entry.IconImg.material = spriteMat;
                entry.Label.material = overlayMat;
                entry.BadgeIconImg.material = spriteMat;
                entry.BadgeLabel.material = overlayMat;
            }

            if (entry?.Root == null) return;
            float baseOffset = MinecraftNametagsEnabled ? 0.90f : 0.56f;
            entry.Root.transform.position = headPos + Vector3.up * (baseOffset * rScale);
            entry.Root.transform.localScale = Vector3.one * (0.0028f * rScale);
            if (cam != null)
            {
                entry.Root.transform.rotation = cam.transform.rotation;
            }
        }

        private static OverheadSymbolEntry CreateOverheadSymbolEntry()
        {
            var root = new GameObject("BananaOverheadSymbol");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 510;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(380f, 84f);

            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plateRt = plateGo.AddComponent<RectTransform>();
            plateRt.anchorMin = new Vector2(0.5f, 0.5f);
            plateRt.anchorMax = new Vector2(0.5f, 0.5f);
            plateRt.pivot = new Vector2(0.5f, 0.5f);
            plateRt.sizeDelta = new Vector2(180f, 40f);
            var plateBg = plateGo.AddComponent<Image>();
            plateBg.color = new Color32(8, 10, 16, 178);
            plateBg.raycastTarget = false;

            var vlg = plateGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 4, 4);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject modRow = CreateSymbolRow(plateGo.transform, "ModRow", out RawImage modIcon, out Text modLbl);
            GameObject badgeRow = CreateSymbolRow(plateGo.transform, "BadgeRow", out RawImage badgeIcon, out Text badgeLbl);

            return new OverheadSymbolEntry
            {
                Root = root,
                PlateRect = plateRt,
                PlateBg = plateBg,
                ModRow = modRow,
                IconImg = modIcon,
                Label = modLbl,
                BadgeRow = badgeRow,
                BadgeIconImg = badgeIcon,
                BadgeLabel = badgeLbl
            };
        }

        private static GameObject CreateSymbolRow(Transform parent, string name, out RawImage icon, out Text lbl)
        {
            var row = new GameObject(name);
            row.transform.SetParent(parent, false);
            var rt = row.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(160f, 30f);

            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(row.transform, false);
            var iRt = iconGo.AddComponent<RectTransform>();
            iRt.sizeDelta = new Vector2(26f, 26f);
            icon = iconGo.AddComponent<RawImage>();
            icon.raycastTarget = false;

            var txtGo = new GameObject("Txt");
            txtGo.transform.SetParent(row.transform, false);
            var tRt = txtGo.AddComponent<RectTransform>();
            tRt.sizeDelta = new Vector2(120f, 28f);
            lbl = txtGo.AddComponent<Text>();
            lbl.font = GetMinecraftTagFont();
            lbl.fontSize = 18;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleLeft;
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            lbl.verticalOverflow = VerticalWrapMode.Overflow;
            lbl.raycastTarget = false;
            var sh = txtGo.AddComponent<Shadow>();
            sh.effectColor = new Color32(0, 0, 0, 220);
            sh.effectDistance = new Vector2(1f, -1f);

            return row;
        }

        private void UpdateBoxEspForRig(VRRig rig, float rScale, Color c)
        {
            if (!activeBoxEsp.TryGetValue(rig, out var entry) || entry?.Go == null)
            {
                var go = new GameObject("BananaBoxEsp");
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = GetUnitBoxLineMesh();
                var mr = go.AddComponent<MeshRenderer>();
                var mat = CreateEspLineMaterial(c, 3996);
                mr.material = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                entry = new BoxEspEntry { Go = go, Renderer = mr, Mat = mat };
                activeBoxEsp[rig] = entry;
            }
            entry.Mat.color = c;
            entry.Go.transform.position = rig.transform.position - Vector3.up * (0.08f * rScale);
            entry.Go.transform.rotation = Quaternion.Euler(0f, rig.transform.eulerAngles.y, 0f);
            entry.Go.transform.localScale = new Vector3(0.68f * rScale, 1.05f * rScale, 0.55f * rScale);
        }

        private void UpdateTracerForRig(VRRig rig, Vector3 startPos, Color c)
        {
            if (!activeTracersEsp.TryGetValue(rig, out var lr) || lr == null)
            {
                var go = new GameObject("BananaTracerEsp");
                lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.012f;
                lr.endWidth = 0.012f;
                lr.material = CreateEspLineMaterial(c, 3996);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                activeTracersEsp[rig] = lr;
            }
            lr.startColor = c;
            lr.endColor = c;
            if (lr.material != null) lr.material.color = c;
            lr.SetPosition(0, startPos);
            Vector3 target = rig.headMesh != null ? rig.headMesh.transform.position : rig.transform.position;
            lr.SetPosition(1, target);
        }

        private void UpdateSkeletonEspForRig(VRRig rig, float rScale, Color c)
        {
            if (!activeSkeletonEsp.TryGetValue(rig, out var entry) || entry?.Go == null)
            {
                var go = new GameObject("BananaSkeletonEsp");
                var mf = go.AddComponent<MeshFilter>();
                var mesh = new Mesh();
                mesh.MarkDynamic();
                var mr = go.AddComponent<MeshRenderer>();
                var mat = CreateEspLineMaterial(c, 3997);
                mr.material = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                entry = new SkeletonEspEntry { Go = go, LineMesh = mesh, Renderer = mr, Mat = mat };
                mf.mesh = mesh;
                mesh.vertices = entry.Verts;
                mesh.SetIndices(sSkeletonEdgeIndices, MeshTopology.Lines, 0);
                activeSkeletonEsp[rig] = entry;
            }

            entry.Mat.color = c;
            Vector3 head = rig.headMesh != null ? rig.headMesh.transform.position : (rig.transform.position + Vector3.up * (0.28f * rScale));
            Vector3 neck = rig.transform.position + Vector3.up * (0.12f * rScale);
            Vector3 spine = rig.transform.position - Vector3.up * (0.42f * rScale);
            Vector3 shoulderHalf = rig.transform.right * (0.18f * rScale);
            Vector3 lShoulder = neck - shoulderHalf;
            Vector3 rShoulder = neck + shoulderHalf;
            Vector3 lHand = rig.leftHandTransform != null ? rig.leftHandTransform.position : (lShoulder - Vector3.up * (0.35f * rScale));
            Vector3 rHand = rig.rightHandTransform != null ? rig.rightHandTransform.position : (rShoulder - Vector3.up * (0.35f * rScale));

            entry.Verts[0] = head;
            entry.Verts[1] = neck;
            entry.Verts[2] = spine;
            entry.Verts[3] = lShoulder;
            entry.Verts[4] = lHand;
            entry.Verts[5] = rShoulder;
            entry.Verts[6] = rHand;
            entry.LineMesh.vertices = entry.Verts;
            entry.LineMesh.RecalculateBounds();
        }

        private void PruneVisualEspExDictionaries(HashSet<VRRig> seenRigs)
        {
            if (activeOverheadSymbols.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeOverheadSymbols)
                    if (kv.Key == null || !seenRigs.Contains(kv.Key)) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++) RemoveOverheadSymbol(dead[i]);
            }
            if (activeBoxEsp.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeBoxEsp)
                    if (kv.Key == null || !seenRigs.Contains(kv.Key) || !BoxEspEnabled) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++)
                {
                    var e = activeBoxEsp[dead[i]];
                    if (e?.Mat != null) UnityEngine.Object.Destroy(e.Mat);
                    if (e?.Go != null) UnityEngine.Object.Destroy(e.Go);
                    activeBoxEsp.Remove(dead[i]);
                }
            }
            if (activeTracersEsp.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeTracersEsp)
                    if (kv.Key == null || !seenRigs.Contains(kv.Key) || !TracersEspEnabled) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++)
                {
                    var lr = activeTracersEsp[dead[i]];
                    if (lr != null)
                    {
                        if (lr.material != null) UnityEngine.Object.Destroy(lr.material);
                        UnityEngine.Object.Destroy(lr.gameObject);
                    }
                    activeTracersEsp.Remove(dead[i]);
                }
            }
            if (activeSkeletonEsp.Count > 0)
            {
                var dead = new List<VRRig>();
                foreach (var kv in activeSkeletonEsp)
                    if (kv.Key == null || !seenRigs.Contains(kv.Key) || !SkeletonEspEnabled) dead.Add(kv.Key);
                for (int i = 0; i < dead.Count; i++)
                {
                    var e = activeSkeletonEsp[dead[i]];
                    if (e?.LineMesh != null) UnityEngine.Object.Destroy(e.LineMesh);
                    if (e?.Mat != null) UnityEngine.Object.Destroy(e.Mat);
                    if (e?.Go != null) UnityEngine.Object.Destroy(e.Go);
                    activeSkeletonEsp.Remove(dead[i]);
                }
            }
        }

        private void TickGamesenseRings(float now)
        {
            while (activeRings.Count < MaxActiveRings)
            {
                PendingRingSpawn p;
                lock (sPendingRings)
                {
                    if (sPendingRings.Count == 0) break;
                    p = sPendingRings.Dequeue();
                }

                var go = new GameObject("BananaGamesenseRing");
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.positionCount = RingSegments;
                lr.startWidth = 0.022f;
                lr.endWidth = 0.022f;
                var mat = CreateEspLineMaterial(p.Color, 3998);
                lr.material = mat;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                activeRings.Add(new ActiveRingEntry
                {
                    Go = go,
                    Line = lr,
                    Mat = mat,
                    Center = p.Position,
                    BaseColor = p.Color,
                    SpawnTime = now
                });
            }

            for (int i = activeRings.Count - 1; i >= 0; i--)
            {
                var r = activeRings[i];
                float age = now - r.SpawnTime;
                if (age >= RingLifetime || r.Go == null || r.Line == null)
                {
                    if (r?.Mat != null) UnityEngine.Object.Destroy(r.Mat);
                    if (r?.Go != null) UnityEngine.Object.Destroy(r.Go);
                    activeRings.RemoveAt(i);
                    continue;
                }

                float t = age / RingLifetime;
                float radius = Mathf.Lerp(0.06f, 0.65f, 1f - (1f - t) * (1f - t));
                Color c = r.BaseColor;
                c.a = Mathf.Lerp(0.92f, 0.0f, t);
                r.Mat.color = c;
                r.Line.startColor = c;
                r.Line.endColor = c;
                r.Line.startWidth = Mathf.Lerp(0.026f, 0.008f, t);
                r.Line.endWidth = r.Line.startWidth;

                for (int s = 0; s < RingSegments; s++)
                {
                    float ang = (s / (float)RingSegments) * Mathf.PI * 2f;
                    r.Line.SetPosition(s, new Vector3(
                        r.Center.x + Mathf.Cos(ang) * radius,
                        r.Center.y + 0.02f,
                        r.Center.z + Mathf.Sin(ang) * radius));
                }
            }
        }

        private void TickGhostReactorEsp(float now)
        {
            if (!PhotonNetwork.InRoom)
            {
                if (activeObjectEspMarkers.Count > 0) ClearObjectEspMarkers();
                return;
            }

            EnsureVisualEspExReflection();

            if (now - lastObjectEspScanAt >= 1.5f)
            {
                lastObjectEspScanAt = now;
                var targets = new List<KeyValuePair<Transform, Color>>(32);
                const int maxMarkers = 64;

                // Ghost Reactor Cores (#9944FF)
                try
                {
                    object gr = ReadMember(sGhostReactorInstanceMember, null);
                    object grGem = gr != null ? ReadMember(sGhostReactorEntityMgrMember, gr) : null;
                    if (grGem != null && ReadMember(sGhostReactorEntitiesMember, grGem) is IEnumerable grList)
                    {
                        Color coreCol = new Color(0.60f, 0.27f, 1.00f, 1f);
                        foreach (object ent in grList)
                        {
                            if (targets.Count >= maxMarkers) break;
                            if (ent is Component comp && comp != null && comp.gameObject.activeInHierarchy)
                            {
                                string n = comp.gameObject.name ?? "";
                                if (n.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                                    targets.Add(new KeyValuePair<Transform, Color>(comp.transform, coreCol));
                            }
                        }
                    }
                }
                catch { }

                // Critters (#44FF66)
                try
                {
                    object cm = ReadMember(sCrittersMgrInstanceMember, null);
                    if (cm != null && ReadMember(sCrittersPawnsMember, cm) is IEnumerable cList)
                    {
                        Color critCol = new Color(0.27f, 1.00f, 0.40f, 1f);
                        foreach (object pawn in cList)
                        {
                            if (targets.Count >= maxMarkers) break;
                            if (pawn is Component comp && comp != null && comp.gameObject.activeInHierarchy)
                                targets.Add(new KeyValuePair<Transform, Color>(comp.transform, critCol));
                        }
                    }
                }
                catch { }

                // Super Infection Resources (#33E5AA)
                try
                {
                    object si = ReadMember(sSuperInfMgrInstanceMember, null);
                    object siGem = si != null ? ReadMember(sSuperInfEntityMgrMember, si) : null;
                    if (siGem != null && ReadMember(sSuperInfEntitiesMember, siGem) is IEnumerable rList)
                    {
                        Color resCol = new Color(0.20f, 0.90f, 0.67f, 1f);
                        foreach (object ent in rList)
                        {
                            if (targets.Count >= maxMarkers) break;
                            if (ent is Component comp && comp != null && comp.gameObject.activeInHierarchy)
                            {
                                string n = comp.gameObject.name ?? "";
                                if (n.IndexOf("Resource", StringComparison.OrdinalIgnoreCase) >= 0)
                                    targets.Add(new KeyValuePair<Transform, Color>(comp.transform, resCol));
                            }
                        }
                    }
                }
                catch { }

                while (activeObjectEspMarkers.Count < targets.Count)
                {
                    var go = new GameObject("BananaObjectEsp");
                    var mf = go.AddComponent<MeshFilter>();
                    mf.sharedMesh = GetUnitBoxLineMesh();
                    var mr = go.AddComponent<MeshRenderer>();
                    var mat = CreateEspLineMaterial(Color.green, 3994);
                    mr.material = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    activeObjectEspMarkers.Add(new ObjectEspMarker { Go = go, Renderer = mr, Mat = mat });
                }

                for (int i = 0; i < activeObjectEspMarkers.Count; i++)
                {
                    var m = activeObjectEspMarkers[i];
                    if (i < targets.Count)
                    {
                        m.Target = targets[i].Key;
                        m.Mat.color = targets[i].Value;
                        m.Go.SetActive(true);
                    }
                    else
                    {
                        m.Target = null;
                        m.Go.SetActive(false);
                    }
                }
            }

            for (int i = 0; i < activeObjectEspMarkers.Count; i++)
            {
                var m = activeObjectEspMarkers[i];
                if (m?.Go == null || !m.Go.activeSelf) continue;
                if (m.Target == null || !m.Target.gameObject.activeInHierarchy)
                {
                    m.Go.SetActive(false);
                    continue;
                }
                m.Go.transform.position = m.Target.position;
                m.Go.transform.localScale = Vector3.one * 0.26f;
            }
        }

        private void TickRoomSummaryHud(float now, Camera cam, Material overlayMat)
        {
            if (cam == null) return;
            if (roomHudRoot == null)
            {
                roomHudRoot = new GameObject("BananaRoomSummaryHud");
                var canvas = roomHudRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 520;
                var rt = roomHudRoot.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(360f, 128f);

                var plateGo = new GameObject("Plate");
                plateGo.transform.SetParent(roomHudRoot.transform, false);
                roomHudPlateRt = plateGo.AddComponent<RectTransform>();
                roomHudPlateRt.sizeDelta = new Vector2(360f, 128f);
                roomHudPlateBg = plateGo.AddComponent<Image>();
                roomHudPlateBg.color = new Color32(10, 12, 20, 185);
                roomHudPlateBg.raycastTarget = false;

                var textGo = new GameObject("Txt");
                textGo.transform.SetParent(plateGo.transform, false);
                var tRt = textGo.AddComponent<RectTransform>();
                tRt.anchorMin = Vector2.zero;
                tRt.anchorMax = Vector2.one;
                tRt.offsetMin = new Vector2(12f, 8f);
                tRt.offsetMax = new Vector2(-12f, -8f);
                roomHudText = textGo.AddComponent<Text>();
                roomHudText.font = GetMinecraftTagFont();
                roomHudText.fontSize = 15;
                roomHudText.lineSpacing = 1.22f;
                roomHudText.alignment = TextAnchor.UpperLeft;
                roomHudText.supportRichText = true;
                roomHudText.color = Color.white;
                roomHudText.raycastTarget = false;
            }

            if (!roomHudRoot.activeSelf) roomHudRoot.SetActive(true);
            roomHudRoot.transform.SetParent(cam.transform, false);
            roomHudRoot.transform.localPosition = new Vector3(-0.31f, 0.21f, 0.70f);
            roomHudRoot.transform.localRotation = Quaternion.identity;
            roomHudRoot.transform.localScale = Vector3.one * 0.00068f;

            if (now - lastRoomHudRefreshAt < 0.5f) return;
            lastRoomHudRefreshAt = now;

            roomHudPlateBg.material = overlayMat;
            roomHudText.material = overlayMat;

            var sb = new StringBuilder(220);
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
            {
                sb.Append("<color=#FFDF33><b>ROOM SUMMARY</b></color>\n");
                sb.Append("<color=#AAAAAA>Not in a room</color>");
            }
            else
            {
                int elapsed = Mathf.Max(0, Mathf.FloorToInt(now - roomJoinedAtTime));
                string mmss = $"{elapsed / 60:00}:{elapsed % 60:00}";
                string region = PhotonNetwork.CloudRegion ?? "?";
                string rName = SanitizeRichText(PhotonNetwork.CurrentRoom.Name ?? "?");
                Player[] plist = PhotonNetwork.PlayerList ?? Array.Empty<Player>();
                string masterNick = PhotonNetwork.MasterClient != null ? SanitizeRichText(PhotonNetwork.MasterClient.NickName) : "?";

                int modded = 0, hamb = 0, stupid = 0, reborn = 0, banana = 0, dtasloi = 0, flagged = 0, gtStaff = 0, c68 = 0;
                for (int i = 0; i < plist.Length; i++)
                {
                    Player p = plist[i];
                    string uid = p.UserId ?? "";
                    if (DetectPlayerPrimaryMod(p, uid, out string mk, out string mLbl, out _))
                    {
                        modded++;
                        if (mk == "hamburbur") hamb++;
                        else if (mk == "stupid") stupid++;
                        else if (mk == "reborn") reborn++;
                        else if (mk == "yellowbotmenu") banana++;
                        else if (mk == "dtasloi") dtasloi++;
                        if (IsFlaggedModKeyOrName(mk) || IsFlaggedModKeyOrName(mLbl)) flagged++;
                    }
                    if (!string.IsNullOrEmpty(uid) && BananaConsole.MenuUsers.TryGetValue(uid, out var mu) && mu != null && mu.IsEvent68User)
                        c68++;
                }

                UnityEngine.Object[] rigs = WsFindObjects("VRRig", 1.5f);
                for (int i = 0; i < rigs.Length; i++)
                {
                    if (rigs[i] is VRRig vr && DetectOfficialGtBadge(vr, out _, out _, out _))
                        gtStaff++;
                }

                sb.Append("<color=#FFDF33><b>").Append(rName).Append("</b></color>  ");
                sb.Append("<color=#7CE8FF>").Append(region.ToUpperInvariant()).Append("</color>  ");
                sb.Append("<color=#CCCCCC>").Append(mmss).Append("</color>\n");
                sb.Append("Players: <b>").Append(plist.Length).Append("</b>  Master: ").Append(masterNick).Append('\n');
                sb.Append("Modded: <color=#FF9933><b>").Append(modded).Append("</b></color>  ");
                sb.Append("Flagged: <color=#FF5555><b>").Append(flagged).Append("</b></color>  ");
                sb.Append("C68: <color=#66FF88><b>").Append(c68).Append("</b></color>\n");

                var bd = new List<string>(6);
                if (hamb > 0) bd.Add($"Hamb:{hamb}");
                if (stupid > 0) bd.Add($"Stupid:{stupid}");
                if (reborn > 0) bd.Add($"Reborn:{reborn}");
                if (dtasloi > 0) bd.Add($"DTASLOI:{dtasloi}");
                if (banana > 0) bd.Add($"Banana:{banana}");
                if (gtStaff > 0) bd.Add($"GT:{gtStaff}");
                sb.Append("<color=#DDDDDD>").Append(bd.Count > 0 ? string.Join(" | ", bd) : "No menus detected").Append("</color>");
            }

            roomHudText.text = sb.ToString();
        }

        private static Texture2D GetModSymbolIcon(string modKey)
        {
            string k = string.IsNullOrEmpty(modKey) ? "mod" : modKey.ToLowerInvariant();
            if (sModIconCache.TryGetValue(k, out var cached) && cached != null) return cached;

            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[sz * sz];

            Color32 bg = k switch
            {
                "hamburbur" => new Color32(43, 38, 91, 255),
                "stupid" => new Color32(255, 128, 0, 255),
                "reborn" => new Color32(198, 48, 255, 255),
                "yellowbotmenu" => new Color32(26, 26, 30, 255),
                "seralyth" => new Color32(118, 6, 252, 255),
                "pixelyth" => new Color32(210, 44, 198, 255),
                "cxs" => new Color32(216, 58, 78, 255),
                "zlothy" => new Color32(37, 99, 235, 255),
                "dtasloi" => new Color32(14, 165, 233, 255),
                "gemstone" => new Color32(147, 51, 234, 255),
                "flagged" => new Color32(220, 38, 38, 255),
                "azurite" => new Color32(14, 165, 233, 255),
                "qubit" => new Color32(99, 102, 241, 255),
                "signal" => new Color32(16, 185, 129, 255),
                "nova" => new Color32(245, 158, 11, 255),
                "colossal" => new Color32(204, 0, 255, 255),
                "grate" => new Color32(166, 118, 84, 255),
                "bark" => new Color32(150, 102, 70, 255),
                "bananaos" => new Color32(240, 200, 20, 255),
                "gorillashirts" => new Color32(24, 178, 162, 255),
                _ => new Color32(118, 52, 224, 255)
            };
            FillRoundedBadge(px, sz, bg);

            if (k == "hamburbur")
            {
                DrawRect(px, sz, 6, 7, 25, 10, new Color32(224, 160, 62, 255));  // bottom bun
                DrawRect(px, sz, 6, 11, 25, 14, new Color32(118, 62, 32, 255));  // patty
                DrawRect(px, sz, 6, 15, 25, 16, new Color32(230, 48, 48, 255));  // tomato
                DrawRect(px, sz, 5, 17, 26, 19, new Color32(64, 206, 82, 255));  // lettuce
                DrawRect(px, sz, 6, 20, 25, 24, new Color32(238, 178, 72, 255)); // top bun
                DrawRect(px, sz, 9, 25, 22, 26, new Color32(238, 178, 72, 255));
            }
            else if (k == "stupid")
            {
                Color32 fg = new Color32(255, 255, 255, 255);
                DrawRect(px, sz, 9, 7, 13, 18, fg);
                DrawRect(px, sz, 18, 7, 22, 18, fg);
                DrawDisc(px, sz, 11f, 23f, 2.4f, fg);
                DrawDisc(px, sz, 20f, 23f, 2.4f, fg);
            }
            else if (k == "reborn")
            {
                Color32 fg = new Color32(255, 245, 255, 255);
                DrawThickLine(px, sz, 16f, 25f, 25f, 16f, 2.2f, fg);
                DrawThickLine(px, sz, 25f, 16f, 16f, 7f, 2.2f, fg);
                DrawThickLine(px, sz, 16f, 7f, 7f, 16f, 2.2f, fg);
                DrawThickLine(px, sz, 7f, 16f, 16f, 25f, 2.2f, fg);
                DrawDisc(px, sz, 16f, 16f, 3.2f, new Color32(255, 228, 120, 255));
            }
            else if (k == "yellowbotmenu")
            {
                DrawRing(px, sz, 17f, 15f, 8.5f, 4.2f, new Color32(255, 225, 22, 255));
                DrawDisc(px, sz, 21f, 19f, 7.5f, bg);
            }
            else if (k == "grate" || k == "bark")
            {
                Color32 fg = new Color32(255, 242, 225, 255);
                DrawRect(px, sz, 7, 8, 9, 23, fg);
                DrawRect(px, sz, 15, 8, 17, 23, fg);
                DrawRect(px, sz, 23, 8, 25, 23, fg);
                DrawRect(px, sz, 7, 11, 25, 13, fg);
                DrawRect(px, sz, 7, 19, 25, 21, fg);
            }
            else if (k == "bananaos")
            {
                Color32 fg = new Color32(24, 24, 28, 255);
                DrawRect(px, sz, 7, 8, 24, 23, fg);
                DrawRect(px, sz, 9, 10, 22, 18, new Color32(255, 250, 220, 255));
            }
            else if (k == "gorillashirts")
            {
                Color32 fg = new Color32(255, 255, 255, 255);
                DrawRect(px, sz, 11, 7, 20, 22, fg);
                DrawRect(px, sz, 6, 15, 25, 22, fg);
            }
            else if (k == "dtasloi")
            {
                Color32 fg = new Color32(255, 255, 255, 255);
                DrawRect(px, sz, 14, 7, 17, 18, fg);
                DrawDisc(px, sz, 15.5f, 23f, 2.5f, fg);
            }
            else if (k == "gemstone")
            {
                Color32 fg = new Color32(110, 255, 220, 255);
                DrawThickLine(px, sz, 16f, 25f, 25f, 16f, 2.4f, fg);
                DrawThickLine(px, sz, 25f, 16f, 16f, 7f, 2.4f, fg);
                DrawThickLine(px, sz, 16f, 7f, 7f, 16f, 2.4f, fg);
                DrawThickLine(px, sz, 7f, 16f, 16f, 25f, 2.4f, fg);
                DrawDisc(px, sz, 16f, 16f, 3.0f, new Color32(255, 255, 255, 255));
            }
            else if (k == "flagged")
            {
                Color32 fg = new Color32(255, 255, 255, 255);
                DrawRect(px, sz, 14, 12, 17, 24, fg);
                DrawDisc(px, sz, 15.5f, 8f, 2.3f, fg);
            }
            else
            {
                Color32 fg = new Color32(255, 255, 255, 255);
                DrawRect(px, sz, 7, 7, 10, 24, fg);
                DrawRect(px, sz, 21, 7, 24, 24, fg);
                DrawThickLine(px, sz, 8.5f, 22.5f, 15.5f, 13f, 1.8f, fg);
                DrawThickLine(px, sz, 22.5f, 22.5f, 15.5f, 13f, 1.8f, fg);
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            sModIconCache[k] = tex;
            return tex;
        }

        private static Texture2D GetGtBadgeIcon(string badgeKey)
        {
            string k = string.IsNullOrEmpty(badgeKey) ? "gt_admin" : badgeKey.ToLowerInvariant();
            if (sGtBadgeIconCache.TryGetValue(k, out var cached) && cached != null) return cached;

            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[sz * sz];

            Color32 bg = k switch
            {
                "gt_admin" => new Color32(204, 152, 0, 255),
                "mod_stick" => new Color32(210, 38, 28, 255),
                "forest_guide" => new Color32(26, 168, 86, 255),
                "finger_painter" => new Color32(20, 168, 212, 255),
                "aa_creator" => new Color32(212, 42, 168, 255),
                "illustrator" => new Color32(128, 62, 224, 255),
                _ => new Color32(212, 132, 24, 255)
            };
            FillRoundedBadge(px, sz, bg);

            Color32 fg = new Color32(255, 255, 255, 255);
            if (k == "gt_admin")
            {
                DrawRect(px, sz, 7, 8, 24, 13, fg);
                DrawThickLine(px, sz, 8f, 13f, 8f, 22f, 2f, fg);
                DrawThickLine(px, sz, 16f, 13f, 16f, 24f, 2f, fg);
                DrawThickLine(px, sz, 23f, 13f, 23f, 22f, 2f, fg);
            }
            else if (k == "mod_stick")
            {
                DrawThickLine(px, sz, 7f, 7f, 24f, 24f, 3.0f, fg);
            }
            else if (k == "forest_guide" || k == "early_access")
            {
                DrawDisc(px, sz, 16f, 16f, 7f, fg);
                DrawDisc(px, sz, 16f, 16f, 3.5f, bg);
            }
            else if (k == "finger_painter")
            {
                DrawThickLine(px, sz, 8f, 9f, 22f, 23f, 2.2f, fg);
                DrawDisc(px, sz, 22f, 23f, 3.5f, new Color32(255, 240, 120, 255));
            }
            else
            {
                DrawThickLine(px, sz, 16f, 24f, 24f, 16f, 2.0f, fg);
                DrawThickLine(px, sz, 24f, 16f, 16f, 8f, 2.0f, fg);
                DrawThickLine(px, sz, 16f, 8f, 8f, 16f, 2.0f, fg);
                DrawThickLine(px, sz, 8f, 16f, 16f, 24f, 2.0f, fg);
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            sGtBadgeIconCache[k] = tex;
            return tex;
        }

        private static void FillRoundedBadge(Color32[] px, int sz, Color32 bg)
        {
            Color32 clear = new Color32(0, 0, 0, 0);
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float nx = x - 15.5f;
                    float ny = y - 15.5f;
                    bool inRounded = (Mathf.Abs(nx) <= 13.5f && Mathf.Abs(ny) <= 13.5f) &&
                                     !(Mathf.Abs(nx) > 10.5f && Mathf.Abs(ny) > 10.5f &&
                                       ((Mathf.Abs(nx) - 10.5f) * (Mathf.Abs(nx) - 10.5f) + (Mathf.Abs(ny) - 10.5f) * (Mathf.Abs(ny) - 10.5f) > 9f));
                    px[y * sz + x] = inRounded ? bg : clear;
                }
            }
        }
    }
}
