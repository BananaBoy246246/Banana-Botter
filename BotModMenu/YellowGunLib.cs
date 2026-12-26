using System;
using System.Collections.Generic;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace YellowBotMenu
{
    public enum GunMode
    {
        Off = 0,
        PlacePinAll = 1,
        PlacePinSingle = 2,
        SelectTarget = 3,
        DragBots = 4,
        LineUpBots = 5,
        StareAtPoint = 6,
        AdminShoot = 7,
        AdminLightning = 8,
        AdminFling = 9,
        AdminBring = 10,
        AdminTeleportAll = 11,
        AdminVibrate = 12,
        AdminNotify = 13,
        AdminKick = 14,
        AdminPortalGun = 15,
        AdminPropSpawner = 16,
        RecordFormation = 19,
        AdminCloseGame = 20,
        AdminLockMenu = 21,
        BotTagGun = 22,
        AdminPistolKick = 23,
        AdminPistolCloseGame = 24,
        AdminJailGun = 25,
        PlayerEffectGun = 26,
        BalloonPopGun = 27
    }

    public sealed class AnimatedGunRig : IDisposable
    {
        private readonly bool isRemote;
        private GameObject root;
        private GameObject audioHost;
        private GameObject customModelInstance;
        private string attachedBundleName = "";
        private Animator[] customAnimators = Array.Empty<Animator>();
        private Animation[] customLegacyAnims = Array.Empty<Animation>();
        private ParticleSystem[] customParticles = Array.Empty<ParticleSystem>();
        private AudioSource[] customAudioSources = Array.Empty<AudioSource>();
        private AudioClip[] customBundleClips = Array.Empty<AudioClip>();
        private AudioSource audioSrc;

        private float postFireKeepVisibleTimer;
        private float pistolAnimResetTimer;
        private bool lastVisible;
        private Transform cachedMuzzleTipTf;
        private bool muzzleTipSearched;

        public bool HasCustomModel => customModelInstance != null;
        public bool IsVisible => root != null && root.activeSelf;
        public bool HasActiveEffects => postFireKeepVisibleTimer > 0f || pistolAnimResetTimer > 0f;
        public string AttachedBundleName => attachedBundleName;

        public AnimatedGunRig(string namePrefix, bool isRemote)
        {
            this.isRemote = isRemote;
            Build(namePrefix);
        }

        private void Build(string namePrefix)
        {
            root = new GameObject(namePrefix);
            UnityEngine.Object.DontDestroyOnLoad(root);

            audioHost = new GameObject("YellowBotMenu_GunAudio_" + namePrefix);
            UnityEngine.Object.DontDestroyOnLoad(audioHost);
            audioSrc = audioHost.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = isRemote ? 0.80f : 0.15f;
            audioSrc.minDistance = 2f;
            audioSrc.maxDistance = 38f;
            audioSrc.volume = isRemote ? 0.72f : 0.85f;

            root.SetActive(false);
        }

        public void StopAllAudio()
        {
            if (audioSrc != null)
            {
                try { audioSrc.Stop(); } catch { }
            }
            if (customAudioSources != null)
            {
                for (int i = 0; i < customAudioSources.Length; i++)
                {
                    var aud = customAudioSources[i];
                    if (aud == null) continue;
                    try { aud.Stop(); aud.loop = false; aud.playOnAwake = false; } catch { }
                }
            }
            if (customModelInstance != null)
            {
                try
                {
                    var allAuds = customModelInstance.GetComponentsInChildren<AudioSource>(true);
                    for (int i = 0; i < allAuds.Length; i++)
                    {
                        var aud = allAuds[i];
                        if (aud == null) continue;
                        try { aud.Stop(); aud.loop = false; aud.playOnAwake = false; } catch { }
                    }
                }
                catch { }
            }
        }

        private void StopCustomAudioSources()
        {
            if (customAudioSources == null) return;
            for (int i = 0; i < customAudioSources.Length; i++)
            {
                var aud = customAudioSources[i];
                if (aud == null) continue;
                try { aud.Stop(); aud.loop = false; aud.playOnAwake = false; } catch { }
            }
        }

        public void AttachCustomModel(GameObject modelPrefab, string bundleName, AudioClip[] bundleClips = null)
        {
            if (root == null || modelPrefab == null) return;
            if (customModelInstance != null && string.Equals(attachedBundleName, bundleName, StringComparison.OrdinalIgnoreCase))
            {
                if (bundleClips != null && bundleClips.Length > 0)
                    customBundleClips = bundleClips;
                return;
            }

            StopAllAudio();
            if (customModelInstance != null)
            {
                UnityEngine.Object.Destroy(customModelInstance);
                customModelInstance = null;
                pistolAnimResetTimer = 0f;
            }
            cachedMuzzleTipTf = null;
            muzzleTipSearched = false;

            try
            {
                var inst = UnityEngine.Object.Instantiate(modelPrefab);
                inst.transform.SetParent(root.transform, false);
                inst.name = $"RepoGunModel_{bundleName}";

                // Strip colliders & rigidbodies so held models never interfere with Gorilla Tag physics.
                // Keep the repository prefab's exact localPosition, localRotation, localScale, lights,
                // materials, shaders, animations, and particles untouched.
                foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                    if (col != null) UnityEngine.Object.Destroy(col);
                foreach (var rb in inst.GetComponentsInChildren<Rigidbody>(true))
                    if (rb != null) UnityEngine.Object.Destroy(rb);
                BananaConsole.FixBrokenShadersOnly(inst);

                foreach (var tr in inst.GetComponentsInChildren<TrailRenderer>(true))
                    if (tr != null) tr.Clear();

                customModelInstance = inst;
                attachedBundleName = bundleName ?? "";
                customBundleClips = bundleClips ?? Array.Empty<AudioClip>();
                customAnimators = inst.GetComponentsInChildren<Animator>(true) ?? Array.Empty<Animator>();
                customLegacyAnims = inst.GetComponentsInChildren<Animation>(true) ?? Array.Empty<Animation>();
                customParticles = inst.GetComponentsInChildren<ParticleSystem>(true) ?? Array.Empty<ParticleSystem>();
                customAudioSources = inst.GetComponentsInChildren<AudioSource>(true) ?? Array.Empty<AudioSource>();
                for (int i = 0; i < customAudioSources.Length; i++)
                {
                    var aud = customAudioSources[i];
                    if (aud == null) continue;
                    try { aud.Stop(); } catch { }
                    aud.playOnAwake = false;
                    aud.loop = false;
                    aud.mute = false;
                    aud.spatialBlend = isRemote ? 0.80f : 0.15f;
                    aud.minDistance = 2f;
                    aud.maxDistance = 35f;
                }
            }
            catch
            {
                customModelInstance = null;
            }
        }

        public Vector3 GetMuzzleWorldPos()
        {
            return root != null ? root.transform.position : Vector3.zero;
        }

        public Vector3 GetMuzzleTipWorldPos(Vector3 aimDir, Vector3 fallbackHandPos, float scale)
        {
            Vector3 fwd = aimDir.sqrMagnitude > 0.0001f ? aimDir.normalized : Vector3.forward;
            float s = Mathf.Max(0.25f, scale);
            if (customModelInstance != null)
            {
                if (!muzzleTipSearched)
                {
                    muzzleTipSearched = true;
                    cachedMuzzleTipTf = null;
                    try
                    {
                        foreach (var tf in customModelInstance.GetComponentsInChildren<Transform>(true))
                        {
                            if (tf == null || tf == customModelInstance.transform) continue;
                            string n = tf.name != null ? tf.name.ToLowerInvariant() : "";
                            if (n.Contains("muzzle") || n.Contains("barrel") || n.Contains("firepoint") || n.Contains("shootpoint") || n.Contains("tip"))
                            {
                                cachedMuzzleTipTf = tf;
                                break;
                            }
                        }
                    }
                    catch { cachedMuzzleTipTf = null; }
                }
                if (cachedMuzzleTipTf != null)
                    return cachedMuzzleTipTf.position;

                try
                {
                    var renderers = customModelInstance.GetComponentsInChildren<Renderer>(false);
                    bool foundAny = false;
                    float maxProj = float.NegativeInfinity;
                    Vector3 boundsCenterSum = Vector3.zero;
                    int boundsCount = 0;
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        var r = renderers[i];
                        if (r == null || !r.enabled) continue;
                        Bounds b = r.bounds;
                        Vector3 ext = b.extents;
                        Vector3 ctr = b.center;
                        boundsCenterSum += ctr;
                        boundsCount++;
                        foundAny = true;
                        for (int sx = -1; sx <= 1; sx += 2)
                        {
                            for (int sy = -1; sy <= 1; sy += 2)
                            {
                                for (int sz = -1; sz <= 1; sz += 2)
                                {
                                    Vector3 corner = new Vector3(ctr.x + ext.x * sx, ctr.y + ext.y * sy, ctr.z + ext.z * sz);
                                    float proj = Vector3.Dot(corner - fallbackHandPos, fwd);
                                    if (proj > maxProj) maxProj = proj;
                                }
                            }
                        }
                    }
                    if (foundAny)
                    {
                        float clampedProj = Mathf.Clamp(maxProj, 0.06f * s, 0.55f * s);
                        Vector3 avgCtr = boundsCenterSum / Mathf.Max(1, boundsCount);
                        Vector3 relCtr = avgCtr - fallbackHandPos;
                        Vector3 lateral = relCtr - fwd * Vector3.Dot(relCtr, fwd);
                        if (lateral.sqrMagnitude > (0.25f * s) * (0.25f * s))
                            lateral = Vector3.zero;
                        return fallbackHandPos + lateral + fwd * clampedProj;
                    }
                }
                catch { }
            }
            return fallbackHandPos + fwd * (0.20f * s);
        }

        public void SetVisible(bool visible)
        {
            if (root == null) return;
            if (visible && !HasCustomModel) visible = false;
            if (!visible && postFireKeepVisibleTimer > 0f)
            {
                lastVisible = false;
                return;
            }
            if (lastVisible != visible)
            {
                lastVisible = visible;
                if (!visible) StopCustomAudioSources();
                root.SetActive(visible);
            }
        }

        public void AttachToHandAnchor(Transform handAnchor, Color accentColor, bool triggerHeld)
        {
            if (root == null || handAnchor == null) return;
            if (root.transform.parent != handAnchor)
                root.transform.SetParent(handAnchor, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
        }

        public void SetWorldPoseForPc(Vector3 pos, Quaternion rot, float scale, Color accentColor, bool triggerHeld)
        {
            if (root == null) return;
            if (root.transform.parent != null)
                root.transform.SetParent(null, false);
            root.transform.SetPositionAndRotation(pos, rot);
            root.transform.localScale = Vector3.one * Mathf.Clamp(scale, 0.2f, 4f);
        }

        private static bool IsForbiddenGunAudio(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n.Contains("noli") || n.Contains("nulli") || n.Contains("music") || n.Contains("song") ||
                   n.Contains("theme") || n.Contains("ambient") || n.Contains("idle") || n.Contains("explode") ||
                   n.Contains("bomb") || n.Contains("flip") || n.Contains("unsheath") || n.Contains("slash") ||
                   n.Contains("lunge") || n.Contains("drop") || n.Contains("hold") || n.Contains("star") ||
                   n.Contains("burger") || n.Contains("chez") || n.Contains("clone");
        }

        private static bool IsGunfireClipName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n.Contains("shoot") || n.Contains("fire") || n.Contains("gun") || n.Contains("shot") ||
                   n.Contains("blast") || n.Contains("bang") || n.Contains("pistol") || n.Contains("rifle") ||
                   n.Contains("shotgun") || n.Contains("sniper") || n.Contains("saw") || n.Contains("portal") ||
                   n.Contains("laser") || n.Contains("beam") || n.Contains("pew");
        }

        public void Fire(Vector3 hitPos, Vector3 hitNormal, Color accentColor)
        {
            if (root == null || customModelInstance == null) return;
            postFireKeepVisibleTimer = 0.14f;

            bool playedCustomAudio = false;
            bool isConsolePistol = string.Equals(attachedBundleName, "console.main1:pistol", StringComparison.OrdinalIgnoreCase);
            bool isMultiAssetBundle = BananaConsole.IsMultiAssetBundle(attachedBundleName);

            if (isConsolePistol)
            {
                Transform modelTf = customModelInstance.transform.Find("Model");
                var pAnim = modelTf != null ? modelTf.GetComponent<Animator>() : null;
                if (pAnim != null && pAnim.isActiveAndEnabled)
                {
                    try
                    {
                        pAnim.Play("Shoot", 0, 0f);
                        pAnim.Update(0f);
                        pistolAnimResetTimer = 0.38f;
                    }
                    catch { }
                }
                AudioClip pClip = BananaConsole.Instance?.FindBundleAudioClip("console.main1", "pistolshoot");
                if (pClip == null && customBundleClips != null)
                {
                    for (int i = 0; i < customBundleClips.Length; i++)
                    {
                        var cc = customBundleClips[i];
                        if (cc != null && cc.name != null && cc.name.IndexOf("pistolshoot", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            pClip = cc;
                            break;
                        }
                    }
                }
                if (pClip != null && audioSrc != null)
                {
                    try
                    {
                        if (audioHost != null)
                        {
                            if (!audioHost.activeSelf) audioHost.SetActive(true);
                            audioHost.transform.position = root.transform.position;
                        }
                        audioSrc.enabled = true;
                        audioSrc.mute = false;
                        audioSrc.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                        audioSrc.PlayOneShot(pClip, isRemote ? 0.72f : 0.85f);
                        playedCustomAudio = true;
                    }
                    catch { }
                }
                if (!playedCustomAudio)
                {
                    for (int i = 0; i < customAudioSources.Length; i++)
                    {
                        var aud = customAudioSources[i];
                        if (aud == null || !aud.isActiveAndEnabled || aud.clip == null) continue;
                        if (aud.clip.name != null && aud.clip.name.IndexOf("pistol", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            try
                            {
                                aud.mute = false;
                                aud.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                                aud.PlayOneShot(aud.clip, isRemote ? 0.72f : 0.85f);
                                playedCustomAudio = true;
                                break;
                            }
                            catch { }
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < customAnimators.Length; i++)
                {
                    var an = customAnimators[i];
                    if (an == null || !an.isActiveAndEnabled) continue;
                    try
                    {
                        bool triggered = false;
                        foreach (var pr in an.parameters)
                        {
                            if (pr.type == AnimatorControllerParameterType.Trigger &&
                                (pr.name.IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 pr.name.IndexOf("shoot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 pr.name.IndexOf("recoil", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                an.ResetTrigger(pr.nameHash);
                                an.SetTrigger(pr.nameHash);
                                triggered = true;
                            }
                        }
                        if (!triggered)
                        {
                            int curHash = an.GetCurrentAnimatorStateInfo(0).fullPathHash;
                            if (curHash != 0) an.Play(curHash, 0, 0f);
                            else an.Play(0, 0, 0f);
                            an.Update(0f);
                        }
                    }
                    catch { }
                }
            }

            for (int i = 0; i < customLegacyAnims.Length; i++)
            {
                var la = customLegacyAnims[i];
                if (la == null || !la.isActiveAndEnabled) continue;
                try { la.Rewind(); la.Play(); } catch { }
            }
            for (int i = 0; i < customParticles.Length; i++)
            {
                var ps = customParticles[i];
                if (ps == null) continue;
                try { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ps.Play(true); } catch { }
            }

            if (!playedCustomAudio && !isMultiAssetBundle)
            {
                for (int i = 0; i < customAudioSources.Length; i++)
                {
                    var aud = customAudioSources[i];
                    if (aud == null || !aud.isActiveAndEnabled || aud.clip == null) continue;
                    if (aud.loop || aud.clip.length <= 0.02f || aud.clip.length > 4.0f) continue;
                    if (IsForbiddenGunAudio(aud.clip.name) || IsForbiddenGunAudio(aud.gameObject.name)) continue;
                    try { aud.pitch = 1f; aud.PlayOneShot(aud.clip); playedCustomAudio = true; } catch { }
                }
            }

            if (!playedCustomAudio && audioSrc != null && !isMultiAssetBundle)
            {
                AudioClip repoClip = null;
                if (customBundleClips != null && customBundleClips.Length > 0)
                {
                    for (int i = 0; i < customBundleClips.Length; i++)
                    {
                        var cc = customBundleClips[i];
                        if (cc == null || cc.length <= 0.02f || cc.length > 4.0f) continue;
                        if (IsForbiddenGunAudio(cc.name)) continue;
                        if (IsGunfireClipName(cc.name)) { repoClip = cc; break; }
                    }
                    if (repoClip == null && customBundleClips.Length == 1 && customBundleClips[0] != null &&
                        customBundleClips[0].length > 0.02f && customBundleClips[0].length <= 4.0f &&
                        !IsForbiddenGunAudio(customBundleClips[0].name))
                        repoClip = customBundleClips[0];
                }
                if (repoClip == null && string.Equals(attachedBundleName, "overkillgun", StringComparison.OrdinalIgnoreCase) && BananaConsole.Instance != null)
                {
                    var okClips = BananaConsole.Instance.GetBundleAudioClips("overkillfire");
                    if (okClips != null)
                    {
                        for (int i = 0; i < okClips.Length; i++)
                        {
                            var cc = okClips[i];
                            if (cc != null && cc.length > 0.02f && cc.length <= 4.0f && !IsForbiddenGunAudio(cc.name))
                            {
                                repoClip = cc;
                                break;
                            }
                        }
                    }
                }
                if (repoClip != null)
                {
                    try
                    {
                        if (audioHost != null)
                        {
                            if (!audioHost.activeSelf) audioHost.SetActive(true);
                            audioHost.transform.position = root.transform.position;
                        }
                        audioSrc.enabled = true;
                        audioSrc.mute = false;
                        audioSrc.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                        audioSrc.PlayOneShot(repoClip, isRemote ? 0.72f : 0.85f);
                    }
                    catch { }
                }
            }
        }

        public void TickEffects(float dt)
        {
            if (dt <= 0f || !HasActiveEffects) return;

            if (postFireKeepVisibleTimer > 0f)
            {
                postFireKeepVisibleTimer = Mathf.Max(0f, postFireKeepVisibleTimer - dt);
                if (postFireKeepVisibleTimer <= 0f && !lastVisible && root != null && root.activeSelf)
                {
                    StopCustomAudioSources();
                    root.SetActive(false);
                }
            }

            if (pistolAnimResetTimer > 0f)
            {
                pistolAnimResetTimer = Mathf.Max(0f, pistolAnimResetTimer - dt);
                if (pistolAnimResetTimer <= 0f && customModelInstance != null)
                {
                    Transform modelTf = customModelInstance.transform.Find("Model");
                    var pAnim = modelTf != null ? modelTf.GetComponent<Animator>() : null;
                    if (pAnim != null && pAnim.isActiveAndEnabled)
                    {
                        try { pAnim.Play("Default", 0, 0f); } catch { }
                    }
                }
            }
        }

        public void Dispose()
        {
            StopAllAudio();
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            if (audioHost != null) UnityEngine.Object.Destroy(audioHost);
            audioHost = null;
        }
    }

    /// <summary>
    /// Yellow ii's Stupid Menu-style GunLibrary for bot tools, plus pure GitHub-repository
    /// admin gun handling (zero GunLib beam/pointer on any admin gun, shoots straight from hand front).
    /// </summary>
    public sealed class YellowGunLib : IDisposable
    {
        private readonly MenuConfig config;
        private readonly BotBridgeClient bridge;
        private readonly BananaConsole console;

        private GameObject gunPointer;
        private LineRenderer gunLine;
        private AnimatedGunRig localGunRig;
        private bool nextPortalOrange;
        private readonly List<GameObject> spawnGhostPool = new List<GameObject>(8);
        private int builtShape = -1;
        private Shader cachedShader;

        private bool prevTriggerDown;
        private bool wasDragging;
        private Vector3 lastDragPoint;
        private bool isDraggingLine;
        private Vector3 lineDragStart;
        private Vector3 lineDragEnd;
        private float nextAutoFireAt;
        private float nextAdminDelay;
        private readonly Dictionary<int, float> lastGunHitAtByActor = new Dictionary<int, float>();
        private bool lastEquippedBroadcast;
        private bool lastEquippedLeft;
        private float nextEquipSyncAt;

        private readonly Dictionary<int, GameObject> pinMarkers = new Dictionary<int, GameObject>();
        private readonly List<GameObject> linePreviewMarkers = new List<GameObject>();
        private LineRenderer linePreviewStrip;

        public static readonly string[] FormationLabels =
        {
            "Circle", "Line", "V-Formation", "Wall", "Totem Stack"
        };

        public static readonly float[] LineUpSpacingPresets = { 0.45f, 0.58f, 0.72f, 0.90f, 1.15f };
        public static readonly string[] LineUpSpacingLabels =
        {
            "Tight (0.45m)", "Shoulder (0.58m)", "Close (0.72m)", "Normal (0.90m)", "Wide (1.15m)"
        };

        public static readonly string[] AdminGunBundleNames =
        {
            "console.main1:Pistol", "shotgun1", "sawgun", "portalgun", "overkillgun", "l115a33",
            "purpleshoot", "namelesslaser", "beam"
        };

        public static readonly string[] AdminGunModelLabels =
        {
            "Console Pistol (console.main1)", "Shotgun (shotgun1)", "Saw Gun (sawgun)", "Portal Gun (portalgun)", "Overkill Gun (overkillgun)", "L115A3 Sniper (Seralyth)",
            "Purple Shooter (purpleshoot)", "Nameless Laser (namelesslaser)", "Beam Cannon (beam)"
        };

        public GunMode ActiveMode = GunMode.Off;
        private GunMode prevActiveMode = GunMode.Off;
        private GunMode pendingSavedGunMode = GunMode.Off;
        private bool hasPendingSavedGunMode;
        public int NextPinSlot = 0;
        public int FormationIndex = 0;
        public float LineUpSpacing = 0.58f;
        public int AdminGunModelIndex = 0;

        public string GetActiveAdminGunBundleName()
        {
            if (ActiveMode == GunMode.AdminPortalGun) return "portalgun";
            if (ActiveMode == GunMode.AdminPistolKick || ActiveMode == GunMode.AdminPistolCloseGame) return "console.main1:Pistol";
            return AdminGunBundleNames[Mathf.Clamp(AdminGunModelIndex, 0, AdminGunBundleNames.Length - 1)];
        }

        public string GetActiveAdminGunLabel() =>
            AdminGunModelLabels[Mathf.Clamp(AdminGunModelIndex, 0, AdminGunModelLabels.Length - 1)];

        public static bool IsAdminGunMode(GunMode m) =>
            (m >= GunMode.AdminShoot && m <= GunMode.AdminPropSpawner) ||
            m == GunMode.AdminCloseGame ||
            m == GunMode.AdminLockMenu ||
            m == GunMode.AdminPistolKick ||
            m == GunMode.AdminPistolCloseGame ||
            m == GunMode.AdminJailGun;

        public static bool IsHeld3DRepoGunMode(GunMode m) =>
            m == GunMode.AdminShoot ||
            m == GunMode.AdminPistolKick ||
            m == GunMode.AdminPistolCloseGame ||
            m == GunMode.AdminPortalGun;

        private static bool IsPlayerTargetAdminGunMode(GunMode m) =>
            m == GunMode.AdminFling ||
            m == GunMode.AdminBring ||
            m == GunMode.AdminVibrate ||
            m == GunMode.AdminNotify ||
            m == GunMode.AdminKick ||
            m == GunMode.AdminCloseGame ||
            m == GunMode.AdminJailGun ||
            m == GunMode.AdminLockMenu;

        public int GetLineUpSpacingPresetIndex()
        {
            int best = 1;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < LineUpSpacingPresets.Length; i++)
            {
                float d = Math.Abs(LineUpSpacingPresets[i] - LineUpSpacing);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }

        public YellowGunLib(MenuConfig config, BotBridgeClient bridge, BananaConsole console = null)
        {
            this.config = config;
            this.bridge = bridge;
            this.console = console;
            if (config != null)
            {
                AdminGunModelIndex = Mathf.Clamp(config.AdminGunModelIndex, 0, AdminGunBundleNames.Length - 1);
                LineUpSpacing = Mathf.Clamp(config.LineUpSpacing <= 0.1f ? 0.58f : config.LineUpSpacing, 0.35f, 3.0f);
                FormationIndex = Mathf.Clamp(config.FormationIndex, 0, FormationLabels.Length - 1);
                if (Enum.IsDefined(typeof(GunMode), config.ActiveGunMode))
                {
                    GunMode restored = (GunMode)config.ActiveGunMode;
                    if (restored != GunMode.Off)
                    {
                        if (IsAdminGunMode(restored))
                        {
                            pendingSavedGunMode = restored;
                            hasPendingSavedGunMode = true;
                        }
                        else
                        {
                            ActiveMode = restored;
                        }
                    }
                }
            }
        }

        public void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.AdminGunModelIndex = Mathf.Clamp(AdminGunModelIndex, 0, AdminGunBundleNames.Length - 1);
            cfg.LineUpSpacing = LineUpSpacing;
            cfg.FormationIndex = FormationIndex;
            cfg.ActiveGunMode = (int)(hasPendingSavedGunMode ? pendingSavedGunMode : ActiveMode);
        }

        private Shader GetGuiShader()
        {
            if (cachedShader == null)
                cachedShader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
            return cachedShader;
        }

        private static int RaycastLayerMask()
        {
            // Include geometry + player rigs; exclude IgnoreRaycast (2) and UI (5).
            return ~((1 << 2) | (1 << 5));
        }

        private static int cachedBulletLayerMask = 0;

        private static int GunBulletLayerMask()
        {
            if (cachedBulletLayerMask != 0) return cachedBulletLayerMask;
            int mask = 0;
            string[] layers = { "Default", "Gorilla Object", "Gorilla Tag Collider" };
            for (int i = 0; i < layers.Length; i++)
            {
                int l = LayerMask.NameToLayer(layers[i]);
                if (l >= 0) mask |= (1 << l);
            }
            cachedBulletLayerMask = mask != 0 ? mask : RaycastLayerMask();
            return cachedBulletLayerMask;
        }

        private static bool TryGetTrueHandPose(bool leftHand, float scale, out Vector3 pos, out Quaternion rot, out Vector3 up, out Vector3 forward, out Vector3 right)
        {
            Transform ctrlTf = leftHand
                ? GorillaTagger.Instance?.leftHandTransform
                : GorillaTagger.Instance?.rightHandTransform;
            if (ctrlTf != null && GTPlayer.Instance != null)
            {
                var hs = leftHand ? GTPlayer.Instance.LeftHand : GTPlayer.Instance.RightHand;
                rot = ctrlTf.rotation * hs.handRotOffset;
                pos = ctrlTf.position + ctrlTf.rotation * (hs.handOffset * scale);
                up = rot * Vector3.up;
                forward = rot * Vector3.forward;
                right = rot * Vector3.right;
                return true;
            }
            Transform fallbackTf = BananaConsole.GetLocalAdminHandAnchor(leftHand) ?? ctrlTf;
            if (fallbackTf != null)
            {
                pos = fallbackTf.position;
                rot = fallbackTf.rotation;
                up = fallbackTf.up;
                forward = fallbackTf.forward;
                right = fallbackTf.right;
                return true;
            }
            pos = Vector3.zero;
            rot = Quaternion.identity;
            up = Vector3.up;
            forward = Vector3.forward;
            right = Vector3.right;
            return false;
        }

        private static bool CastBulletRay(Vector3 rayStart, Vector3 rayDir, float maxDist, out RaycastHit bestHit, out VRRig directHitRig, out float stopDist)
        {
            bestHit = default;
            directHitRig = null;
            stopDist = maxDist;
            if (rayDir.sqrMagnitude < 0.0001f) return false;
            Vector3 d = rayDir.normalized;
            RaycastHit[] hits = Physics.RaycastAll(rayStart, d, maxDist, GunBulletLayerMask(), QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Transform localRoot = GorillaTagger.Instance != null ? GorillaTagger.Instance.transform : null;
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                VRRig r = h.collider.GetComponentInParent<VRRig>();
                if (r != null && r.isLocal) continue;
                if (localRoot != null && h.collider.transform.IsChildOf(localRoot)) continue;
                bestHit = h;
                stopDist = h.distance;
                directHitRig = (r != null && !r.isLocal) ? r : null;
                return true;
            }
            return false;
        }

        private static VRRig FindStrictBulletHitPlayerRig(Vector3 rayStart, Vector3 rayDir, float stopDist, VRRig directHitRig)
        {
            if (directHitRig != null && !directHitRig.isLocal) return directHitRig;
            try
            {
                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null || rayDir.sqrMagnitude < 0.0001f) return null;
                Vector3 d = rayDir.normalized;
                float maxT = Mathf.Max(0f, stopDist);
                VRRig best = null;
                float bestT = float.MaxValue;
                for (int i = 0; i < rigs.Count; i++)
                {
                    VRRig r = rigs[i];
                    if (r == null || r.isLocal) continue;
                    float rad = 0.26f * Mathf.Max(0.5f, r.scaleFactor);
                    Vector3 torso = r.transform.position + Vector3.up * 0.12f;
                    Vector3 head = r.headMesh != null ? r.headMesh.transform.position : (r.transform.position + Vector3.up * 0.35f);

                    float tTorso = Vector3.Dot(torso - rayStart, d);
                    if (tTorso >= 0f && tTorso <= maxT && tTorso < bestT)
                    {
                        Vector3 closest = rayStart + d * tTorso;
                        if (Vector3.Distance(torso, closest) <= rad)
                        {
                            bestT = tTorso;
                            best = r;
                        }
                    }

                    float tHead = Vector3.Dot(head - rayStart, d);
                    if (tHead >= 0f && tHead <= maxT && tHead < bestT)
                    {
                        Vector3 closest = rayStart + d * tHead;
                        if (Vector3.Distance(head, closest) <= rad)
                        {
                            bestT = tHead;
                            best = r;
                        }
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        private void SyncRemoteEquip(bool equipped, bool leftHand)
        {
            if (console == null || !BananaConsole.IsLocalAdmin) return;
            string bundleName = GetActiveAdminGunBundleName();
            bool needSend = equipped != lastEquippedBroadcast || leftHand != lastEquippedLeft ||
                            (equipped && Time.realtimeSinceStartup >= nextEquipSyncAt);
            if (!needSend) return;
            lastEquippedBroadcast = equipped;
            lastEquippedLeft = leftHand;
            nextEquipSyncAt = Time.realtimeSinceStartup + 2.5f;
            console.BroadcastGunEquip(equipped, leftHand, bundleName);
        }

        public void Tick(bool menuBlocksPcClick)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            localGunRig?.TickEffects(dt);
            if (bridge.SlotTargets.Count > 0 || pinMarkers.Count > 0)
                SyncPinMarkers();

            // Deferred saved admin gun restore once auth + rig are ready
            if (hasPendingSavedGunMode)
            {
                if (ActiveMode != GunMode.Off)
                {
                    hasPendingSavedGunMode = false;
                }
                else if (BananaConsole.IsLocalAdmin && VRRig.LocalRig != null)
                {
                    ActiveMode = pendingSavedGunMode;
                    hasPendingSavedGunMode = false;
                }
            }

            // Admin-only gun guard
            if (IsAdminGunMode(ActiveMode) && !BananaConsole.IsLocalAdmin)
                ActiveMode = GunMode.Off;

            if (ActiveMode != prevActiveMode)
            {
                if (IsAdminGunMode(prevActiveMode) && !IsAdminGunMode(ActiveMode))
                    localGunRig?.StopAllAudio();
                prevActiveMode = ActiveMode;
            }

            if (ActiveMode == GunMode.Off)
            {
                HideGunVisuals();
                HideLinePreview();
                HideSpawnGhosts();
                SyncRemoteEquip(false, config.SwapGunHand);
                isDraggingLine = false;
                prevTriggerDown = false;
                EndDragIfNeeded();
                return;
            }

            // Pre-warm the selected GitHub repo 3D Admin Gun bundle so it appears immediately on grip
            if (IsHeld3DRepoGunMode(ActiveMode) && BananaConsole.IsLocalAdmin && console != null)
            {
                string prewarm = GetActiveAdminGunBundleName();
                console.EnsureGunModelLoaded(prewarm, null);
            }

            var poller = ControllerInputPoller.instance;
            bool leftHand = config.SwapGunHand;

            bool vrGrip = false;
            float vrTrigger = 0f;
            if (poller != null)
            {
                vrGrip = leftHand ? poller.leftGrab : poller.rightGrab;
                vrTrigger = ControllerInputPoller.TriggerFloat(leftHand ? XRNode.LeftHand : XRNode.RightHand);
            }

            bool pcAim = !menuBlocksPcClick && Mouse.current != null && Mouse.current.rightButton.isPressed;
            bool pcFire = !menuBlocksPcClick && Mouse.current != null && Mouse.current.leftButton.isPressed;

            if (!vrGrip && !pcAim)
            {
                HideGunVisuals();
                HideSpawnGhosts();
                SyncRemoteEquip(false, leftHand);
                if (isDraggingLine)
                {
                    CommitLineUp(lineDragStart, lineDragEnd, leftHand);
                    isDraggingLine = false;
                }
                HideLinePreview();
                prevTriggerDown = false;
                EndDragIfNeeded();
                return;
            }

            Transform handTf = leftHand
                ? GorillaTagger.Instance?.leftHandTransform
                : GorillaTagger.Instance?.rightHandTransform;

            Vector3 origin = handTf != null ? handTf.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            Vector3 dir = handTf != null ? handTf.forward : (Camera.main != null ? Camera.main.transform.forward : Vector3.forward);
            Vector3 up = handTf != null ? -handTf.up : Vector3.up;
            Vector3 right = handTf != null ? handTf.right : Vector3.right;

            float scale = GTPlayer.Instance != null ? Mathf.Max(0.25f, GTPlayer.Instance.scale) : 1f;
            bool hasHit;
            RaycastHit hit;

            if (pcAim && Camera.main != null && Mouse.current != null)
            {
                Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
                origin = ray.origin;
                dir = ray.direction;
                up = Camera.main.transform.up;
                right = Camera.main.transform.right;
                hasHit = Physics.Raycast(ray, out hit, 512f, RaycastLayerMask());
            }
            else
            {
                hasHit = Physics.Raycast(origin + dir * (0.25f * scale), dir, out hit, 512f, RaycastLayerMask());
            }

            Vector3 endPos = hasHit ? hit.point : (origin + dir * 48f);
            Vector3 hitNormal = hasHit ? hit.normal : -dir;
            Vector3 pinPos = ComputeStandingPinPos(hasHit, hit, endPos);
            bool firing = vrTrigger >= 0.5f || pcFire;
            bool fireEdge = firing && !prevTriggerDown;
            prevTriggerDown = firing;

            // Handle Admin-Only Console Guns:
            // - Handheld 3D repo guns (AdminShoot, AdminPistolKick, AdminPistolCloseGame, AdminPortalGun): no GunLib beam/pointer, shoots straight from hand/gun front.
            // - Utility admin guns (Fling, Notify, Bring, Lightning, TP All, Vibrate, Kick, Close Game, Jail, Lock Menu, Prop Spawner): full GunLib beam & pointer.
            if (IsAdminGunMode(ActiveMode))
            {
                HideLinePreview();
                HideSpawnGhosts();
                isDraggingLine = false;
                if (wasDragging) EndDragIfNeeded();

                bool show3DGun = IsHeld3DRepoGunMode(ActiveMode) && BananaConsole.IsLocalAdmin;
                Vector3 bulletStart = origin;
                VRRig bRig = null;
                float bStopDist = 512f;
                if (show3DGun)
                {
                    if (gunPointer != null) gunPointer.SetActive(false);
                    if (gunLine != null) gunLine.gameObject.SetActive(false);

                    if (localGunRig == null)
                        localGunRig = new AnimatedGunRig("YellowBotMenu_LocalGunRig", isRemote: false);
                    string wantBundle = GetActiveAdminGunBundleName();
                    if (console != null && !string.Equals(localGunRig.AttachedBundleName, wantBundle, StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(wantBundle, "overkillgun", StringComparison.OrdinalIgnoreCase))
                            console.EnsureGunModelLoaded("overkillfire", null);
                        console.EnsureGunModelLoaded(wantBundle, prefab =>
                        {
                            if (localGunRig != null && string.Equals(GetActiveAdminGunBundleName(), wantBundle, StringComparison.OrdinalIgnoreCase))
                                localGunRig.AttachCustomModel(prefab, wantBundle, console.GetBundleAudioClips(wantBundle));
                        });
                    }
                    if (pcAim && Camera.main != null)
                    {
                        bulletStart = origin;
                        hasHit = CastBulletRay(bulletStart, dir, 512f, out RaycastHit bHit, out bRig, out bStopDist);
                        hit = bHit;
                        endPos = hasHit ? bHit.point : (origin + dir * 48f);
                        hitNormal = hasHit ? bHit.normal : -dir;

                        Transform camTf = Camera.main.transform;
                        Vector3 gunPos = camTf.position + camTf.right * 0.24f - camTf.up * 0.16f + camTf.forward * 0.44f;
                        Vector3 aimVec = (endPos - gunPos);
                        Quaternion gunRot = aimVec.sqrMagnitude > 0.01f ? Quaternion.LookRotation(aimVec.normalized, camTf.up) : camTf.rotation;
                        localGunRig.SetWorldPoseForPc(gunPos, gunRot, scale, config.GetGunColor(), firing);
                    }
                    else
                    {
                        // Exact 1:1 Seralyth/Console hand anchor: VRRig.LocalRig.*HandTransform.parent (Console.cs:1886-1898)
                        Transform handAnchor = BananaConsole.GetLocalAdminHandAnchor(leftHand);
                        if (handAnchor != null)
                            localGunRig.AttachToHandAnchor(handAnchor, config.GetGunColor(), firing);

                        // Match Pixelyth ShootPistol true Gorilla hand pose + barrel-tip bullet raycast (no upward GunLib pitch!)
                        if (TryGetTrueHandPose(leftHand, scale, out Vector3 truePos, out _, out Vector3 trueUp, out Vector3 trueFwd, out Vector3 trueRight))
                        {
                            Vector3 muzzleTip = localGunRig.GetMuzzleTipWorldPos(trueFwd, truePos, scale);
                            float tipDist = Vector3.Distance(truePos, muzzleTip);
                            bulletStart = muzzleTip - trueFwd * Mathf.Min(0.10f * scale, tipDist);
                            hasHit = CastBulletRay(bulletStart, trueFwd, 512f, out RaycastHit bHit, out bRig, out bStopDist);
                            hit = bHit;
                            origin = muzzleTip;
                            dir = trueFwd;
                            up = trueUp;
                            right = trueRight;
                            endPos = hasHit ? bHit.point : (muzzleTip + trueFwd * 48f);
                            hitNormal = hasHit ? bHit.normal : -trueFwd;
                        }
                    }
                    localGunRig.SetVisible(true);
                    SyncRemoteEquip(true, leftHand);
                }
                else
                {
                    if (localGunRig != null) localGunRig.SetVisible(false);
                    SyncRemoteEquip(false, leftHand);

                    Vector3 gunEnd = endPos;
                    if (IsPlayerTargetAdminGunMode(ActiveMode))
                    {
                        VRRig lockedRig = FindHitPlayerRig(hasHit, hit, origin, dir, endPos);
                        if (lockedRig != null)
                            gunEnd = lockedRig.transform.position + Vector3.up * 0.15f;
                    }
                    RenderYellowGun(origin, gunEnd, up, right, firing, scale);
                }

                bool isContinuousGun = ActiveMode == GunMode.AdminShoot
                    || ActiveMode == GunMode.AdminPistolKick
                    || ActiveMode == GunMode.AdminPistolCloseGame;
                bool shouldFire = isContinuousGun
                    ? (firing && Time.realtimeSinceStartup >= nextAutoFireAt)
                    : (fireEdge && Time.realtimeSinceStartup >= nextAdminDelay);

                if (shouldFire)
                {
                    Color c = config.GetGunColor();
                    if (show3DGun)
                    {
                        localGunRig?.Fire(endPos, hitNormal, c);
                        console?.BroadcastGunFire(leftHand, endPos, hitNormal, c, GetActiveAdminGunBundleName());
                    }
                    TriggerHaptic(leftHand);

                    if (ActiveMode == GunMode.AdminShoot)
                    {
                        nextAutoFireAt = Time.realtimeSinceStartup + 0.18f;
                        if (config.AdminGunHitAction > 0)
                        {
                            VRRig hitRig = FindStrictBulletHitPlayerRig(bulletStart, dir, bStopDist, bRig);
                            if (hitRig?.Creator != null && CanHitActorWithContinuousGun(hitRig.Creator.ActorNumber))
                                ApplyAdminGunModerationHit(hitRig.Creator, config.AdminGunHitAction);
                        }
                    }
                    else if (isContinuousGun)
                    {
                        nextAutoFireAt = Time.realtimeSinceStartup + 0.18f;
                        VRRig strictRig = FindStrictBulletHitPlayerRig(bulletStart, dir, bStopDist, bRig);
                        if (strictRig?.Creator != null && CanHitActorWithContinuousGun(strictRig.Creator.ActorNumber))
                            ExecuteAdminGunShot(ActiveMode, hasHit, hit, origin, dir, endPos, hitNormal, true, strictRig);
                    }
                    else
                    {
                        nextAdminDelay = Time.realtimeSinceStartup + (ActiveMode == GunMode.AdminLightning ? 0.14f : 0.25f);
                        ExecuteAdminGunShot(ActiveMode, hasHit, hit, origin, dir, endPos, hitNormal, false, null);
                    }
                }
                return;
            }

            if (localGunRig != null) localGunRig.SetVisible(false);
            SyncRemoteEquip(false, leftHand);

            RenderYellowGun(origin, endPos, up, right, firing, scale);

            // #36: In-Game Bot Spawn Preview Ghosts for PlacePinAll, PlacePinSingle, LineUpBots
            UpdateSpawnPreviewGhosts(pinPos, right, ActiveMode);

            if (ActiveMode == GunMode.DragBots)
            {
                if (fireEdge) localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                if (firing)
                {
                    wasDragging = true;
                    lastDragPoint = pinPos;
                    bridge.CopyMovement = false;
                    bridge.FreezeBots = false;
                    bridge.GrabMode = 1;
                    bridge.GrabPos = lastDragPoint;
                }
                else if (wasDragging)
                {
                    wasDragging = false;
                    bridge.GrabMode = 0;
                    PinAllBotsAround(lastDragPoint);
                }
                return;
            }

            if (wasDragging)
                EndDragIfNeeded();

            if (ActiveMode == GunMode.LineUpBots)
            {
                int n = bridge.EngineJoinedCount > 0 ? bridge.EngineJoinedCount : Math.Max(1, bridge.BotCount);
                if (fireEdge)
                {
                    localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                    isDraggingLine = true;
                    lineDragStart = pinPos;
                    lineDragEnd = pinPos;
                }
                if (firing && isDraggingLine)
                {
                    lineDragEnd = pinPos;
                    bool isSpan = (lineDragEnd - lineDragStart).sqrMagnitude >= 0.20f;
                    ComputeLineUpSpots(lineDragStart, lineDragEnd, isSpan, n, out Vector3[] previewSpots, out _);
                    RenderLinePreview(previewSpots);
                }
                else if (!firing && isDraggingLine)
                {
                    CommitLineUp(lineDragStart, lineDragEnd, leftHand);
                    isDraggingLine = false;
                    HideLinePreview();
                }
                else
                {
                    ComputeLineUpSpots(pinPos, pinPos, false, n, out Vector3[] previewSpots, out _);
                    RenderLinePreview(previewSpots);
                }
                return;
            }
            HideLinePreview();
            isDraggingLine = false;

            if (ActiveMode == GunMode.PlacePinAll && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                PinAllBotsAround(pinPos);
                TriggerHaptic(leftHand);
            }
            else if (ActiveMode == GunMode.PlacePinSingle && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                int slot = NextPinSlot % Math.Max(1, bridge.BotCount);
                bridge.SlotTargets[slot] = pinPos;
                bridge.CopyMovement = false;
                bridge.Mode = 0;
                bridge.FreezeBots = true;
                NextPinSlot = (slot + 1) % Math.Max(1, bridge.BotCount);
                TriggerHaptic(leftHand);
            }
            else if (ActiveMode == GunMode.SelectTarget && fireEdge && hasHit && hit.collider != null)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                var targetRig = hit.collider.GetComponentInParent<VRRig>();
                if (targetRig != null && !targetRig.isLocal)
                {
                    var np = targetRig.Creator;
                    if (np != null)
                    {
                        bridge.TargetMode = 2;
                        bridge.TargetActor = np.ActorNumber;
                        bridge.TargetLabel = string.IsNullOrEmpty(np.NickName) ? $"#{np.ActorNumber}" : np.NickName;
                        TriggerHaptic(leftHand);
                    }
                }
            }
            else if (ActiveMode == GunMode.BotTagGun && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                var targetRig = FindHitPlayerRig(hasHit, hit, origin, dir, endPos);
                if (targetRig != null && !targetRig.isLocal && targetRig.Creator != null)
                {
                    var np = targetRig.Creator;
                    bridge.TriggerBotTagGun(np.ActorNumber, np.NickName);
                    string nm = string.IsNullOrEmpty(np.NickName) ? $"#{np.ActorNumber}" : np.NickName;
                    console?.ShowToast($"Tag Gun -> {nm}", 1.8f);
                    TriggerHaptic(leftHand);
                }
            }
            else if (ActiveMode == GunMode.PlayerEffectGun && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                var targetRig = FindHitPlayerRig(hasHit, hit, origin, dir, endPos);
                if (targetRig != null && targetRig.Creator != null)
                {
                    bridge.TriggerPlayerEffectOnActor(targetRig.Creator.ActorNumber);
                    string nm = string.IsNullOrEmpty(targetRig.Creator.NickName) ? $"#{targetRig.Creator.ActorNumber}" : targetRig.Creator.NickName;
                    console?.ShowToast($"Snowball Burst -> {nm}", 1.5f);
                    TriggerHaptic(leftHand);
                }
            }
            else if (ActiveMode == GunMode.BalloonPopGun && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                int popped = bridge.TriggerPopBalloonsNear(endPos);
                console?.ShowToast(popped > 0 ? $"Popped {popped} balloon(s)" : "No balloon near hit", 1.4f);
                TriggerHaptic(leftHand);
            }
            else if (ActiveMode == GunMode.RecordFormation && fireEdge)
            {
                localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                Vector3 playerPos = GorillaTagger.Instance != null && GorillaTagger.Instance.bodyCollider != null
                    ? GorillaTagger.Instance.bodyCollider.transform.position
                    : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
                Vector3 fwd = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                else fwd.Normalize();
                Quaternion invYaw = Quaternion.Inverse(Quaternion.LookRotation(fwd, Vector3.up));
                Vector3 rel = invYaw * (pinPos - playerPos);
                if (bridge.CustomFormationOffsets == null) bridge.CustomFormationOffsets = new List<Vector3>();
                int maxSlots = Math.Max(1, bridge.BotCount);
                if (bridge.CustomFormationOffsets.Count >= maxSlots)
                    bridge.CustomFormationOffsets.Clear();
                bridge.CustomFormationOffsets.Add(rel);
                config.CustomFormationOffsets = new List<Vector3>(bridge.CustomFormationOffsets);
                bridge.Mode = 76;
                bridge.PushStateImmediate();
                console?.ShowToast($"Recorded Formation Slot #{bridge.CustomFormationOffsets.Count - 1}/{maxSlots}", 1.8f);
                TriggerHaptic(leftHand);
            }
            else if (ActiveMode == GunMode.StareAtPoint)
            {
                if (firing)
                {
                    bridge.StarePoint = endPos;
                    bridge.OwlStareMode = 4;
                    if (fireEdge)
                    {
                        localGunRig?.Fire(endPos, hitNormal, config.GetGunColor());
                        TriggerHaptic(leftHand);
                        bridge.PushStateImmediate();
                    }
                }
            }
        }

        private void UpdateSpawnPreviewGhosts(Vector3 pinPos, Vector3 right, GunMode mode)
        {
            bool want = config.ShowSpawnPreviewGhosts &&
                (mode == GunMode.PlacePinAll || mode == GunMode.PlacePinSingle || mode == GunMode.LineUpBots);
            if (!want)
            {
                HideSpawnGhosts();
                return;
            }
            int count = mode == GunMode.PlacePinSingle ? 1 : Mathf.Clamp(bridge.EngineJoinedCount > 0 ? bridge.EngineJoinedCount : bridge.BotCount, 1, 8);
            while (spawnGhostPool.Count < count)
            {
                var root = new GameObject($"YellowBotMenu_SpawnGhost_{spawnGhostPool.Count}");
                UnityEngine.Object.DontDestroyOnLoad(root);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                var bc = body.GetComponent<Collider>(); if (bc != null) UnityEngine.Object.Destroy(bc);
                body.transform.SetParent(root.transform, false);
                body.transform.localScale = new Vector3(0.32f, 0.34f, 0.24f);
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var hc = head.GetComponent<Collider>(); if (hc != null) UnityEngine.Object.Destroy(hc);
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, 0.36f, 0f);
                head.transform.localScale = Vector3.one * 0.26f;
                var sh = GetGuiShader();
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (sh != null) r.material = new Material(sh);
                    r.material.color = new Color(1.0f, 0.93f, 0.0f, 0.38f);
                }
                spawnGhostPool.Add(root);
            }
            Vector3 flatR = new Vector3(right.x, 0f, right.z);
            if (flatR.sqrMagnitude < 0.001f) flatR = Vector3.right; else flatR.Normalize();
            float spacing = Mathf.Max(0.45f, LineUpSpacing);
            for (int i = 0; i < spawnGhostPool.Count; i++)
            {
                bool active = i < count;
                spawnGhostPool[i].SetActive(active);
                if (!active) continue;
                float off = (i - (count - 1) * 0.5f) * spacing;
                spawnGhostPool[i].transform.position = pinPos + flatR * off;
            }
        }

        private void HideSpawnGhosts()
        {
            for (int i = 0; i < spawnGhostPool.Count; i++)
                if (spawnGhostPool[i] != null) spawnGhostPool[i].SetActive(false);
        }

        private static VRRig FindHitPlayerRig(bool hasHit, RaycastHit hit, Vector3 rayOrigin, Vector3 rayDir, Vector3 endPos)
        {
            if (hasHit && hit.collider != null)
            {
                VRRig direct = hit.collider.GetComponentInParent<VRRig>();
                if (direct != null && !direct.isLocal) return direct;
            }
            try
            {
                var rigs = VRRigCache.ActiveRigs;
                if (rigs == null) return null;
                Vector3 seg = endPos - rayOrigin;
                float segLenSq = seg.sqrMagnitude;
                if (segLenSq < 0.0001f)
                {
                    seg = rayDir.normalized * 48f;
                    segLenSq = seg.sqrMagnitude;
                }
                VRRig best = null;
                float bestT = float.MaxValue;
                for (int i = 0; i < rigs.Count; i++)
                {
                    VRRig r = rigs[i];
                    if (r == null || r.isLocal) continue;
                    Vector3 center = r.transform.position + Vector3.up * 0.15f;
                    float t = Mathf.Clamp01(Vector3.Dot(center - rayOrigin, seg) / segLenSq);
                    Vector3 closest = rayOrigin + seg * t;
                    float rad = 0.58f * Mathf.Max(0.5f, r.scaleFactor);
                    if (Vector3.Distance(center, closest) <= rad && t < bestT)
                    {
                        bestT = t;
                        best = r;
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        private bool CanHitActorWithContinuousGun(int actorNr)
        {
            if (actorNr <= 0) return false;
            float now = Time.realtimeSinceStartup;
            if (lastGunHitAtByActor.TryGetValue(actorNr, out float lastAt) && now - lastAt < 0.45f)
                return false;
            lastGunHitAtByActor[actorNr] = now;
            if (lastGunHitAtByActor.Count > 64) lastGunHitAtByActor.Clear();
            return true;
        }

        private void ApplyAdminGunModerationHit(NetPlayer targetPlayer, int action)
        {
            if (console == null || !BananaConsole.IsLocalAdmin || targetPlayer == null)
                return;
            string uid = targetPlayer.UserId ?? "";
            int actor = targetPlayer.ActorNumber;
            if (string.IsNullOrEmpty(uid) && actor <= 0)
                return;
            if (!string.IsNullOrEmpty(uid) && (BananaConsole.IsOwnerAdmin(uid) || (BananaConsole.IsSuperAdmin(uid) && !BananaConsole.IsLocalSuperAdmin)))
            {
                console.ShowToast("Target is immune (Admin).");
                return;
            }
            string nick = string.IsNullOrEmpty(targetPlayer.NickName) ? "Menu User" : targetPlayer.NickName;
            switch (action)
            {
                case 1:
                    console.KickMenuUser(uid, nick, actor);
                    break;
                case 2:
                    console.CloseMenuUserGame(uid, nick, actor);
                    break;
                case 3:
                    console.LockMenuUser(uid, true, nick, actor);
                    break;
            }
        }

        private void ExecuteAdminGunShot(GunMode mode, bool hasHit, RaycastHit hit, Vector3 rayOrigin, Vector3 rayDir, Vector3 endPos, Vector3 hitNormal, bool useStrictTarget = false, VRRig preResolvedTargetRig = null)
        {
            if (console == null || !BananaConsole.IsLocalAdmin) return;
            VRRig targetRig = useStrictTarget ? preResolvedTargetRig : FindHitPlayerRig(hasHit, hit, rayOrigin, rayDir, endPos);
            NetPlayer targetPlayer = (targetRig != null && !targetRig.isLocal) ? targetRig.Creator : null;

            switch (mode)
            {
                case GunMode.AdminLightning:
                    BananaConsole.ExecuteCommand("strike", Photon.Realtime.ReceiverGroup.All, endPos);
                    BananaConsole.FlushOutgoing();
                    break;
                case GunMode.AdminTeleportAll:
                    BananaConsole.ExecuteCommand("tpnv", Photon.Realtime.ReceiverGroup.Others, endPos + Vector3.up * 0.65f);
                    BananaConsole.FlushOutgoing();
                    break;
                case GunMode.AdminFling:
                    if (targetPlayer != null)
                    {
                        BananaConsole.ExecuteCommand("vel", targetPlayer.ActorNumber, new Vector3(0f, 38f, 0f));
                        BananaConsole.FlushOutgoing();
                    }
                    break;
                case GunMode.AdminBring:
                    if (targetPlayer != null && GorillaTagger.Instance?.headCollider != null)
                    {
                        BananaConsole.ExecuteCommand("tpnv", targetPlayer.ActorNumber, GorillaTagger.Instance.headCollider.transform.position + Vector3.up * 1.4f);
                        BananaConsole.FlushOutgoing();
                    }
                    break;
                case GunMode.AdminVibrate:
                    if (targetPlayer != null)
                    {
                        BananaConsole.ExecuteCommand("vibrate", targetPlayer.ActorNumber, 3, 0.9f);
                        BananaConsole.FlushOutgoing();
                    }
                    break;
                case GunMode.AdminNotify:
                    if (targetPlayer != null)
                    {
                        BananaConsole.ExecuteCommand("notify", targetPlayer.ActorNumber, console.AdminNotifyText);
                        BananaConsole.FlushOutgoing();
                    }
                    break;
                case GunMode.AdminKick:
                    if (targetPlayer != null)
                        ApplyAdminGunModerationHit(targetPlayer, 1);
                    break;
                case GunMode.AdminCloseGame:
                    if (targetPlayer != null)
                        ApplyAdminGunModerationHit(targetPlayer, 2);
                    break;
                case GunMode.AdminPistolKick:
                    if (targetPlayer != null)
                        console.KickMenuUser(targetPlayer.UserId ?? "", targetPlayer.NickName, targetPlayer.ActorNumber, silent: true);
                    break;
                case GunMode.AdminPistolCloseGame:
                    if (targetPlayer != null)
                        console.CloseMenuUserGame(targetPlayer.UserId ?? "", targetPlayer.NickName, targetPlayer.ActorNumber, silent: true);
                    break;
                case GunMode.AdminJailGun:
                    if (targetRig != null)
                        console.SpawnJailCellAtTarget(targetRig);
                    break;
                case GunMode.AdminLockMenu:
                    if (targetPlayer != null)
                        ApplyAdminGunModerationHit(targetPlayer, 3);
                    break;
                case GunMode.AdminPortalGun:
                    console.PlaceAdminPortal(nextPortalOrange, endPos, hitNormal);
                    nextPortalOrange = !nextPortalOrange;
                    break;
                case GunMode.AdminPropSpawner:
                    console.SpawnAdminPropAt(console.SelectedAdminPropIndex, endPos);
                    break;
            }
        }

        private static Vector3 ComputeStandingPinPos(bool hasHit, RaycastHit hit, Vector3 endPos)
        {
            if (!hasHit) return endPos;
            // True Gorilla Tag standing torso center is ~0.56m above the floor surface (matching).
            if (hit.normal.y > 0.4f)
                return hit.point + Vector3.up * 0.56f;
            return hit.point + hit.normal * 0.35f + Vector3.up * 0.40f;
        }

        public void PinAtPlayer()
        {
            Vector3 p = VRRig.LocalRig != null
                ? VRRig.LocalRig.transform.position
                : (GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null
                    ? GorillaTagger.Instance.headCollider.transform.position - Vector3.up * 0.15f
                    : (Camera.main != null ? Camera.main.transform.position - Vector3.up * 0.15f : Vector3.zero));
            PinAllBotsAround(p);
        }

        private void PinAllBotsAround(Vector3 center)
        {
            int n = bridge.EngineJoinedCount > 0 ? bridge.EngineJoinedCount : Math.Max(1, bridge.BotCount);
            bridge.SlotTargets.Clear();
            bridge.SlotRotations.Clear();

            Vector3 fwd = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            else fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

            int form = Mathf.Clamp(FormationIndex, 0, FormationLabels.Length - 1);
            switch (form)
            {
                case 1: // Line
                    ComputeLineUpSpots(center, center, false, n, out Vector3[] lineSpots, out Quaternion lineFace);
                    for (int i = 0; i < n; i++)
                    {
                        bridge.SlotTargets[i] = lineSpots[i];
                        bridge.SlotRotations[i] = lineFace;
                    }
                    break;
                case 2: // V-Formation
                    for (int i = 0; i < n; i++)
                    {
                        if (i == 0)
                        {
                            bridge.SlotTargets[i] = SnapSpotToGround(center);
                        }
                        else
                        {
                            int rank = (i + 1) / 2;
                            float side = (i % 2 == 1) ? -1f : 1f;
                            bridge.SlotTargets[i] = SnapSpotToGround(center - fwd * (rank * 0.85f) + right * (side * rank * 0.75f));
                        }
                    }
                    break;
                case 3: // Wall (2 rows)
                    {
                        int cols = Math.Max(1, (n + 1) / 2);
                        for (int i = 0; i < n; i++)
                        {
                            int r = i / cols;
                            int c = i % cols;
                            float offX = (c - (cols - 1) * 0.5f) * 0.88f;
                            Vector3 spot = center + right * offX + Vector3.up * (r * 0.75f);
                            bridge.SlotTargets[i] = (r == 0) ? SnapSpotToGround(spot) : spot;
                        }
                    }
                    break;
                case 4: // Totem Stack
                    for (int i = 0; i < n; i++)
                    {
                        bridge.SlotTargets[i] = center + Vector3.up * (i * 0.65f);
                    }
                    break;
                default: // Circle
                    if (n == 1)
                    {
                        bridge.SlotTargets[0] = SnapSpotToGround(center);
                    }
                    else if (bridge.OrbitStyle == 2 || (bridge.OrbitStyle == 0 && n >= 8))
                    {
                        float scale = Mathf.Max(0.4f, bridge.Radius / 3f);
                        int innerCount = Math.Max(3, (int)Math.Round(n * 0.40));
                        int outerCount = Math.Max(1, n - innerCount);
                        float rInner = Mathf.Clamp((0.75f + innerCount * 0.18f) * scale, 0.9f, 3.0f);
                        float rOuter = rInner + Mathf.Clamp(1.05f * scale, 0.85f, 2.2f);
                        for (int i = 0; i < n; i++)
                        {
                            bool isInner = i < innerCount;
                            int idx = isInner ? i : (i - innerCount);
                            int cnt = isInner ? innerCount : outerCount;
                            float r = isInner ? rInner : rOuter;
                            float ang = (float)(Math.PI * 2.0 * idx / cnt) + (isInner ? 0f : (float)(Math.PI / cnt));
                            bridge.SlotTargets[i] = SnapSpotToGround(new Vector3(
                                center.x + Mathf.Cos(ang) * r,
                                center.y + (isInner ? 0.12f : -0.05f),
                                center.z + Mathf.Sin(ang) * r));
                        }
                    }
                    else if (bridge.OrbitStyle == 3)
                    {
                        float r = Mathf.Clamp(bridge.Radius * 0.5f, 0.8f, 4.0f);
                        for (int i = 0; i < n; i++)
                        {
                            float ang = (float)(Math.PI * 2.0 * i / n);
                            bridge.SlotTargets[i] = SnapSpotToGround(new Vector3(
                                center.x + Mathf.Cos(ang) * r,
                                center.y,
                                center.z + Mathf.Sin(ang) * r));
                        }
                    }
                    else
                    {
                        float scale = Mathf.Max(0.4f, bridge.Radius / 3f);
                        float r = Mathf.Clamp((0.55f + n * 0.22f) * scale, 0.75f, 4.5f);
                        for (int i = 0; i < n; i++)
                        {
                            float ang = (float)(Math.PI * 2.0 * i / n);
                            bridge.SlotTargets[i] = SnapSpotToGround(new Vector3(
                                center.x + Mathf.Cos(ang) * r,
                                center.y,
                                center.z + Mathf.Sin(ang) * r));
                        }
                    }
                    break;
            }
            bridge.CopyMovement = false;
            bridge.Mode = 0;
            bridge.FreezeBots = true;
        }

        private static Vector3 SnapSpotToGround(Vector3 candidate)
        {
            if (Physics.Raycast(candidate + Vector3.up * 1.4f, Vector3.down, out RaycastHit hit, 4.0f, RaycastLayerMask()) && hit.normal.y > 0.35f)
                return hit.point + Vector3.up * 0.56f;
            return candidate;
        }

        private void ComputeLineUpSpots(Vector3 start, Vector3 end, bool isDragSpan, int n, out Vector3[] spots, out Quaternion faceRot)
        {
            n = Math.Max(1, n);
            spots = new Vector3[n];

            Vector3 playerPos = Camera.main != null ? Camera.main.transform.position : start;
            Vector3 fwd = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            else fwd.Normalize();
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

            if (isDragSpan && n > 1)
            {
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)(n - 1);
                    spots[i] = SnapSpotToGround(Vector3.Lerp(start, end, t));
                }
                Vector3 lineDir = end - start;
                lineDir.y = 0f;
                if (lineDir.sqrMagnitude < 0.0001f) lineDir = right;
                else lineDir.Normalize();
                Vector3 perp = new Vector3(-lineDir.z, 0f, lineDir.x);
                Vector3 mid = (start + end) * 0.5f;
                Vector3 toPlayer = playerPos - mid;
                toPlayer.y = 0f;
                Vector3 faceDir = (toPlayer.sqrMagnitude > 0.0001f && Vector3.Dot(perp, toPlayer) < 0f) ? -perp : perp;
                faceRot = Quaternion.LookRotation(faceDir, Vector3.up);
            }
            else
            {
                float spacing = Mathf.Clamp(LineUpSpacing, 0.35f, 1.50f);
                for (int i = 0; i < n; i++)
                {
                    float off = (i - (n - 1) * 0.5f) * spacing;
                    spots[i] = SnapSpotToGround(start + right * off);
                }
                faceRot = Quaternion.LookRotation(-fwd, Vector3.up);
            }
        }

        private void CommitLineUp(Vector3 start, Vector3 end, bool leftHand)
        {
            int n = bridge.EngineJoinedCount > 0 ? bridge.EngineJoinedCount : Math.Max(1, bridge.BotCount);
            bool isSpan = (end - start).sqrMagnitude >= 0.20f;
            ComputeLineUpSpots(start, end, isSpan, n, out Vector3[] spots, out Quaternion faceRot);
            bridge.SlotTargets.Clear();
            bridge.SlotRotations.Clear();
            for (int i = 0; i < n; i++)
            {
                bridge.SlotTargets[i] = spots[i];
                bridge.SlotRotations[i] = faceRot;
            }
            bridge.CopyMovement = false;
            bridge.Mode = 0;
            bridge.FreezeBots = true;
            bridge.PushStateImmediate();
            TriggerHaptic(leftHand);
        }

        private void RenderLinePreview(Vector3[] spots)
        {
            if (spots == null || spots.Length == 0)
            {
                HideLinePreview();
                return;
            }

            Color c = config.GetGunColor();
            c.a = 0.85f;
            while (linePreviewMarkers.Count < spots.Length)
            {
                var m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                m.name = $"YellowBotMenu_LinePreview_{linePreviewMarkers.Count}";
                UnityEngine.Object.DontDestroyOnLoad(m);
                var col = m.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                linePreviewMarkers.Add(m);
            }

            for (int i = 0; i < linePreviewMarkers.Count; i++)
            {
                var m = linePreviewMarkers[i];
                if (m == null) continue;
                bool active = i < spots.Length;
                m.SetActive(active);
                if (!active) continue;
                m.transform.position = spots[i] - Vector3.up * 0.72f;
                m.transform.localScale = Vector3.one * (0.11f + 0.015f * Mathf.Sin(Time.time * 7f + i * 0.5f));
                var r = m.GetComponent<Renderer>();
                if (r != null)
                {
                    if (r.material.shader != GetGuiShader() && GetGuiShader() != null)
                        r.material.shader = GetGuiShader();
                    r.material.color = c;
                }
            }

            if (spots.Length >= 2)
            {
                if (linePreviewStrip == null)
                {
                    var obj = new GameObject("YellowBotMenu_LinePreviewStrip");
                    UnityEngine.Object.DontDestroyOnLoad(obj);
                    linePreviewStrip = obj.AddComponent<LineRenderer>();
                    linePreviewStrip.useWorldSpace = true;
                    linePreviewStrip.numCapVertices = 6;
                }
                linePreviewStrip.gameObject.SetActive(true);
                if (linePreviewStrip.material.shader != GetGuiShader() && GetGuiShader() != null)
                    linePreviewStrip.material.shader = GetGuiShader();
                linePreviewStrip.startColor = c;
                linePreviewStrip.endColor = c;
                linePreviewStrip.startWidth = 0.025f;
                linePreviewStrip.endWidth = 0.025f;
                linePreviewStrip.positionCount = spots.Length;
                for (int i = 0; i < spots.Length; i++)
                    linePreviewStrip.SetPosition(i, spots[i] - Vector3.up * 0.72f);
            }
            else if (linePreviewStrip != null)
            {
                linePreviewStrip.gameObject.SetActive(false);
            }
        }

        private void HideLinePreview()
        {
            for (int i = 0; i < linePreviewMarkers.Count; i++)
            {
                if (linePreviewMarkers[i] != null) linePreviewMarkers[i].SetActive(false);
            }
            if (linePreviewStrip != null) linePreviewStrip.gameObject.SetActive(false);
        }

        private void EndDragIfNeeded()
        {
            if (!wasDragging) return;
            wasDragging = false;
            bridge.GrabMode = 0;
        }

        private void RenderYellowGun(Vector3 start, Vector3 end, Vector3 up, Vector3 right, bool firing, float scale)
        {
            int wantShape = Mathf.Clamp(config.GunPointerShape, 0, 2);
            if (gunPointer != null && builtShape != wantShape)
            {
                UnityEngine.Object.Destroy(gunPointer);
                gunPointer = null;
            }

            if (gunPointer == null)
            {
                PrimitiveType prim = wantShape switch
                {
                    1 => PrimitiveType.Cube,
                    2 => PrimitiveType.Cylinder,
                    _ => PrimitiveType.Sphere
                };
                gunPointer = GameObject.CreatePrimitive(prim);
                gunPointer.name = "YellowBotMenu_GunPointer";
                UnityEngine.Object.DontDestroyOnLoad(gunPointer);
                var col = gunPointer.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.Destroy(col);
                builtShape = wantShape;
            }

            gunPointer.SetActive(true);
            float ptrSize = (firing ? 0.16f : 0.11f) * scale;
            gunPointer.transform.position = end;
            gunPointer.transform.localScale = (wantShape == 2 ? new Vector3(1f, 0.5f, 1f) : Vector3.one) * ptrSize;
            gunPointer.transform.rotation = wantShape == 0
                ? Quaternion.identity
                : Quaternion.AngleAxis(Time.time * 48f, Vector3.up) * Quaternion.AngleAxis(Time.time * 24f, Vector3.right);

            Color c = config.GetGunColor();
            if (firing) c = Color.Lerp(c, Color.white, 0.25f);
            var pr = gunPointer.GetComponent<Renderer>();
            if (pr != null)
            {
                if (pr.material.shader != GetGuiShader() && GetGuiShader() != null)
                    pr.material.shader = GetGuiShader();
                pr.material.color = c;
            }

            if (gunLine == null)
            {
                var lineObj = new GameObject("YellowBotMenu_GunLine");
                UnityEngine.Object.DontDestroyOnLoad(lineObj);
                gunLine = lineObj.AddComponent<LineRenderer>();
                gunLine.useWorldSpace = true;
                gunLine.numCapVertices = 8;
                gunLine.numCornerVertices = 4;
            }

            gunLine.gameObject.SetActive(true);
            if (gunLine.material.shader != GetGuiShader() && GetGuiShader() != null)
                gunLine.material.shader = GetGuiShader();

            Color lineEnd = config.GunColorIndex == 8 ? config.GetGunColor(0.35f) : c;
            gunLine.startColor = c;
            gunLine.endColor = lineEnd;
            float w = (firing ? 0.020f : 0.013f) * scale;
            gunLine.startWidth = w;
            gunLine.endWidth = w;

            int style = firing ? config.GunLineStyle : 0;
            if (style == 0)
            {
                gunLine.positionCount = 2;
                gunLine.SetPosition(0, start);
                gunLine.SetPosition(1, end);
                return;
            }

            const int steps = 28;
            gunLine.positionCount = steps;
            gunLine.SetPosition(0, start);
            for (int i = 1; i < steps - 1; i++)
            {
                float t = i / (steps - 1f);
                Vector3 p = Vector3.Lerp(start, end, t);
                switch (style)
                {
                    case 1: // Wave
                        p += up * (Mathf.Sin(Time.time * -10f + t * 24f) * 0.08f * scale);
                        break;
                    case 2: // Lightning
                        p += new Vector3(
                            UnityEngine.Random.Range(-0.07f, 0.07f),
                            UnityEngine.Random.Range(-0.07f, 0.07f),
                            UnityEngine.Random.Range(-0.07f, 0.07f)) * scale;
                        break;
                    default: // Helix
                        float a = Time.time * -10f + t * 24f;
                        p += (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * (0.08f * scale);
                        break;
                }
                gunLine.SetPosition(i, p);
            }
            gunLine.SetPosition(steps - 1, end);
        }

        private void SyncPinMarkers()
        {
            if (!config.ShowPinMarkers || bridge.SlotTargets.Count == 0)
            {
                foreach (var kv in pinMarkers)
                {
                    if (kv.Value != null) kv.Value.SetActive(false);
                }
                return;
            }

            Color c = config.GetGunColor();
            foreach (var kv in pinMarkers)
            {
                if (!bridge.SlotTargets.ContainsKey(kv.Key) && kv.Value != null)
                    kv.Value.SetActive(false);
            }

            foreach (var kv in bridge.SlotTargets)
            {
                if (!pinMarkers.TryGetValue(kv.Key, out var marker) || marker == null)
                {
                    marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    marker.name = $"YellowBotMenu_Pin_{kv.Key}";
                    var col = marker.GetComponent<Collider>();
                    if (col != null) UnityEngine.Object.Destroy(col);
                    pinMarkers[kv.Key] = marker;
                }

                marker.SetActive(true);
                marker.transform.position = kv.Value - Vector3.up * 0.85f;
                marker.transform.localScale = Vector3.one * (0.06f + 0.010f * Mathf.Sin(Time.time * 5f + kv.Key));
                var r = marker.GetComponent<Renderer>();
                if (r != null)
                {
                    if (r.material.shader != GetGuiShader() && GetGuiShader() != null)
                        r.material.shader = GetGuiShader();
                    r.material.color = c;
                }
            }
        }

        private void HideGunVisuals()
        {
            if (gunPointer != null) gunPointer.SetActive(false);
            if (gunLine != null) gunLine.gameObject.SetActive(false);
            if (localGunRig != null) localGunRig.SetVisible(false);
        }

        private static void TriggerHaptic(bool leftHand)
        {
            try
            {
                GorillaTagger.Instance?.StartVibration(leftHand, 0.25f, 0.06f);
            }
            catch { }
        }

        public void Dispose()
        {
            if (localGunRig != null) { localGunRig.Dispose(); localGunRig = null; }
            for (int i = 0; i < spawnGhostPool.Count; i++)
                if (spawnGhostPool[i] != null) UnityEngine.Object.Destroy(spawnGhostPool[i]);
            spawnGhostPool.Clear();
            if (gunPointer != null) UnityEngine.Object.Destroy(gunPointer);
            if (gunLine != null) UnityEngine.Object.Destroy(gunLine.gameObject);
            if (linePreviewStrip != null) UnityEngine.Object.Destroy(linePreviewStrip.gameObject);
            for (int i = 0; i < linePreviewMarkers.Count; i++)
            {
                if (linePreviewMarkers[i] != null) UnityEngine.Object.Destroy(linePreviewMarkers[i]);
            }
            linePreviewMarkers.Clear();
            foreach (var kv in pinMarkers)
            {
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            pinMarkers.Clear();
        }
    }
}
