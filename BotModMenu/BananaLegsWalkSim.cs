using System;
using System.Collections.Generic;
using System.Reflection;
using ExitGames.Client.Photon;
using GorillaLocomotion;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
using Valve.VR;

namespace YellowBotMenu
{
    public static class BananaLegsWalkSim
    {
        public static class WalkSimAnimState
        {
            public const int Off = 0;
            public const int Idle = 1;
            public const int Walk = 2;
            public const int Sprint = 3;
            public const int Crouch = 4;
            public const int CrouchWalk = 5;
            public const int Slide = 6;
            public const int JumpUp = 7;
            public const int JumpFall = 8;
            public const int Land = 9;
            public const int Fly = 10;
            public const int Sit = 11;
            public const int LieDown = 12;
            public const int Flip = 13;
            public const int Spider = 14;
            public const int Snake = 15;
            public const int Dog = 16;
            public const int Bird = 17;
        }

        public static class WalkSimGesture
        {
            public const int None = 0;
            public const int Wave = 1;
            public const int Point = 2;
            public const int Salute = 3;
            public const int Clap = 4;
            public const int HandsUp = 5;
        }

        public static class WalkSimHeadGesture
        {
            public const int None = 0;
            public const int NodYes = 1;
            public const int ShakeNo = 2;
        }

        private const string LegsPropertyName = "LegsNotArms";
        private const string LegsPropertyVersion = "2.0.0";
        private const float ShoulderOffset = -0.3f;
        private const float ForearmLength = 0.3816895f;

        public static readonly string[] SpeedLabels =
        {
            "Chill (0.75x)",
            "Normal (1.0x)",
            "Fast (1.4x)",
            "Turbo (2.0x)"
        };
        private static readonly float[] SpeedMultipliers = { 0.75f, 1.0f, 1.4f, 2.0f };

        public static int SpeedPresetIndex = 1;
        public static bool FootstepSfxEnabled = true;
        public static bool SpiderWallClimbEnabled = false;
        public static bool SpiderSkitterSfxEnabled = true;
        public static int SpiderSkitterSeq { get; private set; }
        public static bool SpiderSkitterIsLeft { get; private set; }
        public static bool SpiderSkitterIsFront { get; private set; }
        public static bool IsSpiderPouncing => spiderPounceState != 0;
        public static float LegHeadPosX = 0.00f;
        public static float LegHeadPosY = -0.18f;
        public static float LegHeadPosZ = 0.02f;
        public static float LegHeadRotX = 165f;
        public static float LegHeadRotY = 95f;
        public static float LegHeadRotZ = -5f;
        public static float LegTorsoGap = 0.34f;
        public static float LegKneeBend = 0.00f;
        public static float MainRigSyncBufferMs = 0f;
        internal static int ActiveLegBotActorNr;
        internal static BotBridgeClient ActiveBridge;
        internal static BananaConsole ActiveConsole;

        // 2-Bot Puppet Avatar Ride state (real monkey parked visibly on ground & muted, RShift+> switches back)
        private static bool puppetRideWasActive;
        private static bool hasPuppetParkedPose;
        private static Vector3 puppetParkedPos;
        private static Quaternion puppetParkedRot = Quaternion.identity;
        private static int puppetReturnMode = 120;
        private static bool puppetAutoEnabledWalkSim;
        private static bool mutedLocalRecForPuppet;
        private static bool savedLocalRecTransmitForPuppet = true;
        private static int lastPuppetToggleFrame = -1;

        public static bool HasLivePuppetPose { get; private set; }
        public static Vector3 LivePuppetBodyPos { get; private set; }
        public static Quaternion LivePuppetBodyRot { get; private set; } = Quaternion.identity;
        public static Quaternion LivePuppetHeadLocalRot { get; private set; } = Quaternion.identity;
        public static Vector3 LivePuppetLHandLocalPos { get; private set; } = new Vector3(-0.22f, -0.35f, 0.25f);
        public static Quaternion LivePuppetLHandLocalRot { get; private set; } = Quaternion.identity;
        public static Vector3 LivePuppetRHandLocalPos { get; private set; } = new Vector3(0.22f, -0.35f, 0.25f);
        public static Quaternion LivePuppetRHandLocalRot { get; private set; } = Quaternion.identity;
        public static int LivePuppetHandPos { get; private set; }

        private static GameObject hiddenPuppetHeadMesh;
        private static readonly List<KeyValuePair<GameObject, int>> hiddenPuppetHeadLayers = new List<KeyValuePair<GameObject, int>>();

        public static bool IsPuppetRideActive => ActiveBridge != null && ActiveBridge.Mode == 124 && ActiveBridge.NemesisPuppetRide;
        internal static bool ShouldParkLocalRigForPuppet => IsPuppetRideActive && PhotonNetwork.InRoom && hasPuppetParkedPose && puppetParkedPos.sqrMagnitude > 1.0f;

        public static Vector3 GetPuppetPilotPosition()
        {
            if (HasLivePuppetPose)
                return LivePuppetBodyPos;
            var p = GTPlayer.Instance;
            if (p != null && p.headCollider != null)
                return p.headCollider.transform.position - Vector3.up * (0.14f * Mathf.Max(0.25f, p.scale));
            if (p != null && p.bodyCollider != null)
                return p.bodyCollider.transform.position;
            return VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : Vector3.zero;
        }

        private static bool TryReadLiveVrHand(VRRig rig, bool isLeft, float rigScale, out Vector3 worldPos, out Quaternion worldRot)
        {
            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            try
            {
                VRMap map = rig != null ? (isLeft ? rig.leftHand : rig.rightHand) : null;
                GTPlayer player = GTPlayer.Instance;
                GorillaTagger gt = GorillaTagger.Instance;
                Quaternion mapRotOff = map != null ? Quaternion.Euler(map.trackingRotationOffset) : Quaternion.identity;
                Vector3 mapPosOff = map != null ? map.trackingPositionOffset : Vector3.zero;

                // Path A: Controller Tracking (primary when controller is active)
                bool hasHs = player != null;
                GTPlayer.HandState hs = hasHs ? (isLeft ? player.LeftHand : player.RightHand) : default;
                bool ctrlValid = player != null && (isLeft ? player.controllerState.LeftValid : player.controllerState.RightValid);
                bool pollerDevValid = false;
                try
                {
                    var poller = ControllerInputPoller.instance;
                    if (poller != null)
                        pollerDevValid = (isLeft ? poller.leftControllerDevice : poller.rightControllerDevice).isValid;
                }
                catch { }
                if ((ctrlValid || pollerDevValid) && hasHs && hs.controllerTransform != null)
                {
                    Quaternion hRotOff = Quaternion.Dot(hs.handRotOffset, hs.handRotOffset) > 0.01f
                        ? hs.handRotOffset
                        : Quaternion.identity;
                    Vector3 basePos = hs.controllerTransform.position + hs.controllerTransform.rotation * (hs.handOffset * rigScale);
                    Quaternion baseRot = Quaternion.Normalize(hs.controllerTransform.rotation * hRotOff);
                    worldRot = Quaternion.Normalize(baseRot * mapRotOff);
                    worldPos = basePos + worldRot * (mapPosOff * rigScale);
                    return true;
                }

                // Path B: Hand Tracking / Override / Hand Follower Transform (automatic when hand tracking is active)
                Transform srcTf = (map != null && map.overrideTarget != null)
                    ? map.overrideTarget
                    : ((gt != null ? (isLeft ? gt.leftHandTransform : gt.rightHandTransform) : null) ?? (hasHs ? hs.handFollower : null));
                if (srcTf != null)
                {
                    worldRot = Quaternion.Normalize(srcTf.rotation * mapRotOff);
                    worldPos = srcTf.position + worldRot * (mapPosOff * rigScale);
                    return true;
                }

                // Path C: Direct XRNode InputDevice fallback
                UnityEngine.XR.InputDevice dev = InputDevices.GetDeviceAtXRNode(isLeft ? XRNode.LeftHand : XRNode.RightHand);
                if (dev.isValid &&
                    dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 devPos) &&
                    dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion devRot) &&
                    rig != null && rig.playerOffsetTransform != null)
                {
                    Transform offTf = rig.playerOffsetTransform;
                    Quaternion parentRot = offTf.parent != null ? offTf.parent.rotation : Quaternion.identity;
                    worldRot = Quaternion.Normalize(parentRot * devRot * mapRotOff);
                    worldPos = devPos + worldRot * (mapPosOff * rigScale) + offTf.position;
                    Quaternion yawRot = Quaternion.AngleAxis(offTf.localEulerAngles.y, offTf.up);
                    worldPos = offTf.position + yawRot * (worldPos - offTf.position);
                    worldRot = Quaternion.Normalize(yawRot * worldRot);
                    return true;
                }

                // Path D: Pre-parked VRMap rigTarget fallback (skip when local rig is parked on the ground!)
                if (!ShouldParkLocalRigForPuppet && map != null && map.rigTarget != null)
                {
                    map.rigTarget.GetPositionAndRotation(out worldPos, out worldRot);
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static void CaptureLivePuppetPoseFromRig(VRRig rig)
        {
            if (rig == null) return;
            try
            {
                float rigScale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;

                // Head-independent torso rotation: turning your head lets you look left/right
                // and see your own shoulders while the torso only follows waist/hip yaw or right-stick turns.
                Quaternion liveBodyRot;
                if (QuestFullBodyTracker.IsTrackingActive && QuestFullBodyTracker.TryComputeHorizontalYawDeg(QuestFullBodyTracker.WorldHipRot, out float hipYaw))
                {
                    liveBodyRot = Quaternion.Euler(0f, hipYaw, 0f);
                }
                else if (GTPlayer.Instance != null && GTPlayer.Instance.turnParent != null &&
                         QuestFullBodyTracker.TryComputeHorizontalYawDeg(GTPlayer.Instance.turnParent.transform.rotation, out float turnYaw))
                {
                    liveBodyRot = Quaternion.Euler(0f, turnYaw, 0f);
                }
                else
                {
                    liveBodyRot = Quaternion.Normalize(rig.transform.rotation);
                }

                // Exact VR eye-inside-top-bot head placement matching Gorilla Tag's VRRig headBodyOffset
                Transform headSrc = null;
                try { if (Camera.main != null) headSrc = Camera.main.transform; } catch { }
                if (headSrc == null && GTPlayer.Instance != null && GTPlayer.Instance.headCollider != null)
                    headSrc = GTPlayer.Instance.headCollider.transform;
                if (headSrc == null && rig.head != null)
                    headSrc = rig.head.rigTarget;

                Vector3 liveBodyPos = rig.transform.position;
                Quaternion headWorldRot = (rig.head != null && rig.head.rigTarget != null)
                    ? rig.head.rigTarget.rotation
                    : liveBodyRot;
                if (headSrc != null)
                {
                    headSrc.GetPositionAndRotation(out Vector3 headWorldPos, out headWorldRot);
                    Vector3 headTrackOff = rig.head != null ? rig.head.trackingPositionOffset : Vector3.zero;
                    // Use yaw-only liveBodyRot so looking straight up/down never bobs LivePuppetBodyPos.y into VRChat floor hold
                    liveBodyPos = headWorldPos + liveBodyRot * ((headTrackOff + rig.headBodyOffset) * rigScale);
                }

                Quaternion invBody = Quaternion.Inverse(liveBodyRot);

                LivePuppetBodyPos = liveBodyPos;
                LivePuppetBodyRot = liveBodyRot;
                Quaternion rawHeadLoc = invBody * headWorldRot;
                LivePuppetHeadLocalRot = Quaternion.Dot(rawHeadLoc, rawHeadLoc) > 0.0001f ? Quaternion.Normalize(rawHeadLoc) : Quaternion.identity;

                if (TryReadLiveVrHand(rig, isLeft: true, rigScale, out Vector3 lWorldPos, out Quaternion lWorldRot))
                {
                    LivePuppetLHandLocalPos = (invBody * (lWorldPos - liveBodyPos)) / rigScale;
                    Quaternion ql = invBody * lWorldRot;
                    LivePuppetLHandLocalRot = Quaternion.Dot(ql, ql) > 0.0001f ? Quaternion.Normalize(ql) : Quaternion.identity;
                }
                if (TryReadLiveVrHand(rig, isLeft: false, rigScale, out Vector3 rWorldPos, out Quaternion rWorldRot))
                {
                    LivePuppetRHandLocalPos = (invBody * (rWorldPos - liveBodyPos)) / rigScale;
                    Quaternion qr = invBody * rWorldRot;
                    LivePuppetRHandLocalRot = Quaternion.Dot(qr, qr) > 0.0001f ? Quaternion.Normalize(qr) : Quaternion.identity;
                }
                LivePuppetHandPos = ComputeLivePuppetHandPos(rig);
                HasLivePuppetPose = true;
            }
            catch { }
        }

        private static int ComputeLivePuppetHandPos(VRRig rig)
        {
            float lThumb = 0f, lMiddle = 0f, lIndex = 0f;
            float rThumb = 0f, rMiddle = 0f, rIndex = 0f;
            try
            {
                if (rig != null)
                {
                    lThumb = Mathf.Max(lThumb, Mathf.Clamp01(rig.leftThumb.calcT));
                    lMiddle = Mathf.Max(lMiddle, Mathf.Clamp01(rig.leftMiddle.calcT));
                    lIndex = Mathf.Max(lIndex, Mathf.Clamp01(rig.leftIndex.calcT));
                    rThumb = Mathf.Max(rThumb, Mathf.Clamp01(rig.rightThumb.calcT));
                    rMiddle = Mathf.Max(rMiddle, Mathf.Clamp01(rig.rightMiddle.calcT));
                    rIndex = Mathf.Max(rIndex, Mathf.Clamp01(rig.rightIndex.calcT));
                }
            }
            catch { }
            try
            {
                var p = ControllerInputPoller.instance;
                if (p != null)
                {
                    lIndex = Mathf.Max(lIndex, Mathf.Clamp01(p.leftControllerIndexFloat));
                    lMiddle = Mathf.Max(lMiddle, Mathf.Clamp01(p.leftControllerGripFloat));
                    if (p.leftControllerPrimaryButton || p.leftControllerSecondaryButton ||
                        p.leftControllerPrimaryButtonTouch || p.leftControllerSecondaryButtonTouch)
                        lThumb = 1f;
                    rIndex = Mathf.Max(rIndex, Mathf.Clamp01(p.rightControllerIndexFloat));
                    rMiddle = Mathf.Max(rMiddle, Mathf.Clamp01(p.rightControllerGripFloat));
                    if (p.rightControllerPrimaryButton || p.rightControllerSecondaryButton ||
                        p.rightControllerPrimaryButtonTouch || p.rightControllerSecondaryButtonTouch)
                        rThumb = 1f;
                }
            }
            catch { }
            try
            {
                var lDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                if (lDev.isValid && lDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisTouch, out bool lt) && lt)
                    lThumb = 1f;
                var rDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if (rDev.isValid && rDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisTouch, out bool rt) && rt)
                    rThumb = 1f;
            }
            catch { }

            int li = Mathf.Clamp(Mathf.RoundToInt(lIndex * 9f), 0, 9);
            int lm = Mathf.Clamp(Mathf.RoundToInt(lMiddle * 9f), 0, 9);
            int ltD = Mathf.Clamp(Mathf.RoundToInt(lThumb * 9f), 0, 9);
            int ri = Mathf.Clamp(Mathf.RoundToInt(rIndex * 9f), 0, 9);
            int rm = Mathf.Clamp(Mathf.RoundToInt(rMiddle * 9f), 0, 9);
            int rtD = Mathf.Clamp(Mathf.RoundToInt(rThumb * 9f), 0, 9);
            return ltD * 100000 + lm * 10000 + li * 1000 + rtD * 100 + rm * 10 + ri;
        }

        private static void RestorePuppetFirstPersonHeadHide()
        {
            if (hiddenPuppetHeadLayers.Count > 0)
            {
                for (int i = 0; i < hiddenPuppetHeadLayers.Count; i++)
                {
                    var kv = hiddenPuppetHeadLayers[i];
                    if (kv.Key != null)
                    {
                        try { kv.Key.layer = kv.Value; } catch { }
                    }
                }
                hiddenPuppetHeadLayers.Clear();
            }
            hiddenPuppetHeadMesh = null;
        }

        private static void UpdatePuppetFirstPersonHeadHide()
        {
            bool shouldHideHead =
                (IsPuppetRideActive && XRSettings.isDeviceActive) ||
                (!XRSettings.isDeviceActive && walkSimFirstPerson && IsPuppetCameraContext);
            if (!shouldHideHead)
            {
                if (hiddenPuppetHeadMesh != null || hiddenPuppetHeadLayers.Count > 0)
                    RestorePuppetFirstPersonHeadHide();
                return;
            }
            try
            {
                VRRig topRig = ResolvePuppetTopBotRig();
                GameObject mesh = topRig != null ? topRig.headMesh : null;
                if (mesh == null)
                {
                    if (hiddenPuppetHeadMesh != null || hiddenPuppetHeadLayers.Count > 0)
                        RestorePuppetFirstPersonHeadHide();
                    return;
                }
                int fpHideLayer = -1;
                if (!XRSettings.isDeviceActive)
                    fpHideLayer = LayerMask.NameToLayer("MirrorOnly");
                if (fpHideLayer < 0 && VRRig.LocalRig != null && VRRig.LocalRig.headMesh != null)
                    fpHideLayer = VRRig.LocalRig.headMesh.layer;
                if (fpHideLayer < 0) return;

                if (hiddenPuppetHeadMesh != mesh)
                {
                    RestorePuppetFirstPersonHeadHide();
                    hiddenPuppetHeadMesh = mesh;
                    Transform[] all = mesh.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] == null) continue;
                        GameObject go = all[i].gameObject;
                        hiddenPuppetHeadLayers.Add(new KeyValuePair<GameObject, int>(go, go.layer));
                        go.layer = fpHideLayer;
                    }
                }
                else
                {
                    for (int i = 0; i < hiddenPuppetHeadLayers.Count; i++)
                    {
                        GameObject go = hiddenPuppetHeadLayers[i].Key;
                        if (go != null && go.layer != fpHideLayer)
                            go.layer = fpHideLayer;
                    }
                }
            }
            catch { }
        }

        public static void CapturePuppetParkedGroundPose()
        {
            var p = GTPlayer.Instance;
            var rig = VRRig.LocalRig;
            if (p == null || p.bodyCollider == null || rig == null)
                return;
            Vector3 bodyPos = p.bodyCollider.transform.position;
            if (bodyPos.sqrMagnitude < 1.0f)
                return;
            float scale = Mathf.Max(0.25f, p.scale);
            float groundY = bodyPos.y - 0.56f * scale;
            if (Physics.Raycast(bodyPos + Vector3.up * (0.6f * scale), Vector3.down, out RaycastHit hit, 4.0f * scale, p.locomotionEnabledLayers, QueryTriggerInteraction.Ignore))
                groundY = hit.point.y;
            Vector3 fwd = GetWalkSimForward(rig);
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            puppetParkedPos = new Vector3(bodyPos.x, groundY + 0.56f * scale, bodyPos.z);
            puppetParkedRot = Quaternion.Euler(0f, yaw, 0f);
            hasPuppetParkedPose = true;
        }

        private static void SetLocalRecorderMutedForPuppet(bool mute)
        {
            try
            {
                var rec = GorillaTagger.Instance != null ? GorillaTagger.Instance.myRecorder : null;
                if (rec == null) return;
                if (mute)
                {
                    if (!mutedLocalRecForPuppet)
                    {
                        savedLocalRecTransmitForPuppet = rec.TransmitEnabled;
                        mutedLocalRecForPuppet = true;
                    }
                    if (rec.TransmitEnabled)
                        rec.TransmitEnabled = false;
                }
                else if (mutedLocalRecForPuppet)
                {
                    mutedLocalRecForPuppet = false;
                    rec.TransmitEnabled = savedLocalRecTransmitForPuppet;
                }
            }
            catch { }
        }

        private static void ReturnPlayerToParkedPose()
        {
            if (!hasPuppetParkedPose) return;
            try
            {
                var p = GTPlayer.Instance;
                Rigidbody rb = p != null ? p.playerRigidBody : null;
                float scale = p != null ? Mathf.Max(0.25f, p.scale) : 1f;
                if (rb != null)
                {
                    Vector3 curBody = p.bodyCollider != null ? p.bodyCollider.transform.position : rb.transform.position;
                    Vector3 targetBody = puppetParkedPos + Vector3.up * (0.18f * scale);
                    rb.transform.position += (targetBody - curBody);
                    rb.linearVelocity = Vector3.zero;
                    hasLastWalkSimRbPos = false;
                }
            }
            catch { }
            hasPuppetParkedPose = false;
            HasLivePuppetPose = false;
            RestorePuppetFirstPersonHeadHide();
        }

        public static void TogglePuppetRideHotkey(BananaConsole console = null)
        {
            if (ActiveBridge == null) return;
            BananaConsole toastTarget = console ?? ActiveConsole;
            if (IsPuppetRideActive)
            {
                // Switch BACK to Main Account
                ActiveBridge.NemesisPuppetRide = false;
                puppetRideWasActive = false;
                SetLocalRecorderMutedForPuppet(false);
                ReturnPlayerToParkedPose();
                int restoreMode = puppetReturnMode == 124 ? 120 : puppetReturnMode;
                ActiveBridge.Mode = restoreMode;
                if (puppetAutoEnabledWalkSim && restoreMode != 120)
                {
                    SetBotLegsWalkSim(false);
                    puppetAutoEnabledWalkSim = false;
                }
                ActiveBridge.PushStateImmediate();
                toastTarget?.ShowToast("Main Account Active (Mic Restored) — RShift+> for Puppet", 2.2f);
            }
            else
            {
                // Switch INTO 2-Bot Puppet Avatar Ride
                puppetReturnMode = ActiveBridge.Mode == 124 ? 120 : ActiveBridge.Mode;
                CapturePuppetParkedGroundPose();
                SetLocalRecorderMutedForPuppet(true);
                if (XRSettings.isDeviceActive)
                {
                    if (BotLegsWalkSimEnabled)
                        SetBotLegsWalkSim(false);
                    puppetAutoEnabledWalkSim = false;
                    QuestFullBodyTracker.VrChatMoveEnabled = true;
                }
                else if (!BotLegsWalkSimEnabled)
                {
                    SetBotLegsWalkSim(true);
                    puppetAutoEnabledWalkSim = true;
                }
                else
                {
                    puppetAutoEnabledWalkSim = false;
                }
                if (puppetWalkSimEnabled)
                {
                    puppetWalkSimEnabled = false;
                    puppetWsInitialized = false;
                }
                puppetRideWasActive = true;
                ActiveBridge.TargetMode = 0;
                ActiveBridge.FormationControlMode = 0;
                ActiveBridge.Mode = 124;
                ActiveBridge.NemesisPuppetRide = true;
                if (walkSimFirstPerson)
                    SetFirstPersonView(false);
                ActiveBridge.PushStateImmediate();
                toastTarget?.ShowToast("2-Bot Puppet Active (Mic->Top, Emotes->Legs, Real Me Muted) — RShift+> for Main", 2.4f);
            }
        }

        private static readonly FieldInfo gorillaIkBodyInitField = AccessTools.Field(typeof(GorillaIK), "bodyInitialRot");
        private static readonly FieldInfo vrRigSerializerField = AccessTools.Field(typeof(VRRig), "rigSerializer");
        private static readonly FieldInfo vrRigNetViewField = AccessTools.Field(typeof(VRRig), "netView");
        private static readonly FieldInfo vrRigCurrentHoldParentField = typeof(VRRig).GetField("currentHoldParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly Quaternion LeftHandTrackingOffset = Quaternion.Euler(-90f, 180f, -20f);
        private static readonly Quaternion RightHandTrackingOffset = Quaternion.Euler(-90f, 180f, 20f);
        private static VRRig cachedLegBotRig;
        private static int cachedLegBotRigActorNr;
        private static float nextLegBotRigScanAt = -10f;
        private static bool loggedWeldOffsetDiag;
        private static float firstWeldSentAt = -1f;
        private static float localVrLegsStepPhase;
        private static float localVrLegsAmp;
        private static Vector3 localVrLegsPrevPos;
        private static float localVrLegsPrevTime;
        private static bool hasLocalVrLegsPrev;
        private static bool hasCapturedIkInit;
        private static bool hasCapturedIkProjected;
        private static float nextIkCaptureAttemptAt = -10f;
        private static Quaternion capturedBodyInitRot = Quaternion.identity;
        private static Vector3 capturedForwardElbowL = Vector3.zero;
        private static Vector3 capturedForwardElbowR = Vector3.zero;
        private static Quaternion capturedShLRelRot = Quaternion.identity;
        private static Quaternion capturedShRRelRot = Quaternion.identity;
        private static bool hasCapturedShoulderRels;
        private static int cachedHoldOwnerViewId;
        private static float nextHoldOwnerScanAt = -10f;

        internal static bool TryGetForwardKneeIkData(out Quaternion bodyInitRot, out Vector3 leftElbowDir, out Vector3 rightElbowDir)
        {
            if ((!hasCapturedIkInit || !hasCapturedIkProjected) && Time.realtimeSinceStartup >= nextIkCaptureAttemptAt)
            {
                nextIkCaptureAttemptAt = Time.realtimeSinceStartup + 1.0f;
                try
                {
                    VRRig localRig = VRRig.LocalRig;
                    if (localRig != null)
                    {
                        GorillaIK localIk = localRig.GetComponent<GorillaIK>() ?? localRig.GetComponentInChildren<GorillaIK>(true);
                        if (localIk != null)
                            CaptureForwardKneeIkFromRig(localIk);
                    }
                    if (!hasCapturedIkInit || !hasCapturedIkProjected)
                    {
                        GorillaIK[] allIks = UnityEngine.Object.FindObjectsByType<GorillaIK>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                        GorillaIK bestIk = null;
                        for (int i = 0; i < allIks.Length; i++)
                        {
                            GorillaIK cand = allIks[i];
                            if (cand == null) continue;
                            bool hasProj = cand.projectedBodyRotation != null && cand.projectedLeftShoulderPosition != null && cand.projectedRightShoulderPosition != null;
                            if (hasProj)
                            {
                                bestIk = cand;
                                break;
                            }
                            if (bestIk == null) bestIk = cand;
                        }
                        if (bestIk != null)
                            CaptureForwardKneeIkFromRig(bestIk);
                    }
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogError($"[BananaLegsWalkSim] IK capture failed: {ex}");
                }
            }
            bodyInitRot = capturedBodyInitRot;
            leftElbowDir = capturedForwardElbowL;
            rightElbowDir = capturedForwardElbowR;
            return hasCapturedIkInit;
        }

        internal static bool TryTransformWorldDirToShoulderLocal(
            Quaternion rigWorldRot, Vector3 worldDirForLeftArm, Vector3 worldDirForRightArm,
            out Vector3 shLocalLeft, out Vector3 shLocalRight)
        {
            if (!hasCapturedShoulderRels)
                TryGetForwardKneeIkData(out _, out _, out _);
            if (!hasCapturedShoulderRels)
            {
                shLocalLeft = Vector3.zero;
                shLocalRight = Vector3.zero;
                return false;
            }
            Quaternion shLWorld = rigWorldRot * capturedShLRelRot;
            Quaternion shRWorld = rigWorldRot * capturedShRRelRot;
            Vector3 l = Quaternion.Inverse(shLWorld) * worldDirForLeftArm;
            Vector3 r = Quaternion.Inverse(shRWorld) * worldDirForRightArm;
            shLocalLeft = l.sqrMagnitude > 0.0001f ? l.normalized : capturedForwardElbowL;
            shLocalRight = r.sqrMagnitude > 0.0001f ? r.normalized : capturedForwardElbowR;
            return true;
        }

        private static void CaptureForwardKneeIkFromRig(GorillaIK ik)
        {
            if (ik == null) return;
            Quaternion bInit = Quaternion.identity;
            bool got = false;
            try
            {
                if (gorillaIkBodyInitField != null && gorillaIkBodyInitField.GetValue(ik) is Quaternion q &&
                    (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w) > 0.5f)
                {
                    bInit = Quaternion.Normalize(q);
                    got = true;
                }
            }
            catch { }
            if (!got && ik.bodyBone != null)
            {
                bInit = ik.bodyBone.localRotation;
                got = true;
            }
            if (!got) return;

            Transform rigTf = ik.myRig != null ? ik.myRig.transform : ik.transform;
            if (rigTf == null) return;

            bool hasFullProj = ik.projectedBodyRotation != null && ik.projectedLeftShoulderPosition != null && ik.projectedRightShoulderPosition != null;
            if (hasCapturedIkInit && hasCapturedIkProjected && !hasFullProj) return;
            bool hadProj = ik.projectedBodyRotation != null;
            Quaternion oldProjRot = hadProj ? ik.projectedBodyRotation.localRotation : Quaternion.identity;
            try
            {
                if (hadProj)
                    ik.projectedBodyRotation.localRotation = bInit;

                Transform shL = (hadProj && ik.projectedLeftShoulderPosition != null)
                    ? ik.projectedLeftShoulderPosition
                    : (ik.leftUpperArm != null ? ik.leftUpperArm.parent : null);
                Transform shR = (hadProj && ik.projectedRightShoulderPosition != null)
                    ? ik.projectedRightShoulderPosition
                    : (ik.rightUpperArm != null ? ik.rightUpperArm.parent : null);
                if (shL == null || shR == null) return;

                capturedShLRelRot = Quaternion.Normalize(Quaternion.Inverse(rigTf.rotation) * shL.rotation);
                capturedShRRelRot = Quaternion.Normalize(Quaternion.Inverse(rigTf.rotation) * shR.rotation);
                hasCapturedShoulderRels = true;

                // Under Rz(180°): +rigTf.forward is world forward; pull knee poles inward toward the red lines while keeping knees strongly forward.
                Vector3 kneeFwdL = (rigTf.forward + rigTf.right * 0.14f).normalized;
                Vector3 kneeFwdR = (rigTf.forward - rigTf.right * 0.14f).normalized;
                Vector3 eL = shL.InverseTransformDirection(kneeFwdL);
                Vector3 eR = shR.InverseTransformDirection(kneeFwdR);
                if (eL.sqrMagnitude < 0.01f || eR.sqrMagnitude < 0.01f) return;
                eL = eL.normalized;
                eR = eR.normalized;
                if (float.IsNaN(eL.x) || float.IsNaN(eL.y) || float.IsNaN(eL.z) ||
                    float.IsNaN(eR.x) || float.IsNaN(eR.y) || float.IsNaN(eR.z) ||
                    eL.sqrMagnitude < 0.5f || eR.sqrMagnitude < 0.5f)
                    return;

                bool firstOrUpgraded = !hasCapturedIkInit || (!hasCapturedIkProjected && hasFullProj);
                capturedBodyInitRot = bInit;
                capturedForwardElbowL = eL;
                capturedForwardElbowR = eR;
                hasCapturedIkInit = true;
                if (hasFullProj) hasCapturedIkProjected = true;
                if (firstOrUpgraded)
                    UnityEngine.Debug.Log($"[BananaLegsWalkSim] Forward-knee IK captured (projected={hasFullProj}, src={ik.name}, eL={eL:F2}, eR={eR:F2})");
            }
            finally
            {
                if (hadProj && ik.projectedBodyRotation != null)
                    ik.projectedBodyRotation.localRotation = oldProjRot;
            }
        }

        private static float lastWalkSimGroundY;
        private static bool hasWalkSimGroundY;
        private static bool preCullHooked;

        private static bool legsStandaloneEnabled;
        private static bool walkSimEnabled;
        private static bool puppetWalkSimEnabled;
        private static bool puppetWsInitialized;
        private static Vector3 puppetWsPos;
        private static float puppetWsYaw;
        private static float puppetWsPitch;
        private static string lastPuppetWsRoom = "";
        private static bool puppetRmbDragging;
        private static float puppetRmbStartYaw;
        private static float puppetRmbStartPitch;
        private static Vector2 puppetRmbStartMouseNorm;
        private static bool usingBotLegs;
        private static bool botLegsWalkSimRequested;
        private static bool hasPendingSavedLegs;
        private static bool pendingSavedLegsNotArms;
        private static bool pendingSavedWalkSim;
        private static bool pendingSavedBotLegsWalkSim;
        private static bool pendingSavedPuppetWalkSim;
        private static string lastPropRoomName = "";
        private static bool patched;
        private static Harmony harmony;

        internal static void NormalizeLegacyLegHeadRot(ref float x, ref float y, ref float z)
        {
            bool isLegacyPitchOnly = x >= 95f && x <= 125f && Mathf.Abs(y) < 1f && Mathf.Abs(z) < 1f;
            bool is175 = Mathf.Abs(x - 175f) < 0.5f && Mathf.Abs(y) < 0.5f && Mathf.Abs(z) < 0.5f;
            bool is180 = Mathf.Abs(Mathf.Abs(x) - 180f) < 0.5f && Mathf.Abs(y) < 0.5f && Mathf.Abs(z) < 0.5f;
            bool isZero = Mathf.Abs(x) < 0.5f && Mathf.Abs(y) < 0.5f && Mathf.Abs(z) < 0.5f;
            if (isLegacyPitchOnly || is175 || is180 || isZero)
            {
                x = 165f;
                y = 95f;
                z = -5f;
            }
        }

        public static void LoadFromConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            SpeedPresetIndex = Mathf.Clamp(cfg.WalkSimSpeedPresetIndex, 0, SpeedMultipliers.Length - 1);
            FootstepSfxEnabled = cfg.WalkSimFootstepSfx;
            SpiderWallClimbEnabled = cfg.SpiderWallClimb;
            SpiderSkitterSfxEnabled = cfg.SpiderSkitterSfx;
            QuestFullBodyTracker.LoadFromConfig(cfg);
            LegHeadPosX = Mathf.Clamp(cfg.LegHeadPosX, -0.45f, 0.45f);
            LegHeadPosY = Mathf.Clamp(cfg.LegHeadPosY, -0.45f, 0.45f);
            LegHeadPosZ = Mathf.Clamp(cfg.LegHeadPosZ, -0.45f, 0.45f);
            NormalizeLegacyLegHeadRot(ref cfg.LegHeadRotX, ref cfg.LegHeadRotY, ref cfg.LegHeadRotZ);
            LegHeadRotX = Mathf.Clamp(cfg.LegHeadRotX, -180f, 180f);
            LegHeadRotY = Mathf.Clamp(cfg.LegHeadRotY, -180f, 180f);
            LegHeadRotZ = Mathf.Clamp(cfg.LegHeadRotZ, -180f, 180f);
            LegTorsoGap = cfg.LegTorsoGap <= 0.05f ? 0.34f : Mathf.Clamp(cfg.LegTorsoGap, 0.24f, 0.52f);
            LegKneeBend = Mathf.Clamp(cfg.LegKneeBend, 0.00f, 0.16f);
            MainRigSyncBufferMs = 0f;
            cfg.MainRigSyncBufferMs = 0f;
            pendingSavedLegsNotArms = cfg.LegsNotArmsEnabled;
            pendingSavedWalkSim = cfg.WalkSimLegsEnabled;
            pendingSavedBotLegsWalkSim = cfg.BotLegsWalkSimEnabled;
            pendingSavedPuppetWalkSim = cfg.PuppetWalkSimEnabled;
            hasPendingSavedLegs = pendingSavedLegsNotArms || pendingSavedWalkSim || pendingSavedBotLegsWalkSim || pendingSavedPuppetWalkSim;
        }

        public static void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.WalkSimSpeedPresetIndex = Mathf.Clamp(SpeedPresetIndex, 0, SpeedMultipliers.Length - 1);
            cfg.WalkSimFootstepSfx = FootstepSfxEnabled;
            cfg.SpiderWallClimb = SpiderWallClimbEnabled;
            cfg.SpiderSkitterSfx = SpiderSkitterSfxEnabled;
            QuestFullBodyTracker.WriteToConfig(cfg);
            cfg.LegHeadPosX = Mathf.Clamp(LegHeadPosX, -0.45f, 0.45f);
            cfg.LegHeadPosY = Mathf.Clamp(LegHeadPosY, -0.45f, 0.45f);
            cfg.LegHeadPosZ = Mathf.Clamp(LegHeadPosZ, -0.45f, 0.45f);
            cfg.LegHeadRotX = Mathf.Clamp(LegHeadRotX, -180f, 180f);
            cfg.LegHeadRotY = Mathf.Clamp(LegHeadRotY, -180f, 180f);
            cfg.LegHeadRotZ = Mathf.Clamp(LegHeadRotZ, -180f, 180f);
            cfg.LegTorsoGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f);
            cfg.LegKneeBend = Mathf.Clamp(LegKneeBend, 0.00f, 0.16f);
            MainRigSyncBufferMs = 0f;
            cfg.MainRigSyncBufferMs = 0f;
            cfg.LegsNotArmsEnabled = hasPendingSavedLegs ? pendingSavedLegsNotArms : legsStandaloneEnabled;
            cfg.WalkSimLegsEnabled = hasPendingSavedLegs ? pendingSavedWalkSim : walkSimEnabled;
            cfg.BotLegsWalkSimEnabled = hasPendingSavedLegs ? pendingSavedBotLegsWalkSim : botLegsWalkSimRequested;
            cfg.PuppetWalkSimEnabled = hasPendingSavedLegs ? pendingSavedPuppetWalkSim : puppetWalkSimEnabled;
        }

        public static bool LegsNotArmsEnabled => legsStandaloneEnabled;
        public static bool WalkSimLegsEnabled => walkSimEnabled;
        public static bool PuppetWalkSimEnabled => puppetWalkSimEnabled;
        public static bool IsPuppetWalkSimActive => puppetWalkSimEnabled && ActiveBridge != null && ActiveBridge.Mode == 124 && !ActiveBridge.CopyMovement && !ActiveBridge.FreezeBots;
        public static Vector3 PuppetWalkSimPos => puppetWsPos;
        public static float PuppetWalkSimYaw => puppetWsYaw;
        public static Vector3 PuppetWalkSimForward
        {
            get
            {
                Vector3 f = Quaternion.Euler(0f, puppetWsYaw, 0f) * Vector3.forward;
                f.y = 0f;
                return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
            }
        }
        public static bool BotLegsWalkSimEnabled => walkSimEnabled && botLegsWalkSimRequested;
        public static bool NetworkedWalkSimEnabled => walkSimEnabled && !botLegsWalkSimRequested;
        public static bool BotLegsModeRequested => botLegsWalkSimRequested;
        public static bool IsAnyLegsActive => !QuestFullBodyTracker.Enabled && (legsStandaloneEnabled || (walkSimEnabled && !usingBotLegs));
        public static int CurrentAnimState { get; private set; }
        public static bool IsSpiderModeActive => isSpiderMode;
        private static bool isSpiderMode;
        public static bool IsSnakeModeActive => isSnakeMode;
        private static bool isSnakeMode;
        public static bool IsDogModeActive => isDogMode;
        private static bool isDogMode;
        public static bool IsBirdModeActive => isBirdMode;
        private static bool isBirdMode;
        private static float birdFlapPhase;
        private static float spiderTimer;
        private static float spiderLegYaw;
        private static bool hasSpiderLegYaw;
        private static float spiderTurnStepPhase;

        private static void EvaluateSpiderStep(
            float phase01, float moveAmp, float strideFwd, float strideBack, float liftHeight, float latSplay,
            out float stepFwd, out float stepLift, out float stepOut)
        {
            float p = ((phase01 % 1f) + 1f) % 1f;
            float amp = Mathf.Clamp01(moveAmp);
            if (p < 0.62f)
            {
                float u = p / 0.62f;
                stepFwd = Mathf.Lerp(strideFwd, -strideBack, u) * amp;
                stepLift = 0f;
                stepOut = 0f;
            }
            else
            {
                float u = (p - 0.62f) / 0.38f;
                float s = Mathf.Sin(u * Mathf.PI);
                stepFwd = Mathf.Lerp(-strideBack, strideFwd, u) * amp;
                stepLift = s * liftHeight * amp;
                stepOut = s * latSplay * amp;
            }
        }

        private static void UpdateSpiderLegYawLag(float targetYaw, float dt, out float yawDelta)
        {
            if (!hasSpiderLegYaw)
            {
                hasSpiderLegYaw = true;
                spiderLegYaw = targetYaw;
                yawDelta = 0f;
                return;
            }
            float clampedDt = Mathf.Clamp(dt, 0.001f, 0.08f);
            spiderLegYaw = Mathf.LerpAngle(spiderLegYaw, targetYaw, 1f - Mathf.Exp(-6.8f * clampedDt));
            yawDelta = Mathf.DeltaAngle(targetYaw, spiderLegYaw);
            if (Mathf.Abs(yawDelta) > 42f)
            {
                yawDelta = Mathf.Clamp(yawDelta, -42f, 42f);
                spiderLegYaw = targetYaw + yawDelta;
            }
            if (Mathf.Abs(yawDelta) > 4f)
            {
                spiderTurnStepPhase = (spiderTurnStepPhase + clampedDt * Mathf.Clamp(Mathf.Abs(yawDelta) / 22f, 0.6f, 2.2f)) % 1f;
            }
        }

        public static bool HasSpiderSurfaceData { get; private set; }
        public static Vector3 SpiderSurfNormal { get; private set; } = Vector3.up;
        public static Vector3 SpiderBackNormal { get; private set; } = Vector3.up;
        public static Quaternion SpiderUpperBodyRot { get; private set; } = Quaternion.identity;
        public static Quaternion SpiderLowerBodyRot { get; private set; } = Quaternion.identity;
        public static Vector3 SpiderWorldFL { get; private set; }
        public static Vector3 SpiderWorldFR { get; private set; }
        public static Vector3 SpiderWorldBL { get; private set; }
        public static Vector3 SpiderWorldBR { get; private set; }
        public static Vector3 SpiderNormFL { get; private set; } = Vector3.up;
        public static Vector3 SpiderNormFR { get; private set; } = Vector3.up;
        public static Vector3 SpiderNormBL { get; private set; } = Vector3.up;
        public static Vector3 SpiderNormBR { get; private set; } = Vector3.up;

        private static Vector3 spiderSurfForward = Vector3.forward;
        private static Vector3 spiderBackForward = Vector3.forward;
        private static Vector3 spiderSurfVelocity = Vector3.zero;
        private static float spiderDetachUntil = -10f;
        private static bool spiderWaitForNormalGround;
        private static float nextSpiderSkitterAt = -10f;
        private static float nextLocalSkitterRpcAt = -10f;
        // 0 = None, 1 = WindUp, 2 = Airborne Lunge
        private static int spiderPounceState;
        private static float spiderPounceTimer;
        private static float spiderPounceCooldownUntil = -10f;
        private static Vector3 spiderPounceAimDir = Vector3.forward;
        private static Vector3 spiderPounceVel = Vector3.zero;
        private static float spiderTransitionBlend; // 0 = standing, 1 = full spider
        private static Vector3 spiderExitStartNorm = Vector3.up;
        private static bool spiderEntryTapPlayed;
        // Procedural 4-limb world-space foot-locking state: 0=FL, 1=FR, 2=BL, 3=BR
        private static bool spiderFootInit;
        private static readonly Vector3[] spiderPlantedPos = new Vector3[4];
        private static readonly Vector3[] spiderPlantedNorm = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        private static readonly bool[] spiderLimbStepping = new bool[4];
        private static readonly float[] spiderStepT = new float[4];
        private static readonly Vector3[] spiderStepStart = new Vector3[4];
        private static readonly Vector3[] spiderStepStartNorm = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        private static readonly Vector3[] spiderStepTarget = new Vector3[4];
        private static readonly Vector3[] spiderStepTargetNorm = { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        private static readonly float[] spiderStepDur = { 0.16f, 0.16f, 0.16f, 0.16f };
        private static readonly float[] spiderStepStartAt = { -10f, -10f, -10f, -10f };
        private static readonly float[] spiderLastStepEndAt = { -10f, -10f, -10f, -10f };
        private static readonly float[] spiderStepLiftMax = new float[4];
        private static Vector3 spiderPrevUpperPos;
        private static Vector3 spiderPrevFwd = Vector3.forward;
        private static bool spiderHasPrevFrame;
        private static float spiderIdleSince = -10f;
        private static float spiderSimClock;
        private static int spiderNextGroup;
        private static float spiderLastGroupAt = -10f;
        private static float spiderStalkBlend;
        public static bool IsSpiderStalking => isSpiderMode && spiderStalkBlend > 0.35f;
        private static float spiderSkidTimer;
        private static float spiderSkidSpeed;
        private static Vector3 spiderSkidDir = Vector3.forward;
        private static float nextSpiderSkidTapAt = -10f;
        private static float spiderFastSprintTimer;
        private static Vector3 spiderLastFastDir = Vector3.forward;
        private static float spiderLastFastSpeed;
        private static bool spiderJumpCharging;
        private static float spiderJumpChargeTime;
        private static float spiderPendingJumpCharge;
        private static bool spiderJumpChargeReadyPlayed;

        private static void ResetSpiderSurfaceState()
        {
            HasSpiderSurfaceData = false;
            SpiderSurfNormal = Vector3.up;
            SpiderBackNormal = Vector3.up;
            SpiderUpperBodyRot = Quaternion.identity;
            SpiderLowerBodyRot = Quaternion.identity;
            SpiderNormFL = Vector3.up;
            SpiderNormFR = Vector3.up;
            SpiderNormBL = Vector3.up;
            SpiderNormBR = Vector3.up;
            spiderSurfForward = Vector3.forward;
            spiderBackForward = Vector3.forward;
            spiderSurfVelocity = Vector3.zero;
            spiderDetachUntil = -10f;
            spiderWaitForNormalGround = false;
            spiderPounceState = 0;
            spiderPounceTimer = 0f;
            spiderPounceVel = Vector3.zero;
            spiderTransitionBlend = 0f;
            spiderExitStartNorm = Vector3.up;
            spiderEntryTapPlayed = false;
            spiderFootInit = false;
            spiderHasPrevFrame = false;
            spiderIdleSince = -10f;
            spiderSimClock = 0f;
            spiderNextGroup = 0;
            spiderLastGroupAt = -10f;
            spiderStalkBlend = 0f;
            spiderSkidTimer = 0f;
            spiderSkidSpeed = 0f;
            spiderSkidDir = Vector3.forward;
            nextSpiderSkidTapAt = -10f;
            spiderFastSprintTimer = 0f;
            spiderLastFastDir = Vector3.forward;
            spiderLastFastSpeed = 0f;
            spiderJumpCharging = false;
            spiderJumpChargeTime = 0f;
            spiderPendingJumpCharge = 0f;
            spiderJumpChargeReadyPlayed = false;
            for (int i = 0; i < 4; i++)
            {
                spiderPlantedPos[i] = Vector3.zero;
                spiderPlantedNorm[i] = Vector3.up;
                spiderLimbStepping[i] = false;
                spiderStepT[i] = 0f;
                spiderStepStart[i] = Vector3.zero;
                spiderStepStartNorm[i] = Vector3.up;
                spiderStepTarget[i] = Vector3.zero;
                spiderStepTargetNorm[i] = Vector3.up;
                spiderStepDur[i] = 0.16f;
                spiderStepStartAt[i] = -10f;
                spiderLastStepEndAt[i] = -10f;
                spiderStepLiftMax[i] = 0f;
            }
        }

        private static void EmitSpiderSkitterTap(bool isFront, bool isLeft, float localVol = 0.09f)
        {
            if (!SpiderSkitterSfxEnabled) return;
            float rtNow = Time.realtimeSinceStartup;
            if (rtNow < nextSpiderSkitterAt) return;
            nextSpiderSkitterAt = rtNow + 0.09f;
            SpiderSkitterSeq++;
            SpiderSkitterIsFront = isFront;
            SpiderSkitterIsLeft = isLeft;
            if (FootstepSfxEnabled)
                PlayLocalFootTap(isLeft, localVol);
            if (!IsPuppetRideActive && isFront && rtNow >= nextLocalSkitterRpcAt)
            {
                nextLocalSkitterRpcAt = rtNow + 0.13f;
                try
                {
                    VRRig lr = VRRig.LocalRig;
                    var nv = lr != null ? vrRigNetViewField?.GetValue(lr) as NetworkView : null;
                    if (nv != null)
                        nv.SendRPC("RPC_PlayHandTap", RpcTarget.All, new object[] { 0, isLeft, 0.09f });
                }
                catch { }
            }
        }

        public static void TriggerSpiderPounce(BananaConsole console = null)
        {
            if (!isSpiderMode || isFlying || spiderPounceState != 0) return;
            float rtNow = Time.realtimeSinceStartup;
            if (rtNow < spiderPounceCooldownUntil) return;
            spiderPounceState = 1;
            spiderPounceTimer = 0f;
            spiderPounceCooldownUntil = rtNow + 0.65f;
            spiderWaitForNormalGround = false;
            EmitSpiderSkitterTap(true, true, 0.11f);
            (console ?? ActiveConsole)?.ShowToast("Spider Pounce!", 0.9f);
        }

        private static Vector3 ProjectTangent(Vector3 vec, Vector3 normal, Vector3 fallback)
        {
            Vector3 p = Vector3.ProjectOnPlane(vec, normal);
            if (p.sqrMagnitude > 0.0004f) return p.normalized;
            p = Vector3.ProjectOnPlane(fallback, normal);
            if (p.sqrMagnitude > 0.0004f) return p.normalized;
            Vector3 alt = Mathf.Abs(normal.y) < 0.85f ? Vector3.up : Vector3.forward;
            return Vector3.ProjectOnPlane(alt, normal).normalized;
        }

        private static void RaycastSpiderLimbContact(
            Vector3 hipOrigin, Vector3 surfFwd, Vector3 surfNormal, Vector3 idealOffsetAlongSurf,
            float stepLift, float scale, LayerMask layers, bool isFront,
            out Vector3 contactPos, out Vector3 contactNorm)
        {
            Vector3 surfPt = hipOrigin + idealOffsetAlongSurf;
            float liftOff = (0.04f + stepLift) * scale;
            float maxReach = (isFront ? 0.96f : 0.84f) * scale;

            // Ray 1 (front-legs-first wall/slope reach): catch walls or steep slopes ahead before the body rotates
            if (isFront && SpiderWallClimbEnabled && !spiderWaitForNormalGround)
            {
                float frontWallReach = 0.94f * scale;
                Vector3 reachOrigin = hipOrigin + surfNormal * (0.18f * scale);
                Vector3 reachVec = (surfPt - hipOrigin) + surfFwd * (0.42f * scale);
                if (reachVec.sqrMagnitude > 0.0001f &&
                    Physics.Raycast(reachOrigin, reachVec.normalized, out RaycastHit frontHit, 1.35f * scale, layers, QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(frontHit.normal, surfNormal) < 0.88f &&
                    Vector3.Distance(hipOrigin, frontHit.point) <= frontWallReach)
                {
                    contactNorm = frontHit.normal.normalized;
                    contactPos = frontHit.point + contactNorm * liftOff;
                    return;
                }
            }

            // Ray 2 (primary uneven-ground / wall / ceiling contact probe within limb reach)
            if (Physics.Raycast(surfPt + surfNormal * (0.55f * scale), -surfNormal, out RaycastHit mainHit, 1.25f * scale, layers, QueryTriggerInteraction.Ignore) &&
                Vector3.Distance(hipOrigin, mainHit.point) <= maxReach)
            {
                contactNorm = mainHit.normal.normalized;
                contactPos = mainHit.point + contactNorm * liftOff;
                return;
            }

            // Ray 2b (front convex-ledge roll probe): catch side faces cleanly when stepping over a ledge corner
            if (isFront && SpiderWallClimbEnabled && !spiderWaitForNormalGround)
            {
                Vector3 edgeOrigin = surfPt + surfFwd * (0.14f * scale) - surfNormal * (0.28f * scale);
                Vector3 edgeDir = (-surfFwd - surfNormal * 0.45f).normalized;
                if (Physics.Raycast(edgeOrigin, edgeDir, out RaycastHit edgeHit, 0.95f * scale, layers, QueryTriggerInteraction.Ignore) &&
                    Vector3.Distance(hipOrigin, edgeHit.point) <= 0.92f * scale)
                {
                    contactNorm = edgeHit.normal.normalized;
                    contactPos = edgeHit.point + contactNorm * liftOff;
                    return;
                }
            }

            // Ray 3 (inward-stepped ledge & narrow-platform probes so feet stay planted on ledges instead of floating)
            float[] inwardFracs = { 0.65f, 0.35f };
            for (int k = 0; k < inwardFracs.Length; k++)
            {
                Vector3 inPt = hipOrigin + idealOffsetAlongSurf * inwardFracs[k];
                if (Physics.Raycast(inPt + surfNormal * (0.55f * scale), -surfNormal, out RaycastHit inHit, 1.25f * scale, layers, QueryTriggerInteraction.Ignore) &&
                    Vector3.Distance(hipOrigin, inHit.point) <= maxReach)
                {
                    contactNorm = inHit.normal.normalized;
                    contactPos = inHit.point + contactNorm * liftOff;
                    return;
                }
            }

            // Ray 4 (inward SphereCast for ledge sides & thin vertical poles like candy canes)
            float sphereRad = 0.08f * scale;
            Vector3 lowFrom = surfPt - surfNormal * (0.18f * scale);
            Vector3 lowTo = hipOrigin - surfNormal * (0.36f * scale);
            Vector3 lowVec = lowTo - lowFrom;
            if (lowVec.sqrMagnitude > 0.0001f &&
                Physics.SphereCast(lowFrom, sphereRad, lowVec.normalized, out RaycastHit poleHitLow, 0.90f * scale, layers, QueryTriggerInteraction.Ignore) &&
                Vector3.Distance(hipOrigin, poleHitLow.point) <= maxReach)
            {
                contactNorm = poleHitLow.normal.normalized;
                contactPos = poleHitLow.point + contactNorm * liftOff;
                return;
            }
            Vector3 directVec = hipOrigin - surfPt;
            if (directVec.sqrMagnitude > 0.0001f &&
                Physics.SphereCast(surfPt, sphereRad, directVec.normalized, out RaycastHit poleHitDirect, 0.90f * scale, layers, QueryTriggerInteraction.Ignore) &&
                Vector3.Distance(hipOrigin, poleHitDirect.point) <= maxReach)
            {
                contactNorm = poleHitDirect.normal.normalized;
                contactPos = poleHitDirect.point + contactNorm * liftOff;
                return;
            }

            // Mid-air fallback: tuck foot compactly beneath the body
            contactNorm = surfNormal;
            contactPos = hipOrigin + idealOffsetAlongSurf * 0.65f - surfNormal * ((0.38f - stepLift) * scale);
        }

        private static void UpdateSpiderSurfaceFrameAndFeet(
            Vector3 upperPos, Vector3 surfNormal, Vector3 surfFwd,
            float spPitch, float spRoll, float basePhase, float spAmp,
            float topGap, float scale, LayerMask layers, float dt,
            bool isAirborne = false, bool isStalking = false, float stalkBlend = 0f,
            float skidBlend = 0f, Vector3 skidDir = default, float chargeCoil = 0f)
        {
            float clampedDt = Mathf.Clamp(dt, 0.001f, 0.08f);
            spiderSimClock += clampedDt;
            Vector3 nFront = surfNormal.sqrMagnitude > 0.001f ? surfNormal.normalized : Vector3.up;
            Vector3 fFront = ProjectTangent(surfFwd, nFront, Vector3.forward);
            Vector3 rFront = Vector3.Cross(nFront, fFront).normalized;

            Quaternion frontSurfFrame = Quaternion.LookRotation(fFront, nFront);
            SpiderUpperBodyRot = Quaternion.Normalize(frontSurfFrame * Quaternion.Euler(spPitch, 0f, spRoll));

            Vector3 bodyVel = Vector3.zero;
            float yawRateDeg = 0f;
            if (spiderHasPrevFrame)
            {
                bodyVel = (upperPos - spiderPrevUpperPos) / clampedDt;
                if (bodyVel.sqrMagnitude > 20f * 20f * scale * scale)
                    bodyVel = bodyVel.normalized * (20f * scale);
                Vector3 prevFProj = ProjectTangent(spiderPrevFwd, nFront, fFront);
                yawRateDeg = Vector3.SignedAngle(prevFProj, fFront, nFront) / clampedDt;
            }
            spiderPrevUpperPos = upperPos;
            spiderPrevFwd = fFront;
            spiderHasPrevFrame = true;

            // Lock upper & lower spider torsos 1:1 at all times — only the 4 limbs step individually!
            SpiderBackNormal = nFront;
            spiderBackForward = fFront;
            Vector3 legPos = upperPos + SpiderUpperBodyRot * new Vector3(0f, -topGap, 0f);
            Vector3 nBack = nFront;
            Vector3 fBack = fFront;
            Vector3 rBack = rFront;

            float speed = Vector3.ProjectOnPlane(bodyVel, nFront).magnitude;
            Vector3 planarVel = Vector3.ProjectOnPlane(bodyVel, nFront);
            float fwdSpeed = Vector3.Dot(planarVel, fFront);
            float latSpeed = Vector3.Dot(planarVel, rFront);
            float absLat = Mathf.Abs(latSpeed);
            float absFwd = Mathf.Abs(fwdSpeed);
            float crabBlend = speed > 0.35f * scale
                ? Mathf.Clamp01((absLat - absFwd * 0.45f) / Mathf.Max(0.4f, speed * 0.55f))
                : 0f;
            float fwdMove01 = Mathf.Clamp01(fwdSpeed / Mathf.Max(0.5f, 5.5f * scale));
            float latSpreadF = (Mathf.Lerp(0.44f, 0.48f, stalkBlend) + 0.04f * crabBlend) * scale;
            float latSpreadB = (Mathf.Lerp(0.44f, 0.48f, stalkBlend) + 0.05f * crabBlend) * scale;
            float frontRestFwd = Mathf.Lerp(0.44f, 0.46f, stalkBlend) * scale;
            float backRestFwd = Mathf.Lerp(Mathf.Lerp(-0.18f, 0.04f, fwdMove01), -0.08f, crabBlend) * scale - 0.04f * stalkBlend * scale;
            float yawLead = Mathf.Clamp(yawRateDeg * 0.0035f, -0.18f, 0.18f) * scale;
            float leadFactor = Mathf.Lerp(0.14f, 0.17f, crabBlend);
            float leadScale = Mathf.Lerp(1f, 0.70f, stalkBlend);
            Vector3 frontVelLead = Vector3.ClampMagnitude(planarVel * (leadFactor * leadScale), Mathf.Lerp(0.32f, 0.36f, crabBlend) * leadScale * scale);
            Vector3 backVelLead = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(bodyVel, nBack) * (leadFactor * leadScale), Mathf.Lerp(0.28f, 0.34f, crabBlend) * leadScale * scale);

            // Compute 4 ideal world surface targets (FL=0, FR=1, BL=2, BR=3) — coil tighter on pounce wind-up, splay during lunge
            Vector3[] idealPos = new Vector3[4];
            Vector3[] idealNorm = new Vector3[4];
            Vector3[] anchors = { upperPos, upperPos, legPos, legPos };
            Vector3[] outDirs = { -rFront, rFront, -rBack, rBack };
            if (spiderPounceState == 2)
            {
                // Airborne leaping spider pose: front arms stretched forward, rear legs trailing back
                SpiderWorldFL = upperPos + (-rFront * (0.40f * scale) + fFront * (0.55f * scale) - nFront * (0.14f * scale));
                SpiderWorldFR = upperPos + ( rFront * (0.40f * scale) + fFront * (0.55f * scale) - nFront * (0.14f * scale));
                SpiderWorldBL = legPos   + (-rBack  * (0.44f * scale) - fBack  * (0.38f * scale) - nBack  * (0.16f * scale));
                SpiderWorldBR = legPos   + ( rBack  * (0.44f * scale) - fBack  * (0.38f * scale) - nBack  * (0.16f * scale));
                SpiderNormFL = nFront; SpiderNormFR = nFront; SpiderNormBL = nBack; SpiderNormBR = nBack;
                SpiderLowerBodyRot = Quaternion.Normalize(SpiderUpperBodyRot * Quaternion.Euler(0f, 0f, 180f));
                SpiderSurfNormal = nFront;
                HasSpiderSurfaceData = true;
                return;
            }
            if (isAirborne && spiderPounceState == 0)
            {
                spiderFootInit = false;
                SpiderWorldFL = upperPos + (-rFront * (0.42f * scale) + fFront * (0.34f * scale) - nFront * (0.14f * scale));
                SpiderWorldFR = upperPos + ( rFront * (0.42f * scale) + fFront * (0.34f * scale) - nFront * (0.14f * scale));
                SpiderWorldBL = legPos   + (-rBack  * (0.44f * scale) - fBack  * (0.12f * scale) - nBack  * (0.16f * scale));
                SpiderWorldBR = legPos   + ( rBack  * (0.44f * scale) - fBack  * (0.12f * scale) - nBack  * (0.16f * scale));
                SpiderNormFL = nFront; SpiderNormFR = nFront; SpiderNormBL = nBack; SpiderNormBR = nBack;
                SpiderLowerBodyRot = Quaternion.Normalize(SpiderUpperBodyRot * Quaternion.Euler(0f, 0f, 180f));
                SpiderSurfNormal = nFront;
                HasSpiderSurfaceData = true;
                return;
            }
            if (skidBlend > 0.05f && spiderPounceState == 0)
            {
                // Skid-Stop Brake pose: dig all 4 legs wide & forward onto the live surface with rapid scrape vibration
                Vector3 sDir = ProjectTangent(skidDir.sqrMagnitude > 0.01f ? skidDir : fFront, nFront, fFront);
                float vib = Mathf.Sin(spiderSimClock * 52f) * 0.015f * skidBlend * scale;
                Vector3[] skidOffsets =
                {
                    -rFront * (0.54f * scale) + sDir * (0.56f * scale) + rFront * vib,
                     rFront * (0.54f * scale) + sDir * (0.56f * scale) - rFront * vib,
                    -rBack  * (0.52f * scale) + sDir * (0.06f * scale) - rBack  * vib,
                     rBack  * (0.52f * scale) + sDir * (0.06f * scale) + rBack  * vib
                };
                RaycastSpiderLimbContact(upperPos, sDir, nFront, skidOffsets[0], 0f, scale, layers, true,  out idealPos[0], out idealNorm[0]);
                RaycastSpiderLimbContact(upperPos, sDir, nFront, skidOffsets[1], 0f, scale, layers, true,  out idealPos[1], out idealNorm[1]);
                RaycastSpiderLimbContact(legPos,   sDir, nBack,  skidOffsets[2], 0f, scale, layers, false, out idealPos[2], out idealNorm[2]);
                RaycastSpiderLimbContact(legPos,   sDir, nBack,  skidOffsets[3], 0f, scale, layers, false, out idealPos[3], out idealNorm[3]);
                float skidAlpha = 1f - Mathf.Exp(-24f * clampedDt);
                for (int i = 0; i < 4; i++)
                {
                    spiderPlantedPos[i] = spiderFootInit ? Vector3.Lerp(spiderPlantedPos[i], idealPos[i], skidAlpha) : idealPos[i];
                    spiderPlantedNorm[i] = spiderFootInit ? Vector3.Slerp(spiderPlantedNorm[i], idealNorm[i], skidAlpha).normalized : idealNorm[i];
                    spiderLimbStepping[i] = false;
                    spiderStepT[i] = 0f;
                }
                spiderFootInit = true;
                SpiderWorldFL = spiderPlantedPos[0];
                SpiderWorldFR = spiderPlantedPos[1];
                SpiderWorldBL = spiderPlantedPos[2];
                SpiderWorldBR = spiderPlantedPos[3];
                SpiderNormFL = spiderPlantedNorm[0];
                SpiderNormFR = spiderPlantedNorm[1];
                SpiderNormBL = spiderPlantedNorm[2];
                SpiderNormBR = spiderPlantedNorm[3];
                SpiderBackNormal = nFront;
                spiderBackForward = fFront;
                SpiderLowerBodyRot = Quaternion.Normalize(SpiderUpperBodyRot * Quaternion.Euler(0f, 0f, 180f));
                SpiderSurfNormal = nFront;
                HasSpiderSurfaceData = true;
                return;
            }
            float pounceCoil = spiderPounceState == 1 ? 0.72f : Mathf.Lerp(1.0f, 0.64f, chargeCoil);
            float chargeQuiver = chargeCoil > 0.70f ? Mathf.Sin(spiderSimClock * 60f) * 0.012f * ((chargeCoil - 0.70f) / 0.30f) * scale : 0f;
            Vector3[] baseOffsets =
            {
                (-rFront * latSpreadF + fFront * frontRestFwd) * pounceCoil + frontVelLead + (rFront * (yawLead + chargeQuiver)),
                ( rFront * latSpreadF + fFront * frontRestFwd) * pounceCoil + frontVelLead + (rFront * (yawLead - chargeQuiver)),
                (-rBack  * latSpreadB + fBack  * backRestFwd)  * pounceCoil + backVelLead  - (rBack  * (yawLead + chargeQuiver)),
                ( rBack  * latSpreadB + fBack  * backRestFwd)  * pounceCoil + backVelLead  - (rBack  * (yawLead - chargeQuiver))
            };

            RaycastSpiderLimbContact(upperPos, fFront, nFront, baseOffsets[0], 0f, scale, layers, true,  out idealPos[0], out idealNorm[0]);
            RaycastSpiderLimbContact(upperPos, fFront, nFront, baseOffsets[1], 0f, scale, layers, true,  out idealPos[1], out idealNorm[1]);
            RaycastSpiderLimbContact(legPos,   fBack,  nBack,  baseOffsets[2], 0f, scale, layers, false, out idealPos[2], out idealNorm[2]);
            RaycastSpiderLimbContact(legPos,   fBack,  nBack,  baseOffsets[3], 0f, scale, layers, false, out idealPos[3], out idealNorm[3]);

            if (!spiderFootInit)
            {
                spiderFootInit = true;
                for (int i = 0; i < 4; i++)
                {
                    spiderPlantedPos[i] = idealPos[i];
                    spiderPlantedNorm[i] = idealNorm[i];
                    spiderLimbStepping[i] = false;
                    spiderStepT[i] = 0f;
                    spiderStepStartAt[i] = -10f;
                    spiderLastStepEndAt[i] = -10f;
                }
            }

            // Track stationary idle time so stretched feet settle flat on the floor/wall/ceiling
            bool isStationary = speed < 0.16f * scale && Mathf.Abs(yawRateDeg) < 10f;
            if (isStationary)
            {
                if (spiderIdleSince < 0f) spiderIdleSince = spiderSimClock;
            }
            else
            {
                spiderIdleSince = -10f;
            }
            bool settleMode = isStationary && spiderIdleSince >= 0f && (spiderSimClock - spiderIdleSince) >= 0.07f;

            // Advance active steps with real-spider alternating diagonal-pair timing (two-stage walk -> Shift sprint speedup)
            float spWalkNorm = Mathf.Clamp01(speed / Mathf.Max(0.5f, 4.4f * scale));
            float spSprintNorm = Mathf.Clamp01((speed - 4.4f * scale) / Mathf.Max(0.5f, 4.8f * scale));
            float stepDur = spSprintNorm > 0f
                ? Mathf.Lerp(0.175f, 0.095f, spSprintNorm)
                : Mathf.Lerp(0.22f, 0.175f, spWalkNorm);
            float diagDelay = stepDur * 0.26f;
            float groupPause = spSprintNorm > 0f
                ? Mathf.Lerp(0.022f, 0.004f, spSprintNorm)
                : Mathf.Lerp(0.045f, 0.022f, spWalkNorm);
            if (stalkBlend > 0.01f)
            {
                stepDur = Mathf.Lerp(stepDur, 0.235f, stalkBlend);
                diagDelay = stepDur * Mathf.Lerp(0.26f, 0.30f, stalkBlend);
                groupPause = Mathf.Lerp(groupPause, 0.032f, stalkBlend);
            }
            if (crabBlend > 0.01f && stalkBlend < 0.5f)
            {
                stepDur *= Mathf.Lerp(1f, 0.84f, crabBlend);
                groupPause *= Mathf.Lerp(1f, 0.55f, crabBlend);
            }
            float stepTrackRate = Mathf.Lerp(20f, 30f, spSprintNorm);
            Vector3[] outPos = new Vector3[4];
            Vector3[] outNorm = new Vector3[4];
            float hardLeashFront = 0.90f * scale;
            float hardLeashRear = 0.76f * scale;
            float followSpeed = speed > 3.2f * scale ? (speed - 3.2f * scale) * 0.45f : 0f;
            Vector3 planarDir = speed > 0.001f ? planarVel / speed : Vector3.zero;
            for (int i = 0; i < 4; i++)
            {
                // Teleport-only recovery snap
                if (Vector3.Distance(anchors[i], spiderPlantedPos[i]) > 1.35f * scale)
                {
                    spiderPlantedPos[i] = idealPos[i];
                    spiderPlantedNorm[i] = idealNorm[i];
                    spiderLimbStepping[i] = false;
                    spiderStepT[i] = 0f;
                }
                // Smooth planted follow-through during fast sprinting (prevents drag without emergency spam)
                if (followSpeed > 0f && (!spiderLimbStepping[i] || spiderStepT[i] < 0f))
                {
                    Vector3 adv = planarDir * (followSpeed * clampedDt);
                    adv -= spiderPlantedNorm[i] * Vector3.Dot(adv, spiderPlantedNorm[i]);
                    spiderPlantedPos[i] += adv;
                }
                if (spiderLimbStepping[i])
                {
                    if (spiderStepT[i] < 0f)
                    {
                        // Metachronal front-to-rear delay before lifting the rear diagonal limb
                        spiderStepT[i] += clampedDt / Mathf.Max(0.085f, spiderStepDur[i]);
                        spiderStepStart[i] = spiderPlantedPos[i];
                        spiderStepStartNorm[i] = spiderPlantedNorm[i];
                        spiderStepTarget[i] = Vector3.Lerp(spiderStepTarget[i], idealPos[i], 1f - Mathf.Exp(-stepTrackRate * clampedDt));
                        spiderStepTargetNorm[i] = Vector3.Slerp(spiderStepTargetNorm[i], idealNorm[i], 1f - Mathf.Exp(-stepTrackRate * clampedDt)).normalized;
                        outPos[i] = spiderPlantedPos[i];
                        outNorm[i] = spiderPlantedNorm[i];
                    }
                    else
                    {
                        // Keep step target tracking live ideal surface point while stepping
                        spiderStepTarget[i] = Vector3.Lerp(spiderStepTarget[i], idealPos[i], 1f - Mathf.Exp(-stepTrackRate * clampedDt));
                        spiderStepTargetNorm[i] = Vector3.Slerp(spiderStepTargetNorm[i], idealNorm[i], 1f - Mathf.Exp(-stepTrackRate * clampedDt)).normalized;
                        spiderStepT[i] += clampedDt / Mathf.Max(0.085f, spiderStepDur[i]);
                        if (spiderStepT[i] >= 1f)
                        {
                            spiderPlantedPos[i] = spiderStepTarget[i];
                            spiderPlantedNorm[i] = spiderStepTargetNorm[i];
                            spiderLimbStepping[i] = false;
                            spiderStepT[i] = 0f;
                            spiderLastStepEndAt[i] = spiderSimClock;
                            outPos[i] = spiderPlantedPos[i];
                            outNorm[i] = spiderPlantedNorm[i];
                            if (!settleMode && !isStalking)
                                EmitSpiderSkitterTap(i < 2, i == 0 || i == 2, 0.09f);
                        }
                        else
                        {
                            float t = Mathf.Clamp01(spiderStepT[i]);
                            float u = t * t * (3f - 2f * t);
                            float tPeak = Mathf.Pow(t, 0.78f);
                            float arc = Mathf.Pow(Mathf.Sin(tPeak * Mathf.PI), 0.75f);
                            float splay = Mathf.Sin(t * Mathf.PI) * (0.075f * scale);
                            Vector3 scissor = crabBlend > 0.1f
                                ? (i < 2 ? fFront : -fBack) * (Mathf.Sin(t * Mathf.PI) * 0.04f * crabBlend * scale)
                                : Vector3.zero;
                            Vector3 stepN = Vector3.Slerp(spiderStepStartNorm[i], spiderStepTargetNorm[i], u).normalized;
                            outPos[i] = Vector3.Lerp(spiderStepStart[i], spiderStepTarget[i], u) + stepN * (arc * spiderStepLiftMax[i]) + outDirs[i] * splay + scissor;
                            outNorm[i] = stepN;
                        }
                    }
                }
                else
                {
                    outPos[i] = spiderPlantedPos[i];
                    outNorm[i] = spiderPlantedNorm[i];
                }
                // Prevent rear feet (planted or stepping) from trailing straight behind the hips during forward walk/sprint
                if (i >= 2)
                {
                    float bDist = Vector3.Dot(anchors[i] - outPos[i], fFront);
                    float maxBehind = (spiderLimbStepping[i] && spiderStepT[i] >= 0f ? 0.34f : 0.32f) * scale;
                    if (bDist > maxBehind)
                    {
                        outPos[i] += fFront * (bDist - maxBehind);
                    }
                }
                // Hard foot leash keeps both planted and stepping limbs within reach during speed bursts/falls
                float hardLeash = i < 2 ? hardLeashFront : hardLeashRear;
                Vector3 fromAnchor = outPos[i] - anchors[i];
                if (fromAnchor.magnitude > hardLeash)
                {
                    Vector3 clamped = anchors[i] + fromAnchor.normalized * hardLeash;
                    if (!spiderLimbStepping[i] || spiderStepT[i] < 0f)
                    {
                        Vector3 nP = outNorm[i];
                        float offPlane = Vector3.Dot(clamped - spiderPlantedPos[i], nP);
                        Vector3 proj = clamped - nP * offPlane;
                        Vector3 projFromAnchor = proj - anchors[i];
                        if (projFromAnchor.magnitude > hardLeash)
                            outPos[i] = clamped;
                        else
                            outPos[i] = proj;
                    }
                    else
                    {
                        outPos[i] = clamped;
                    }
                }
            }

            // Trigger alternating diagonal pairs: Group 0 = (FL=0, BR=3), Group 1 = (FR=1, BL=2)
            int prefG = spiderNextGroup;
            int otherG = 1 - prefG;
            int oF = otherG;
            int oB = 3 - otherG;
            bool allIdle = !spiderLimbStepping[0] && !spiderLimbStepping[1] && !spiderLimbStepping[2] && !spiderLimbStepping[3];
            bool canStartGroup = settleMode
                ? allIdle
                : (!spiderLimbStepping[oF] && (!spiderLimbStepping[oB] || spiderStepT[oB] >= 0.85f) && (spiderSimClock - spiderLastGroupAt) >= groupPause);

            if (canStartGroup)
            {
                float thresh = settleMode ? (0.065f * scale) : (Mathf.Lerp(0.24f, 0.16f, stalkBlend) * scale);
                float[] errs =
                {
                    Vector3.Distance(spiderPlantedPos[0], idealPos[0]),
                    Vector3.Distance(spiderPlantedPos[1], idealPos[1]),
                    Vector3.Distance(spiderPlantedPos[2], idealPos[2]),
                    Vector3.Distance(spiderPlantedPos[3], idealPos[3])
                };
                float bDist2 = Vector3.Dot(anchors[2] - spiderPlantedPos[2], fFront);
                float bDist3 = Vector3.Dot(anchors[3] - spiderPlantedPos[3], fFront);
                bool needG0 = errs[0] >= thresh || errs[3] >= thresh || bDist3 > 0.28f * scale;
                bool needG1 = errs[1] >= thresh || errs[2] >= thresh || bDist2 > 0.28f * scale;
                bool prefNeeds = prefG == 0 ? needG0 : needG1;
                bool otherNeeds = otherG == 0 ? needG0 : needG1;
                bool prefIdle = !spiderLimbStepping[prefG] && !spiderLimbStepping[3 - prefG];
                bool otherIdle = !spiderLimbStepping[oF] && !spiderLimbStepping[oB];

                int chosenG = -1;
                if (prefNeeds && prefIdle) chosenG = prefG;
                else if (otherNeeds && otherIdle && allIdle) chosenG = otherG;

                if (chosenG >= 0)
                {
                    int fIdx = chosenG;
                    int bIdx = 3 - chosenG;
                    float dur = settleMode ? 0.19f : stepDur;
                    bool stepF = !settleMode || errs[fIdx] >= thresh;
                    bool stepB = !settleMode || errs[bIdx] >= thresh;
                    float liftMin = Mathf.Lerp(0.14f, 0.11f, crabBlend);
                    float liftMax = Mathf.Lerp(0.24f, 0.19f, crabBlend);
                    if (stepF)
                    {
                        float distF = Vector3.Distance(spiderPlantedPos[fIdx], idealPos[fIdx]);
                        spiderLimbStepping[fIdx] = true;
                        spiderStepT[fIdx] = 0f;
                        spiderStepStart[fIdx] = outPos[fIdx];
                        spiderStepStartNorm[fIdx] = outNorm[fIdx];
                        spiderStepTarget[fIdx] = idealPos[fIdx];
                        spiderStepTargetNorm[fIdx] = idealNorm[fIdx];
                        spiderStepDur[fIdx] = dur;
                        spiderStepStartAt[fIdx] = spiderSimClock;
                        float rawLiftF = Mathf.Clamp(liftMin + distF * 0.30f, liftMin, liftMax) * scale;
                        spiderStepLiftMax[fIdx] = Mathf.Lerp(rawLiftF, 0.11f * scale, stalkBlend * 0.5f);
                    }
                    if (stepB)
                    {
                        float distB = Vector3.Distance(spiderPlantedPos[bIdx], idealPos[bIdx]);
                        spiderLimbStepping[bIdx] = true;
                        spiderStepT[bIdx] = stepF ? -(diagDelay / dur) : 0f;
                        spiderStepStart[bIdx] = outPos[bIdx];
                        spiderStepStartNorm[bIdx] = outNorm[bIdx];
                        spiderStepTarget[bIdx] = idealPos[bIdx];
                        spiderStepTargetNorm[bIdx] = idealNorm[bIdx];
                        spiderStepDur[bIdx] = dur;
                        spiderStepStartAt[bIdx] = spiderSimClock;
                        float rawLiftB = Mathf.Clamp(liftMin + distB * 0.30f, liftMin, liftMax) * scale;
                        spiderStepLiftMax[bIdx] = Mathf.Lerp(rawLiftB, 0.11f * scale, stalkBlend * 0.5f);
                    }
                    spiderNextGroup = 1 - chosenG;
                    spiderLastGroupAt = spiderSimClock;
                }
            }

            // Weld lower body rotation 1:1 to upper body (zero twist/lag between torsos) before transition blend reads it
            SpiderLowerBodyRot = Quaternion.Normalize(SpiderUpperBodyRot * Quaternion.Euler(0f, 0f, 180f));

            // Blend smoothly between standing rest limbs (spEase=0) and spider surface contacts (spEase=1)
            float spEase = spiderTransitionBlend * spiderTransitionBlend * (3f - 2f * spiderTransitionBlend);
            if (spEase < 0.999f)
            {
                Vector3 standFL = upperPos + SpiderUpperBodyRot * (new Vector3(-0.38f, -0.70f, 0.11f) * scale);
                Vector3 standFR = upperPos + SpiderUpperBodyRot * (new Vector3( 0.38f, -0.70f, 0.11f) * scale);
                Vector3 standBL = legPos   + SpiderLowerBodyRot * (new Vector3( 0.115f, 0.80f, 0.02f) * scale);
                Vector3 standBR = legPos   + SpiderLowerBodyRot * (new Vector3(-0.115f, 0.80f, 0.02f) * scale);
                Vector3 frontSweep = fFront * (Mathf.Sin(spEase * Mathf.PI) * 0.12f * scale);
                outPos[0] = Vector3.Lerp(standFL, outPos[0], spEase) + frontSweep;
                outPos[1] = Vector3.Lerp(standFR, outPos[1], spEase) + frontSweep;
                outPos[2] = Vector3.Lerp(standBL, outPos[2], spEase);
                outPos[3] = Vector3.Lerp(standBR, outPos[3], spEase);
            }
            if (isSpiderMode && !spiderEntryTapPlayed && spEase >= 0.85f)
            {
                spiderEntryTapPlayed = true;
                EmitSpiderSkitterTap(true, true, 0.10f);
            }

            SpiderWorldFL = outPos[0];
            SpiderWorldFR = outPos[1];
            SpiderWorldBL = outPos[2];
            SpiderWorldBR = outPos[3];
            SpiderNormFL = outNorm[0];
            SpiderNormFR = outNorm[1];
            SpiderNormBL = outNorm[2];
            SpiderNormBR = outNorm[3];

            SpiderBackNormal = nFront;
            spiderBackForward = fFront;
            SpiderSurfNormal = nFront;
            HasSpiderSurfaceData = true;
        }

        public static void ToggleSpiderMode(BananaConsole console = null)
        {
            isSpiderMode = !isSpiderMode;
            spiderTimer = 0f;
            hasSpiderLegYaw = false;
            spiderTurnStepPhase = 0f;
            spiderPounceState = 0;
            spiderPounceTimer = 0f;
            spiderWaitForNormalGround = false;
            spiderJumpCharging = false;
            spiderJumpChargeTime = 0f;
            spiderPendingJumpCharge = 0f;
            spiderJumpChargeReadyPlayed = false;
            if (isSpiderMode)
            {
                isSnakeMode = false;
                isDogMode = false;
                isBirdMode = false;
                isSitting = false;
                isLyingDown = false;
                isSliding = false;
                isFlying = false;
                isFlipping = false;
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
                spiderEntryTapPlayed = false;
                // Keep spiderTransitionBlend so re-entering mid-exit reverses smoothly; only reset feet from standing
                if (spiderTransitionBlend < 0.05f)
                    spiderFootInit = false;
            }
            else
            {
                // Capture current crawl normal and unwind smoothly 1 -> 0 instead of popping upright
                spiderExitStartNorm = SpiderSurfNormal.sqrMagnitude > 0.001f ? SpiderSurfNormal.normalized : Vector3.up;
                if (spiderTransitionBlend <= 0.001f)
                {
                    ResetSpiderSurfaceState();
                    if (!IsPuppetWalkSimActive && (walkSimEnabled || localHeadDirtyByEmote))
                        ResetLocalHeadRigRotation();
                }
            }
            (console ?? ActiveConsole)?.ShowToast(isSpiderMode ? $"Spider Mode ON ({BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSpider)})" : "Spider Mode OFF", 1.8f);
        }

        private static void ClearCreatureConflictsForToggle()
        {
            isSpiderMode = false;
            spiderTransitionBlend = 0f;
            hasSpiderLegYaw = false;
            spiderTurnStepPhase = 0f;
            spiderPounceState = 0;
            spiderPounceTimer = 0f;
            spiderWaitForNormalGround = false;
            spiderJumpCharging = false;
            spiderJumpChargeTime = 0f;
            spiderPendingJumpCharge = 0f;
            spiderJumpChargeReadyPlayed = false;
            ResetSpiderSurfaceState();
            isSitting = false;
            isLyingDown = false;
            isSliding = false;
            isFlying = false;
            isFlipping = false;
            CurrentFlipPitchDeg = 0f;
            CurrentFlipRollDeg = 0f;
        }

        public static void ToggleSnakeMode(BananaConsole console = null)
        {
            isSnakeMode = !isSnakeMode;
            if (isSnakeMode)
            {
                isDogMode = false;
                isBirdMode = false;
                ClearCreatureConflictsForToggle();
            }
            (console ?? ActiveConsole)?.ShowToast(isSnakeMode ? $"Snake Mode ON ({BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSnake)})" : "Snake Mode OFF", 1.8f);
        }

        public static void ToggleDogMode(BananaConsole console = null)
        {
            isDogMode = !isDogMode;
            if (isDogMode)
            {
                isSnakeMode = false;
                isBirdMode = false;
                ClearCreatureConflictsForToggle();
            }
            (console ?? ActiveConsole)?.ShowToast(isDogMode ? $"Dog (4-Leg) Mode ON ({BananaKeybinds.GetDisplayLabel(BindAction.WalkSimDog)})" : "Dog Mode OFF", 1.8f);
        }

        public static void ToggleBirdMode(BananaConsole console = null)
        {
            isBirdMode = !isBirdMode;
            if (isBirdMode)
            {
                isSnakeMode = false;
                isDogMode = false;
                birdFlapPhase = 0f;
                ClearCreatureConflictsForToggle();
            }
            (console ?? ActiveConsole)?.ShowToast(isBirdMode ? $"Bird Mode ON ({BananaKeybinds.GetDisplayLabel(BindAction.WalkSimBird)})" : "Bird Mode OFF", 1.8f);
        }
        public static int CurrentGesture { get; private set; }
        public static int CurrentHeadGesture { get; private set; }
        public static float CurrentFlipPitchDeg { get; private set; }
        public static float CurrentFlipRollDeg { get; private set; }
        public static float CurrentWalkPhase { get; private set; }
        public static float CurrentWalkCycleSpeed { get; private set; }
        public static float CurrentYawRateDeg { get; private set; }
        public static bool IsDecelerating { get; private set; }
        public static float CurrentHorizSpeedNorm { get; private set; }
        public static float CurrentMoveDirX { get; private set; }
        public static float CurrentMoveDirZ { get; private set; }
        public static float CurrentBodyPitchDeg { get; private set; }
        public static float CurrentBodyRollDeg { get; private set; }
        public static float CurrentCrouchBlend { get; private set; }
        public static bool CurrentSlideLeftLead => slideLeftLead;
        public static Vector3 CurrentSlideDir => slideDir;
        public static Vector3 CurrentVelocity => (walkSimEnabled || IsPuppetWalkSimActive) ? (horizVelocity + Vector3.up * verticalVelocity) : Vector3.zero;
        public static bool TryGetWalkSimGroundY(out float groundY)
        {
            if (hasWalkSimGroundY)
            {
                groundY = lastWalkSimGroundY;
                return true;
            }
            return QuestFullBodyTracker.TryGetVrChatGroundY(out groundY);
        }

        private static readonly Dictionary<VRRig, RigLegBones> leggyRigs = new Dictionary<VRRig, RigLegBones>();
        private static float nextRigRefreshAt = -10f;

        // Look state
        private static float lookPitchDeg;
        private static bool rmbDragging;
        private static float rmbStartYaw;
        private static float rmbStartPitch;
        private static Vector2 rmbStartMouseNorm;
        private static bool walkSimOwnsCursorLock;
        private static int skipNextMouseDeltaFrames;
        private static bool walkSimFirstPerson;
        private static Camera fpCamera;
        private static bool fpCameraSaved;
        private static float fpSavedFov = 60f;
        private static float fpSavedNearClip = 0.03f;
        private static int fpSavedCullingMask;
        private static bool fpCamSavedDepthValid;
        private static float fpSavedDepth;
        private static readonly List<KeyValuePair<Behaviour, bool>> fpDisabledBehaviours = new List<KeyValuePair<Behaviour, bool>>();
        private static int lastFirstPersonToggleFrame = -1;
        public static bool IsFirstPerson => walkSimFirstPerson;

        // Puppet Ride / WalkSim / Mech 3rd-person camera tracking state (separate from V 1st-person toggle)
        private static Camera puppetTpCamera;
        private static bool puppetCamSaved;
        private static bool puppetCamSavedDepthValid;
        private static float puppetCamSavedDepth;
        private static readonly List<KeyValuePair<Behaviour, bool>> puppetDisabledBehaviours = new List<KeyValuePair<Behaviour, bool>>();
        private static VRRig cachedPuppetTopRig;
        private static int cachedPuppetTopActor;
        private static float nextPuppetRigScanAt = -10f;

        private static bool IsPuppetCameraContext =>
            ActiveBridge != null && ActiveBridge.Mode == 124 && !ActiveBridge.CopyMovement && !ActiveBridge.FreezeBots &&
            (IsPuppetRideActive || IsPuppetWalkSimActive || ActiveBridge.PuppetMechMode);

        public static bool IsPuppetCameraActive => !XRSettings.isDeviceActive && IsPuppetCameraContext && !walkSimFirstPerson;

        // Post-emote head rotation reset state (non-VR PC does not overwrite head rigTarget in VRMap.MapMine)
        private static bool hasDefaultLocalHeadRot;
        private static Quaternion defaultLocalHeadLocalRot = Quaternion.identity;
        private static bool localHeadDirtyByEmote;
        private static bool wasLocalEmotePlaying;
        internal static bool LocalHeadDirtyByEmote => localHeadDirtyByEmote;

        // Locomotion state
        private static Vector3 horizVelocity;
        private static Vector3 prevHorizVelocity;
        private static float prevLookYawDeg;
        private static bool hasPrevLookYaw;
        private static float verticalVelocity;
        private static bool isGrounded;
        private static bool isFlying;
        private static bool isSliding;
        private static bool isSitting;
        private static bool isLyingDown;
        private static bool isFlipping;
        private static float flipTimer;
        private static float flipDuration = 0.58f;
        private static float flipTargetPitchDeg;
        private static float flipTargetRollDeg;
        private static float gestureTimer;
        private static float headGestureTimer;
        private static float prevClapSin;
        private static float slideTimer;
        private static float slideCooldownUntil;
        private static Vector3 slideDir = Vector3.forward;
        private static bool slideLeftLead;
        private static float currentHeightOffset = 0.74f;
        private static float targetBodyPitchDeg;
        private static float targetBodyRollDeg;
        private static float nextStepSfxAt;
        private static float nextSlideSfxAt;
        private static float nextJumpAt;
        private static float jumpBufferUntil = -10f;
        private static float lastGroundedAt = -10f;
        private static Vector3 lastWalkSimRbPos;
        private static bool hasLastWalkSimRbPos;
        private static float jumpLockoutUntil = -10f;
        private static float jumpTakeoffAt = -10f;
        private static float landingSquashTimer;
        private static bool walkWasMoving;
        private static bool walkWasGrounded;
        private static float walkPhase;
        private static float idleBreathPhase;
        private static bool lastPropSent;
        private static bool propDirty;

        // Full-body player emote upper-body stream (received from BotEngine over loopback)
        private static readonly object localEmoteLock = new object();
        private static bool localEmoteActive;
        private static float localEmoteLastAt = -100f;
        private static bool localEmoteAnchorValid;
        private static Vector3 localEmoteAnchorPos;
        private static Vector3 localEmoteAnchorRbPos;
        private static bool localEmoteAnchorRbValid;
        private static Quaternion localEmoteFacingRot = Quaternion.identity;
        private static Vector3 leBodyOff;
        private static Quaternion leBodyRot = Quaternion.identity;
        private static Quaternion leHeadRot = Quaternion.identity;
        private static Vector3 leLHandPos;
        private static Quaternion leLHandRot = Quaternion.identity;
        private static Vector3 leRHandPos;
        private static Quaternion leRHandRot = Quaternion.identity;
        private static bool leHasLegPose;
        private static Vector3 leLLegPos;
        private static Vector3 leRLegPos;
        private static float leLFootPitch;
        private static float leRFootPitch;
        private static float leHipRoll;
        private static float leHipYaw;
        private static bool leFullBodyRot;
        private static bool disabledLocalRigForStreamedEmote;

        // Live 90-144 FPS KyleRobot built-in Fortnite emote legs (0ms IPC)
        private static bool soloEmoteLegsActive;
        private static float soloEmoteLegsLastAt = -100f;
        private static Vector3 soloLLegPos;
        private static Vector3 soloRLegPos;
        private static float soloLFootPitch;
        private static float soloRFootPitch;
        private static float soloHipRoll;
        private static float soloHipYaw;
        private static Quaternion soloUpperRot = Quaternion.identity;
        private static bool soloFullBodyRot;
        private static float soloLegHipsYOffset;
        private static Vector3 soloEmoteAnchorRbPos;
        private static bool soloEmoteAnchorRbValid;

        public static bool IsStreamedLocalEmoteActive
        {
            get
            {
                lock (localEmoteLock)
                    return localEmoteActive && (Time.realtimeSinceStartup - localEmoteLastAt) < 0.6f;
            }
        }

        public static bool IsLocalEmotePlaying
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                lock (localEmoteLock)
                    return (localEmoteActive && (now - localEmoteLastAt) < 0.6f)
                        || (soloEmoteLegsActive && (now - soloEmoteLegsLastAt) < 0.6f);
            }
        }
        public static Quaternion LocalEmoteBodyRot { get; private set; } = Quaternion.identity;
        public static Quaternion LocalEmoteHeadRot { get; private set; } = Quaternion.identity;
        public static bool HasLocalEmoteRigRot { get; private set; }

        public static void SetLocalEmoteFrame(
            Vector3 bodyOff, Quaternion bodyRot, Quaternion headRot,
            Vector3 lPos, Quaternion lRot, Vector3 rPos, Quaternion rRot,
            bool hasLegPose = false, Vector3 lLegPos = default, Vector3 rLegPos = default,
            float lFootPitch = 0f, float rFootPitch = 0f, float hipRoll = 0f, float hipYaw = 0f,
            bool fullBodyRot = false)
        {
            lock (localEmoteLock)
            {
                leBodyOff = bodyOff;
                leBodyRot = bodyRot;
                leHeadRot = headRot;
                leLHandPos = lPos;
                leLHandRot = lRot;
                leRHandPos = rPos;
                leRHandRot = rRot;
                leHasLegPose = hasLegPose;
                leLLegPos = lLegPos;
                leRLegPos = rLegPos;
                leLFootPitch = lFootPitch;
                leRFootPitch = rFootPitch;
                leHipRoll = hipRoll;
                leHipYaw = hipYaw;
                leFullBodyRot = fullBodyRot;
                localEmoteActive = true;
                localEmoteLastAt = Time.realtimeSinceStartup;
            }
        }

        public static void SetLocalSoloEmoteLegs(Vector3 lLegPos, Vector3 rLegPos, float lFootPitch, float rFootPitch, float hipRoll, float hipYaw)
        {
            Quaternion upper = VRRig.LocalRig != null ? VRRig.LocalRig.transform.rotation : Quaternion.identity;
            SetLocalSoloEmoteLegs(lLegPos, rLegPos, lFootPitch, rFootPitch, hipRoll, hipYaw, upper, false, 0f);
        }

        public static void SetLocalSoloEmoteLegs(Vector3 lLegPos, Vector3 rLegPos, float lFootPitch, float rFootPitch, float hipRoll, float hipYaw, Quaternion upperRot, bool fullBodyRot = false, float legHipsYOffset = 0f)
        {
            lock (localEmoteLock)
            {
                soloLLegPos = lLegPos;
                soloRLegPos = rLegPos;
                soloLFootPitch = lFootPitch;
                soloRFootPitch = rFootPitch;
                soloHipRoll = hipRoll;
                soloHipYaw = hipYaw;
                soloUpperRot = (upperRot.x * upperRot.x + upperRot.y * upperRot.y + upperRot.z * upperRot.z + upperRot.w * upperRot.w) > 0.1f
                    ? Quaternion.Normalize(upperRot)
                    : Quaternion.identity;
                soloFullBodyRot = fullBodyRot;
                soloLegHipsYOffset = legHipsYOffset;
                soloEmoteLegsActive = true;
                soloEmoteLegsLastAt = Time.realtimeSinceStartup;
            }
        }

        internal static void FreezeWalkSimBodyForSoloEmote(bool start)
        {
            if (!WalkSimLegsEnabled)
            {
                soloEmoteAnchorRbValid = false;
                return;
            }
            try
            {
                var player = GTPlayer.Instance;
                Rigidbody rb = player != null ? player.playerRigidBody : null;
                if (rb == null) return;
                if (start || !soloEmoteAnchorRbValid)
                {
                    soloEmoteAnchorRbPos = rb.transform.position;
                    soloEmoteAnchorRbValid = true;
                }
                rb.linearVelocity = Vector3.zero;
                rb.transform.position = soloEmoteAnchorRbPos;
            }
            catch { }
        }

        public static void ClearLocalSoloEmoteLegs()
        {
            lock (localEmoteLock)
            {
                soloEmoteLegsActive = false;
                soloFullBodyRot = false;
                soloLegHipsYOffset = 0f;
            }
            soloEmoteAnchorRbValid = false;
        }

        public static void ClearLocalEmoteFrame()
        {
            lock (localEmoteLock)
            {
                localEmoteActive = false;
                localEmoteAnchorValid = false;
                localEmoteAnchorRbValid = false;
                leHasLegPose = false;
                leFullBodyRot = false;
                HasLocalEmoteRigRot = false;
                LocalEmoteBodyRot = Quaternion.identity;
                LocalEmoteHeadRot = Quaternion.identity;
            }
            if (disabledLocalRigForStreamedEmote)
            {
                disabledLocalRigForStreamedEmote = false;
                try
                {
                    if (VRRig.LocalRig != null)
                        VRRig.LocalRig.enabled = true;
                }
                catch { }
            }
            ResetLocalHeadRigRotation();
        }

        public static void CaptureDefaultLocalHeadRot()
        {
            if (hasDefaultLocalHeadRot) return;
            try
            {
                if (VRRig.LocalRig != null && VRRig.LocalRig.head != null && VRRig.LocalRig.head.rigTarget != null)
                {
                    defaultLocalHeadLocalRot = VRRig.LocalRig.head.rigTarget.localRotation;
                    hasDefaultLocalHeadRot = true;
                }
            }
            catch { }
        }

        public static void MarkLocalHeadDirtyByEmote()
        {
            CaptureDefaultLocalHeadRot();
            localHeadDirtyByEmote = true;
        }

        public static void ResetLocalHeadRigRotation()
        {
            try
            {
                if (VRRig.LocalRig != null && VRRig.LocalRig.head != null && VRRig.LocalRig.head.rigTarget != null)
                {
                    VRRig.LocalRig.head.rigTarget.localRotation = hasDefaultLocalHeadRot
                        ? defaultLocalHeadLocalRot
                        : Quaternion.identity;
                }
                var parent = GetLookParent();
                if (parent != null)
                {
                    Vector3 e = parent.eulerAngles;
                    float p = e.x > 180f ? e.x - 360f : e.x;
                    parent.rotation = Quaternion.Euler(Mathf.Clamp(p, -75f, 75f), e.y, 0f);
                }
                localHeadDirtyByEmote = false;
            }
            catch { }
        }

        private sealed class WalkLimb
        {
            public bool Left;
            public bool Planted = true;
            public float PhaseOffset;
            public float SwingT;
            public Vector3 LiftPoint;
            public Vector3 PlantPoint;
            public Vector3 PlantNormal = Vector3.up;
            public Vector3 Travel;
            public Vector3 Position;
            public bool Placed;
        }

        private static readonly WalkLimb leftFoot = new WalkLimb { Left = true, PhaseOffset = 0f };
        private static readonly WalkLimb rightFoot = new WalkLimb { Left = false, PhaseOffset = 0.5f };

        private sealed class RigLegBones
        {
            private readonly Transform leftShoulder;
            private readonly Transform rightShoulder;
            private readonly Transform leftLowerArm;
            private readonly Transform rightLowerArm;
            private readonly Transform leftHand;
            private readonly Transform rightHand;
            private readonly float originalLeftY;
            private readonly float originalRightY;

            private RigLegBones(GorillaIK ik)
            {
                leftShoulder = ik.leftUpperArm.parent;
                rightShoulder = ik.rightUpperArm.parent;
                leftLowerArm = ik.leftLowerArm;
                rightLowerArm = ik.rightLowerArm;
                leftHand = ik.leftHand;
                rightHand = ik.rightHand;
                originalLeftY = leftShoulder.localPosition.y;
                originalRightY = rightShoulder.localPosition.y;
            }

            public static bool TryCreate(VRRig rig, out RigLegBones bones)
            {
                bones = null;
                if (!rig || !rig.TryGetComponent(out GorillaIK ik)) return false;
                if (!ik.leftUpperArm || !ik.rightUpperArm ||
                    !ik.leftLowerArm || !ik.rightLowerArm ||
                    !ik.leftHand || !ik.rightHand ||
                    !ik.leftUpperArm.parent || !ik.rightUpperArm.parent)
                    return false;
                bones = new RigLegBones(ik);
                return true;
            }

            public void Apply()
            {
                SetLocalY(leftShoulder, originalLeftY + ShoulderOffset);
                SetLocalY(rightShoulder, originalRightY + ShoulderOffset);
            }

            public void Restore()
            {
                SetLocalY(leftShoulder, originalLeftY);
                SetLocalY(rightShoulder, originalRightY);
            }

            public void AlignHands()
            {
                Vector3 off = Vector3.up * ForearmLength;
                if (leftLowerArm && leftHand)
                    leftHand.position = leftLowerArm.TransformPoint(off);
                if (rightLowerArm && rightHand)
                    rightHand.position = rightLowerArm.TransformPoint(off);
            }

            private static void SetLocalY(Transform t, float y)
            {
                if (!t) return;
                Vector3 lp = t.localPosition;
                lp.y = y;
                t.localPosition = lp;
            }
        }

        public static void EnsurePatched()
        {
            if (!preCullHooked)
            {
                preCullHooked = true;
                try { Camera.onPreCull += OnCameraPreCull; } catch { }
                try { RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering; } catch { }
            }
            if (patched) return;
            patched = true;
            try
            {
                harmony = new Harmony("com.bananabot.yellowbotmenu.legswalksim");
            }
            catch { return; }
            try { harmony.CreateClassProcessor(typeof(LegsNotArmsIkPatch)).Patch(); }
            catch (Exception ex) { UnityEngine.Debug.LogError($"[BananaLegsWalkSim] Patch LegsNotArmsIkPatch failed: {ex}"); }
            try { harmony.CreateClassProcessor(typeof(LegsWalkSimSlideTiltPatch)).Patch(); }
            catch (Exception ex) { UnityEngine.Debug.LogError($"[BananaLegsWalkSim] Patch LegsWalkSimSlideTiltPatch failed: {ex}"); }
            try { harmony.CreateClassProcessor(typeof(LegsWriteSyncPatch)).Patch(); }
            catch (Exception ex) { UnityEngine.Debug.LogError($"[BananaLegsWalkSim] Patch LegsWriteSyncPatch failed: {ex}"); }
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            OnCameraPreCull(cam);
        }

        private static void OnCameraPreCull(Camera cam)
        {
            if (XRSettings.isDeviceActive) return;
            if (walkSimFirstPerson)
                UpdateFirstPersonCameraTransform();
            else if (IsPuppetCameraContext)
                UpdatePuppetThirdPersonCamera();
            else if (puppetCamSaved)
                RestorePuppetThirdPersonCamera();
        }

        private static void LateUpdateCamera()
        {
            UpdatePuppetFirstPersonHeadHide();
            if (XRSettings.isDeviceActive) return;
            if (walkSimFirstPerson)
                UpdateFirstPersonCameraTransform();
            else if (IsPuppetCameraContext)
                UpdatePuppetThirdPersonCamera();
            else if (puppetCamSaved)
                RestorePuppetThirdPersonCamera();
        }

        public static void SetLegsNotArms(bool enable)
        {
            hasPendingSavedLegs = false;
            if (legsStandaloneEnabled == enable) return;
            legsStandaloneEnabled = enable;
            propDirty = true;
            if (IsAnyLegsActive)
            {
                EnsurePatched();
                SyncNetworkProperty(true);
                RefreshAllRigs();
            }
            else
            {
                SyncNetworkProperty(false);
                RestoreAllRigs();
            }
        }

        public static void SetNetworkedWalkSimLegs(bool enable)
        {
            hasPendingSavedLegs = false;
            if (enable)
            {
                botLegsWalkSimRequested = false;
                usingBotLegs = false;
            }
            SetWalkSimLegs(enable);
        }

        public static void SetBotLegsWalkSim(bool enable)
        {
            hasPendingSavedLegs = false;
            botLegsWalkSimRequested = enable;
            if (enable)
            {
                usingBotLegs = true;
                currentHeightOffset = 0.94f;
                SyncNetworkProperty(legsStandaloneEnabled);
            }
            SetWalkSimLegs(enable);
        }

        public static void SetPuppetWalkSim(bool enable, BananaConsole console = null)
        {
            hasPendingSavedLegs = false;
            if (enable)
            {
                if (walkSimEnabled)
                    SetWalkSimLegs(false);
                if (ActiveBridge != null)
                {
                    if (ActiveBridge.NemesisPuppetRide || puppetRideWasActive)
                    {
                        ActiveBridge.NemesisPuppetRide = false;
                        SetLocalRecorderMutedForPuppet(false);
                        RestorePuppetFirstPersonHeadHide();
                        RestorePuppetThirdPersonCamera();
                        if (puppetRideWasActive)
                        {
                            puppetRideWasActive = false;
                            ReturnPlayerToParkedPose();
                        }
                    }
                    ActiveBridge.TargetMode = 0;
                    ActiveBridge.FormationControlMode = 0;
                    ActiveBridge.Mode = 124;
                }
                puppetWalkSimEnabled = true;
                InitializeWalkSimState(skipLookParent: true);
                ResetPuppetWalkSimAnchorToPlayer();
                ActiveBridge?.PushStateImmediate();
                (console ?? ActiveConsole)?.ShowToast("Puppet WalkSim + Spider ON (WASD, Arrows/RMB turn, I=Spider — VR Free)", 2.4f);
            }
            else
            {
                if (!puppetWalkSimEnabled) return;
                puppetWalkSimEnabled = false;
                puppetWsInitialized = false;
                puppetRmbDragging = false;
                if (!walkSimEnabled)
                    ResetWalkSimPose(skipLookParent: true);
                ActiveBridge?.PushStateImmediate();
                if (console != null)
                    console.ShowToast("Puppet WalkSim OFF", 1.8f);
            }
        }

        private static void ResetPuppetWalkSimAnchorToPlayer()
        {
            var player = GTPlayer.Instance;
            var rig = VRRig.LocalRig;
            float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
            Vector3 basePos = (player != null && player.bodyCollider != null)
                ? player.bodyCollider.transform.position
                : (rig != null ? rig.transform.position : Vector3.zero);
            Vector3 fwd = rig != null ? GetWalkSimForward(rig) : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            float standHeight = (1.18f + (LegTorsoGap - 0.34f) - LegKneeBend * 0.6f) * scale;
            Vector3 spawnPos = basePos + fwd * (1.5f * scale);
            LayerMask layers = player != null ? player.locomotionEnabledLayers : (LayerMask)(~0);
            if (Physics.Raycast(spawnPos + Vector3.up * (1.2f * scale), Vector3.down, out RaycastHit hit, 5.0f * scale, layers, QueryTriggerInteraction.Ignore))
            {
                spawnPos.y = hit.point.y + standHeight;
                lastWalkSimGroundY = hit.point.y;
                hasWalkSimGroundY = true;
            }
            else
            {
                spawnPos.y = basePos.y + standHeight * 0.35f;
            }
            puppetWsPos = spawnPos;
            puppetWsYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            puppetWsPitch = 0f;
            puppetWsInitialized = true;
            puppetRmbDragging = false;
            lastPuppetWsRoom = PhotonNetwork.InRoom ? (PhotonNetwork.CurrentRoom?.Name ?? "") : "";
        }

        private static void UpdatePuppetWalkSimLook(Keyboard kb, Mouse mouse, float dt, bool allowMouseDrag)
        {
            float turnSpeed = 165f;
            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed) puppetWsYaw -= turnSpeed * dt;
                if (kb.rightArrowKey.isPressed) puppetWsYaw += turnSpeed * dt;
                if (kb.upArrowKey.isPressed) puppetWsPitch -= turnSpeed * dt;
                if (kb.downArrowKey.isPressed) puppetWsPitch += turnSpeed * dt;
            }
            if (allowMouseDrag && mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 mNorm = new Vector2(
                    mouse.position.ReadValue().x / Mathf.Max(1f, Screen.width),
                    mouse.position.ReadValue().y / Mathf.Max(1f, Screen.height));
                if (!puppetRmbDragging)
                {
                    puppetRmbDragging = true;
                    puppetRmbStartYaw = puppetWsYaw;
                    puppetRmbStartPitch = puppetWsPitch;
                    puppetRmbStartMouseNorm = mNorm;
                }
                puppetWsYaw = puppetRmbStartYaw + (mNorm.x - puppetRmbStartMouseNorm.x) * 360f * 1.25f;
                puppetWsPitch = puppetRmbStartPitch - (mNorm.y - puppetRmbStartMouseNorm.y) * 360f * 1.0f;
            }
            else
            {
                puppetRmbDragging = false;
            }
            puppetWsPitch = Mathf.Clamp(puppetWsPitch, -75f, 75f);
        }

        public static void SetWalkSimLegs(bool enable)
        {
            hasPendingSavedLegs = false;
            if (walkSimEnabled == enable) return;
            if (enable)
            {
                if (puppetWalkSimEnabled)
                {
                    puppetWalkSimEnabled = false;
                    puppetWsInitialized = false;
                    puppetRmbDragging = false;
                }
                walkSimEnabled = true;
                EnsurePatched();
                SyncNetworkProperty(IsAnyLegsActive);
                RefreshAllRigs();
                InitializeWalkSimState();
            }
            else
            {
                walkSimEnabled = false;
                botLegsWalkSimRequested = false;
                ResetWalkSimPose();
                SyncNetworkProperty(IsAnyLegsActive);
                if (!IsAnyLegsActive)
                    RestoreAllRigs();
                else
                    RefreshAllRigs();
            }
            propDirty = true;
        }

        public static void Dispose()
        {
            walkSimEnabled = false;
            puppetWalkSimEnabled = false;
            puppetWsInitialized = false;
            puppetRmbDragging = false;
            lastPuppetWsRoom = "";
            legsStandaloneEnabled = false;
            botLegsWalkSimRequested = false;
            usingBotLegs = false;
            lastPropRoomName = "";
            ActiveLegBotActorNr = 0;
            hasWalkSimGroundY = false;
            if (preCullHooked)
            {
                preCullHooked = false;
                try { Camera.onPreCull -= OnCameraPreCull; } catch { }
                try { RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering; } catch { }
            }
            ResetWalkSimPose();
            ClearLocalEmoteFrame();
            ClearLocalSoloEmoteLegs();
            SetLocalRecorderMutedForPuppet(false);
            puppetRideWasActive = false;
            hasPuppetParkedPose = false;
            HasLivePuppetPose = false;
            RestorePuppetFirstPersonHeadHide();
            SyncNetworkProperty(false);
            RestoreAllRigs();
            QuestFullBodyTracker.Dispose();
        }

        private static void InitializeWalkSimState(bool skipLookParent = false)
        {
            horizVelocity = Vector3.zero;
            verticalVelocity = 0f;
            isGrounded = false;
            isFlying = false;
            isSliding = false;
            isSitting = false;
            isLyingDown = false;
            isFlipping = false;
            flipTimer = 0f;
            flipTargetPitchDeg = 0f;
            flipTargetRollDeg = 0f;
            gestureTimer = 0f;
            headGestureTimer = 0f;
            prevClapSin = 0f;
            CurrentGesture = WalkSimGesture.None;
            CurrentHeadGesture = WalkSimHeadGesture.None;
            CurrentFlipPitchDeg = 0f;
            CurrentFlipRollDeg = 0f;
            currentHeightOffset = usingBotLegs ? 0.94f : 0.74f;
            slideTimer = 0f;
            rmbDragging = false;
            walkWasMoving = false;
            walkWasGrounded = false;
            jumpBufferUntil = -10f;
            lastGroundedAt = -10f;
            hasLastWalkSimRbPos = false;
            jumpLockoutUntil = -10f;
            jumpTakeoffAt = -10f;
            landingSquashTimer = 0f;
            leftFoot.Placed = false;
            rightFoot.Placed = false;
            leftFoot.Planted = true;
            rightFoot.Planted = true;
            hasWalkSimGroundY = false;
            ResetSpiderSurfaceState();
            CurrentAnimState = WalkSimAnimState.Idle;
            CurrentWalkPhase = 0f;
            CurrentHorizSpeedNorm = 0f;
            CurrentMoveDirX = 0f;
            CurrentMoveDirZ = 0f;
            CurrentBodyPitchDeg = 0f;
            CurrentBodyRollDeg = 0f;
            CurrentCrouchBlend = 0f;
            targetBodyPitchDeg = 0f;
            targetBodyRollDeg = 0f;
            if (!skipLookParent)
            {
                try
                {
                    var parent = GetLookParent();
                    if (parent != null)
                    {
                        float p = parent.eulerAngles.x;
                        lookPitchDeg = p > 180f ? p - 360f : p;
                    }
                }
                catch { }
            }
        }

        private static void ResetWalkSimPose(bool skipLookParent = false)
        {
            CurrentAnimState = WalkSimAnimState.Off;
            CurrentWalkPhase = 0f;
            CurrentWalkCycleSpeed = 0f;
            CurrentYawRateDeg = 0f;
            IsDecelerating = false;
            CurrentHorizSpeedNorm = 0f;
            CurrentBodyPitchDeg = 0f;
            CurrentBodyRollDeg = 0f;
            CurrentCrouchBlend = 0f;
            targetBodyPitchDeg = 0f;
            targetBodyRollDeg = 0f;
            isSliding = false;
            isSitting = false;
            isLyingDown = false;
            isFlipping = false;
            flipTimer = 0f;
            flipTargetPitchDeg = 0f;
            flipTargetRollDeg = 0f;
            gestureTimer = 0f;
            headGestureTimer = 0f;
            prevClapSin = 0f;
            CurrentGesture = WalkSimGesture.None;
            CurrentHeadGesture = WalkSimHeadGesture.None;
            CurrentFlipPitchDeg = 0f;
            CurrentFlipRollDeg = 0f;
            isFlying = false;
            isSpiderMode = false;
            isSnakeMode = false;
            isDogMode = false;
            isBirdMode = false;
            birdFlapPhase = 0f;
            spiderTransitionBlend = 0f;
            rmbDragging = false;
            horizVelocity = Vector3.zero;
            prevHorizVelocity = Vector3.zero;
            hasPrevLookYaw = false;
            verticalVelocity = 0f;
            jumpBufferUntil = -10f;
            lastGroundedAt = -10f;
            hasLastWalkSimRbPos = false;
            jumpLockoutUntil = -10f;
            jumpTakeoffAt = -10f;
            landingSquashTimer = 0f;
            walkWasMoving = false;
            walkWasGrounded = false;
            leftFoot.Placed = false;
            rightFoot.Placed = false;
            hasWalkSimGroundY = false;
            ResetSpiderSurfaceState();
            if (!skipLookParent)
            {
                lastFirstPersonToggleFrame = -1;
                SetFirstPersonView(false);
                RestorePuppetThirdPersonCamera();
                if (walkSimOwnsCursorLock)
                {
                    try
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    catch { }
                    walkSimOwnsCursorLock = false;
                    skipNextMouseDeltaFrames = 0;
                }
                try
                {
                    var parent = GetLookParent();
                    if (parent != null)
                        parent.rotation = Quaternion.Euler(0f, parent.eulerAngles.y, 0f);
                }
                catch { }
            }
        }

        private static void UpdateWalkSimCursorLock(bool unlockMouse)
        {
            bool isPc = !XRSettings.isDeviceActive;
            try
            {
                if (walkSimEnabled && isPc && !unlockMouse && Application.isFocused)
                {
                    if (!walkSimOwnsCursorLock || Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                        walkSimOwnsCursorLock = true;
                        skipNextMouseDeltaFrames = 2;
                    }
                }
                else
                {
                    if (walkSimOwnsCursorLock)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                        walkSimOwnsCursorLock = false;
                        skipNextMouseDeltaFrames = 0;
                    }
                    else if (walkSimEnabled && isPc && unlockMouse && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                }
            }
            catch { }
        }

        public static void SetFirstPersonViewPublic(bool enable) => SetFirstPersonView(enable);

        private static void SetFirstPersonView(bool enable)
        {
            walkSimFirstPerson = enable;
            try
            {
                if (enable)
                {
                    RestorePuppetThirdPersonCamera();
                    var gt = GorillaTagger.Instance;
                    if (gt == null || gt.thirdPersonCamera == null) return;
                    if (!gt.thirdPersonCamera.activeSelf)
                        gt.thirdPersonCamera.SetActive(true);
                    Camera tpCam = gt.thirdPersonCamera.GetComponentInChildren<Camera>(true);
                    if (tpCam == null) return;

                    if (!fpCameraSaved || fpCamera != tpCam)
                    {
                        if (fpCameraSaved)
                        {
                            if (fpCamera != null)
                            {
                                fpCamera.fieldOfView = fpSavedFov;
                                fpCamera.nearClipPlane = fpSavedNearClip;
                                fpCamera.cullingMask = fpSavedCullingMask;
                            }
                            for (int i = 0; i < fpDisabledBehaviours.Count; i++)
                            {
                                var kv = fpDisabledBehaviours[i];
                                if (kv.Key != null) kv.Key.enabled = kv.Value;
                            }
                            fpDisabledBehaviours.Clear();
                            fpCameraSaved = false;
                            fpCamera = null;
                        }

                        fpCamera = tpCam;
                        fpSavedFov = tpCam.fieldOfView;
                        fpSavedNearClip = tpCam.nearClipPlane;
                        fpSavedCullingMask = tpCam.cullingMask;
                        fpSavedDepth = tpCam.depth;
                        fpCamSavedDepthValid = true;
                        fpCameraSaved = true;

                        DisableFollowBehavioursOn(gt.thirdPersonCamera, fpDisabledBehaviours);
                    }

                    tpCam.enabled = true;
                    Camera mainCam = gt.mainCamera != null ? gt.mainCamera.GetComponent<Camera>() : Camera.main;
                    float mainDepth = mainCam != null ? mainCam.depth : 0f;
                    tpCam.depth = Mathf.Max(fpSavedDepth, mainDepth + 2f);
                    tpCam.fieldOfView = 90f;
                    tpCam.nearClipPlane = 0.08f;
                    int mirrorLayer = LayerMask.NameToLayer("MirrorOnly");
                    if (mirrorLayer >= 0)
                        tpCam.cullingMask = fpSavedCullingMask & ~(1 << mirrorLayer);
                    UpdateFirstPersonCameraTransform();
                }
                else if (fpCameraSaved)
                {
                    if (fpCamera != null)
                    {
                        fpCamera.fieldOfView = fpSavedFov;
                        fpCamera.nearClipPlane = fpSavedNearClip;
                        fpCamera.cullingMask = fpSavedCullingMask;
                        if (fpCamSavedDepthValid) fpCamera.depth = fpSavedDepth;
                    }
                    fpCamSavedDepthValid = false;
                    for (int i = 0; i < fpDisabledBehaviours.Count; i++)
                    {
                        var kv = fpDisabledBehaviours[i];
                        if (kv.Key != null) kv.Key.enabled = kv.Value;
                    }
                    fpDisabledBehaviours.Clear();
                    fpCameraSaved = false;
                    fpCamera = null;
                    if (!XRSettings.isDeviceActive && IsPuppetCameraContext)
                        UpdatePuppetThirdPersonCamera();
                }
            }
            catch { }
        }

        private static void DisableFollowBehavioursOn(GameObject targetGo, List<KeyValuePair<Behaviour, bool>> store)
        {
            if (targetGo == null) return;
            var seen = new HashSet<Behaviour>();
            for (int i = 0; i < store.Count; i++)
                if (store[i].Key != null) seen.Add(store[i].Key);

            Behaviour[] childBehaviours = targetGo.GetComponentsInChildren<Behaviour>(true);
            for (int i = 0; i < childBehaviours.Length; i++)
            {
                Behaviour b = childBehaviours[i];
                if (b == null || b is Camera || seen.Contains(b)) continue;
                string tName = b.GetType().Name;
                if (tName.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tName.IndexOf("GorillaCameraFollow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    seen.Add(b);
                    store.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                    b.enabled = false;
                }
            }
            Behaviour[] parentBehaviours = targetGo.GetComponentsInParent<Behaviour>(true);
            for (int i = 0; i < parentBehaviours.Length; i++)
            {
                Behaviour b = parentBehaviours[i];
                if (b == null || b is Camera || seen.Contains(b)) continue;
                string tName = b.GetType().Name;
                if (tName.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tName.IndexOf("GorillaCameraFollow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    seen.Add(b);
                    store.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                    b.enabled = false;
                }
            }
        }

        private static void RestorePuppetThirdPersonCamera()
        {
            if (!puppetCamSaved) return;
            try
            {
                if (puppetTpCamera != null && puppetCamSavedDepthValid)
                    puppetTpCamera.depth = puppetCamSavedDepth;
                for (int i = 0; i < puppetDisabledBehaviours.Count; i++)
                {
                    var kv = puppetDisabledBehaviours[i];
                    if (kv.Key != null) kv.Key.enabled = kv.Value;
                }
            }
            catch { }
            puppetDisabledBehaviours.Clear();
            puppetCamSavedDepthValid = false;
            puppetCamSaved = false;
            puppetTpCamera = null;
        }

        private static VRRig ResolvePuppetTopBotRig()
        {
            int actor = ActiveBridge != null ? ActiveBridge.GetFirstActiveBotActorNumber() : 0;
            if (actor <= 0)
            {
                cachedPuppetTopRig = null;
                cachedPuppetTopActor = 0;
                return null;
            }
            if (cachedPuppetTopRig != null && cachedPuppetTopActor == actor &&
                cachedPuppetTopRig.Creator != null && cachedPuppetTopRig.Creator.ActorNumber == actor &&
                !cachedPuppetTopRig.isOfflineVRRig && cachedPuppetTopRig != VRRig.LocalRig)
            {
                return cachedPuppetTopRig;
            }
            if (Time.realtimeSinceStartup < nextPuppetRigScanAt)
                return null;
            nextPuppetRigScanAt = Time.realtimeSinceStartup + 0.5f;
            cachedPuppetTopRig = null;
            cachedPuppetTopActor = actor;
            try
            {
                var activeRigs = VRRigCache.ActiveRigs;
                if (activeRigs != null)
                {
                    for (int i = 0; i < activeRigs.Count; i++)
                    {
                        VRRig r = activeRigs[i];
                        if (r == null || r.isOfflineVRRig || r == VRRig.LocalRig) continue;
                        if (r.Creator != null && r.Creator.ActorNumber == actor)
                        {
                            cachedPuppetTopRig = r;
                            return r;
                        }
                    }
                }
                VRRig[] rigs = UnityEngine.Object.FindObjectsByType<VRRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < rigs.Length; i++)
                {
                    VRRig r = rigs[i];
                    if (r == null || r.isOfflineVRRig || r == VRRig.LocalRig) continue;
                    if (r.Creator != null && r.Creator.ActorNumber == actor)
                    {
                        cachedPuppetTopRig = r;
                        return r;
                    }
                }
            }
            catch { }
            return null;
        }

        private static bool TryGetTopBotEyePose(float scale, Vector3 lookFwd, out Vector3 eyePos)
        {
            eyePos = Vector3.zero;
            Vector3 fwd = lookFwd.sqrMagnitude > 0.0001f ? lookFwd.normalized : Vector3.forward;
            VRRig puppetRig = ResolvePuppetTopBotRig();
            if (puppetRig != null)
            {
                Transform headTf = (puppetRig.head != null && puppetRig.head.rigTarget != null)
                    ? puppetRig.head.rigTarget
                    : (puppetRig.headMesh != null ? puppetRig.headMesh.transform : null);
                if (headTf != null)
                    eyePos = headTf.position + Vector3.up * (0.04f * scale) + fwd * (0.08f * scale);
                else
                    eyePos = puppetRig.transform.position + Vector3.up * (0.28f * scale) + fwd * (0.12f * scale);
                return true;
            }
            if (IsPuppetCameraContext)
            {
                Vector3 anchor = IsPuppetWalkSimActive ? puppetWsPos : GetPuppetPilotPosition();
                float eyeUp = (ActiveBridge != null && ActiveBridge.PuppetMechMode ? 0.56f : 0.24f) * scale;
                eyePos = anchor + Vector3.up * eyeUp + fwd * (0.10f * scale);
                return true;
            }
            return false;
        }

        private static void UpdatePuppetThirdPersonCamera()
        {
            if (XRSettings.isDeviceActive || !IsPuppetCameraContext || walkSimFirstPerson)
            {
                RestorePuppetThirdPersonCamera();
                return;
            }
            try
            {
                var gt = GorillaTagger.Instance;
                if (gt == null || gt.thirdPersonCamera == null) return;
                if (!gt.thirdPersonCamera.activeSelf)
                    gt.thirdPersonCamera.SetActive(true);
                Camera tpCam = (puppetCamSaved && puppetTpCamera != null)
                    ? puppetTpCamera
                    : gt.thirdPersonCamera.GetComponentInChildren<Camera>(true);
                if (tpCam == null) return;
                tpCam.enabled = true;

                if (!puppetCamSaved || puppetTpCamera != tpCam)
                {
                    RestorePuppetThirdPersonCamera();
                    puppetTpCamera = tpCam;
                    puppetCamSavedDepth = tpCam.depth;
                    puppetCamSavedDepthValid = true;
                    puppetCamSaved = true;
                    DisableFollowBehavioursOn(gt.thirdPersonCamera, puppetDisabledBehaviours);
                }
                for (int i = 0; i < puppetDisabledBehaviours.Count; i++)
                {
                    var b = puppetDisabledBehaviours[i].Key;
                    if (b != null && b.enabled) b.enabled = false;
                }
                Camera mainCam = gt.mainCamera != null ? gt.mainCamera.GetComponent<Camera>() : Camera.main;
                float mainDepth = mainCam != null ? mainCam.depth : 0f;
                tpCam.depth = Mathf.Max(puppetCamSavedDepth, mainDepth + 2f);

                var player = GTPlayer.Instance;
                float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
                VRRig puppetRig = ResolvePuppetTopBotRig();
                Vector3 anchor = puppetRig != null
                    ? puppetRig.transform.position
                    : (IsPuppetWalkSimActive ? puppetWsPos : GetPuppetPilotPosition());
                bool mechCam = ActiveBridge != null && ActiveBridge.PuppetMechMode;
                Vector3 target = mechCam
                    ? (anchor - Vector3.up * (0.22f * scale))
                    : (anchor + Vector3.up * (0.18f * scale));
                if (hasWalkSimGroundY)
                    target.y = Mathf.Max(target.y, lastWalkSimGroundY + (mechCam ? 0.85f : 0.62f) * scale);

                Transform lookParent = GetLookParent();
                Vector3 lookFwd = IsPuppetWalkSimActive
                    ? (Quaternion.Euler(puppetWsPitch, puppetWsYaw, 0f) * Vector3.forward)
                    : (lookParent != null ? lookParent.forward : GetWalkSimForward(VRRig.LocalRig));
                if (lookFwd.sqrMagnitude < 0.001f) lookFwd = Vector3.forward;
                lookFwd.Normalize();

                float dist = (mechCam ? 3.15f : 2.25f) * scale;
                float upOff = (mechCam ? 0.30f : 0.38f) * scale;
                float minWallDist = (mechCam ? 1.15f : 0.95f) * scale;
                Vector3 desiredCam = target - lookFwd * dist + Vector3.up * upOff;
                Vector3 toCam = desiredCam - target;
                float toCamDist = toCam.magnitude;
                if (player != null && toCamDist > 0.1f)
                {
                    if (Physics.SphereCast(target, 0.12f * scale, toCam / toCamDist, out RaycastHit hit, toCamDist, player.locomotionEnabledLayers, QueryTriggerInteraction.Ignore))
                    {
                        desiredCam = target + (toCam / toCamDist) * Mathf.Max(minWallDist, hit.distance - 0.10f * scale);
                    }
                }
                if (hasWalkSimGroundY)
                    desiredCam.y = Mathf.Max(desiredCam.y, lastWalkSimGroundY + 0.28f * scale);
                Vector3 lookDir = target - desiredCam;
                if (lookDir.sqrMagnitude > 0.001f)
                    tpCam.transform.SetPositionAndRotation(desiredCam, Quaternion.LookRotation(lookDir.normalized, Vector3.up));
                else
                    tpCam.transform.position = desiredCam;
            }
            catch { }
        }

        private static void UpdateFirstPersonCameraTransform()
        {
            if (!walkSimFirstPerson || !fpCameraSaved || fpCamera == null) return;
            try
            {
                fpCamera.enabled = true;
                for (int i = 0; i < fpDisabledBehaviours.Count; i++)
                {
                    var b = fpDisabledBehaviours[i].Key;
                    if (b != null && b.enabled) b.enabled = false;
                }

                var gt = GorillaTagger.Instance;
                var player = GTPlayer.Instance;
                float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
                Transform lookParent = GetLookParent();
                Quaternion headRot = IsPuppetWalkSimActive
                    ? Quaternion.Euler(puppetWsPitch, puppetWsYaw, 0f)
                    : (lookParent != null
                        ? lookParent.rotation
                        : ((gt != null && gt.headCollider != null) ? gt.headCollider.transform.rotation : fpCamera.transform.rotation));
                Vector3 lookFwd = headRot * Vector3.forward;

                Vector3 headPos = fpCamera.transform.position;
                bool hasPos = false;
                if (IsPuppetCameraContext && TryGetTopBotEyePose(scale, lookFwd, out Vector3 botEyePos))
                {
                    headPos = botEyePos;
                    hasPos = true;
                }
                if (!hasPos && gt != null && gt.headCollider != null)
                {
                    headPos = gt.headCollider.transform.position;
                    hasPos = true;
                }
                else if (!hasPos && player != null && player.headCollider != null)
                {
                    headPos = player.headCollider.transform.position;
                    hasPos = true;
                }
                else if (!hasPos && gt != null && gt.mainCamera != null)
                {
                    headPos = gt.mainCamera.transform.position;
                    hasPos = true;
                }

                if (hasPos)
                    fpCamera.transform.SetPositionAndRotation(headPos, headRot);
                else
                    fpCamera.transform.rotation = headRot;
            }
            catch { }
        }

        private static void HandleFirstPersonToggleInput(bool suppressInput)
        {
            if (!walkSimEnabled && !IsPuppetCameraContext) return;
            if (!suppressInput)
            {
                try
                {
                    bool vPressed = BananaKeybinds.IsDown(BindAction.WalkSimFirstPerson);
                    if (vPressed && lastFirstPersonToggleFrame != Time.frameCount)
                    {
                        lastFirstPersonToggleFrame = Time.frameCount;
                        SetFirstPersonView(!walkSimFirstPerson);
                        ActiveConsole?.ShowToast(walkSimFirstPerson ? "Camera: 1st Person (V for 3rd)" : "Camera: 3rd Person (V for 1st)", 1.5f);
                    }
                }
                catch { }
            }
            if (walkSimFirstPerson)
                UpdateFirstPersonCameraTransform();
        }

        private static Transform GetLookParent()
        {
            var player = GTPlayer.Instance;
            if (player == null) return null;
            var rightCtrl = player.GetControllerTransform(false);
            return rightCtrl != null ? rightCtrl.parent : null;
        }

        private static Transform GetHandControllerTransform(bool isLeft)
        {
            var player = GTPlayer.Instance;
            if (player == null) return null;
            try
            {
                var hand = isLeft ? player.LeftHand : player.RightHand;
                if (hand.controllerTransform != null)
                    return hand.controllerTransform;
            }
            catch { }
            try { return player.GetControllerTransform(isLeft); } catch { return null; }
        }

        internal static void AlignAllLeggyHands()
        {
            if (leggyRigs.Count == 0) return;
            foreach (var bones in leggyRigs.Values)
            {
                try { bones.AlignHands(); } catch { }
            }
        }

        private static void SyncNetworkProperty(bool enabled)
        {
            try
            {
                if (!PhotonNetwork.IsConnected || PhotonNetwork.LocalPlayer == null) return;
                BotBridgeClient.sBypassPropsGuard = true;
                try
                {
                    PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable
                    {
                        { LegsPropertyName, enabled ? LegsPropertyVersion : null }
                    });
                }
                finally
                {
                    BotBridgeClient.sBypassPropsGuard = false;
                }
                lastPropSent = enabled;
                propDirty = false;
            }
            catch { }
        }

        private static bool IsRemoteLeggyPlayer(NetPlayer netPlayer)
        {
            if (netPlayer is PunNetPlayer pun && pun.PlayerRef != null && pun.PlayerRef.CustomProperties != null)
            {
                if (pun.PlayerRef.CustomProperties.TryGetValue(LegsPropertyName, out object val) &&
                    val is string s && !string.IsNullOrEmpty(s))
                    return true;
            }
            return false;
        }

        private static void RefreshAllRigs()
        {
            try
            {
                var local = VRRig.LocalRig;
                if (local != null) RefreshSingleRig(local);

                var active = VRRigCache.ActiveRigs;
                if (active != null)
                {
                    for (int i = 0; i < active.Count; i++)
                    {
                        var r = active[i];
                        if (r != null) RefreshSingleRig(r);
                    }
                }

                // Prune destroyed rigs
                if (leggyRigs.Count > 0)
                {
                    List<VRRig> dead = null;
                    foreach (var kv in leggyRigs)
                    {
                        if (kv.Key == null)
                        {
                            if (dead == null) dead = new List<VRRig>(4);
                            dead.Add(kv.Key);
                        }
                    }
                    if (dead != null)
                    {
                        for (int i = 0; i < dead.Count; i++)
                            leggyRigs.Remove(dead[i]);
                    }
                }
            }
            catch { }
        }

        private static void RefreshSingleRig(VRRig rig)
        {
            if (!rig) return;
            if (BotBridgeClient.IsOwnLegBotRig(rig) ||
                (rig.Creator != null && ActiveBridge != null && ActiveBridge.GetOwnBotSlot(rig.Creator.ActorNumber) >= 0))
            {
                RestoreSingleRig(rig);
                return;
            }
            bool shouldHaveLegs = (rig.isOfflineVRRig || rig == VRRig.LocalRig)
                ? IsAnyLegsActive
                : IsRemoteLeggyPlayer(rig.Creator);

            if (!shouldHaveLegs)
            {
                RestoreSingleRig(rig);
                return;
            }

            if (leggyRigs.TryGetValue(rig, out var existing))
            {
                existing.Apply();
                return;
            }
            if (RigLegBones.TryCreate(rig, out var created))
            {
                created.Apply();
                leggyRigs[rig] = created;
            }
        }

        private static void RestoreSingleRig(VRRig rig)
        {
            if (ReferenceEquals(rig, null)) return;
            if (!leggyRigs.TryGetValue(rig, out var bones)) return;
            try { bones.Restore(); } catch { }
            leggyRigs.Remove(rig);
        }

        private static void RestoreAllRigs()
        {
            foreach (var bones in leggyRigs.Values)
            {
                try { bones.Restore(); } catch { }
            }
            leggyRigs.Clear();
        }

        public static void Tick(bool suppressKeyboard, bool hasBotLegs = false, int legBotActorNr = 0, bool unlockMouse = false, bool suppressVrLocomotion = false)
        {
            try { QuestFullBodyTracker.Tick(); } catch { }
            try { QuestFullBodyTracker.TickVrChatLocomotion(suppressVrLocomotion); } catch { }
            if (QuestFullBodyTracker.Enabled)
            {
                EnsurePatched();
                if (VRRig.LocalRig != null)
                {
                    if (leggyRigs.ContainsKey(VRRig.LocalRig))
                        RestoreSingleRig(VRRig.LocalRig);
                    if (!BananaEmoteWheel.IsLocalSoloEmoteActive && !IsLocalEmotePlaying && !IsPuppetRideActive && !VRRig.LocalRig.enabled)
                        VRRig.LocalRig.enabled = true;
                }
            }
            if (hasPendingSavedLegs && VRRig.LocalRig != null && GTPlayer.Instance != null)
            {
                bool wantStandalone = pendingSavedLegsNotArms;
                bool wantWalkSim = pendingSavedWalkSim;
                bool wantBotLegs = pendingSavedBotLegsWalkSim;
                bool wantPuppetWs = pendingSavedPuppetWalkSim;
                hasPendingSavedLegs = false;
                if (!QuestFullBodyTracker.Enabled)
                {
                    if (wantStandalone)
                        SetLegsNotArms(true);
                    if (wantBotLegs)
                        SetBotLegsWalkSim(true);
                    else if (wantWalkSim)
                        SetNetworkedWalkSimLegs(true);
                    else if (wantPuppetWs && ActiveBridge != null && ActiveBridge.Mode == 124)
                        SetPuppetWalkSim(true);
                }
            }
            ActiveLegBotActorNr = hasBotLegs ? legBotActorNr : 0;
            if (ActiveLegBotActorNr > 0)
            {
                EnsurePatched();
            }
            float now = Time.realtimeSinceStartup;
            if (usingBotLegs != hasBotLegs)
            {
                usingBotLegs = hasBotLegs;
                propDirty = true;
                if (IsAnyLegsActive)
                {
                    EnsurePatched();
                    SyncNetworkProperty(true);
                    RefreshAllRigs();
                }
                else
                {
                    SyncNetworkProperty(false);
                    RestoreAllRigs();
                }
            }

            if (IsAnyLegsActive)
            {
                string roomKey = PhotonNetwork.InRoom ? (PhotonNetwork.CurrentRoom?.Name ?? "") : "";
                if (!string.IsNullOrEmpty(roomKey) && !string.Equals(roomKey, lastPropRoomName, StringComparison.Ordinal))
                {
                    lastPropRoomName = roomKey;
                    SyncNetworkProperty(true);
                    RefreshAllRigs();
                }
                else if (string.IsNullOrEmpty(roomKey))
                {
                    lastPropRoomName = "";
                }

                if ((propDirty || lastPropSent != true) && PhotonNetwork.InRoom)
                    SyncNetworkProperty(true);

                if (now >= nextRigRefreshAt)
                {
                    nextRigRefreshAt = now + 1.0f;
                    RefreshAllRigs();
                }
            }
            else if (lastPropSent)
            {
                lastPropRoomName = "";
                SyncNetworkProperty(false);
            }
            else if (!PhotonNetwork.InRoom)
            {
                lastPropRoomName = "";
            }

            UpdateWalkSimCursorLock(unlockMouse);
            HandleFirstPersonToggleInput(suppressKeyboard || unlockMouse);

            if (!suppressKeyboard && lastPuppetToggleFrame != Time.frameCount)
            {
                bool rshiftPeriod = BananaKeybinds.IsDown(BindAction.PuppetSwitchMain);
                if (rshiftPeriod)
                {
                    lastPuppetToggleFrame = Time.frameCount;
                    TogglePuppetRideHotkey(ActiveConsole);
                }
            }

            if (IsPuppetRideActive && PhotonNetwork.InRoom)
            {
                if (!puppetRideWasActive)
                    puppetRideWasActive = true;
                if (!hasPuppetParkedPose || puppetParkedPos.sqrMagnitude < 1.0f)
                    CapturePuppetParkedGroundPose();
                if (ShouldParkLocalRigForPuppet)
                {
                    SetLocalRecorderMutedForPuppet(true);
                    UpdatePuppetFirstPersonHeadHide();
                    if (!walkSimFirstPerson)
                        UpdatePuppetThirdPersonCamera();
                }
            }
            else if (IsPuppetRideActive && !PhotonNetwork.InRoom)
            {
                // Keep real local rig live outside rooms so Stump/Forest triggers & lobby joins work normally.
                hasPuppetParkedPose = false;
                HasLivePuppetPose = false;
                RestorePuppetFirstPersonHeadHide();
                SetLocalRecorderMutedForPuppet(false);
                if (!IsPuppetCameraContext)
                    RestorePuppetThirdPersonCamera();
            }
            else if (puppetRideWasActive)
            {
                puppetRideWasActive = false;
                HasLivePuppetPose = false;
                RestorePuppetFirstPersonHeadHide();
                SetLocalRecorderMutedForPuppet(false);
                if (!IsPuppetCameraContext)
                    RestorePuppetThirdPersonCamera();
                ReturnPlayerToParkedPose();
            }
            else if (HasLivePuppetPose || hiddenPuppetHeadMesh != null)
            {
                HasLivePuppetPose = false;
                RestorePuppetFirstPersonHeadHide();
            }

            if (!HasLocalEmoteRigRot && !BananaEmoteWheel.IsLocalSoloEmoteActive && !localHeadDirtyByEmote)
                CaptureDefaultLocalHeadRot();

            // Global Spider Mode hotkey (default I, rebindable in Keybinds) — works in ANY leg or walk-leg mode!
            bool spiderContext = walkSimEnabled || IsPuppetWalkSimActive || BotLegsModeRequested || IsAnyLegsActive
                || (ActiveBridge != null && (ActiveBridge.Mode == 120 || ActiveBridge.Mode == 124
                    || ActiveBridge.Mode == 78 || ActiveBridge.Mode == 79
                    || ActiveBridge.Mode == 92 || ActiveBridge.Mode == 93));
            if (spiderContext && !suppressKeyboard && !unlockMouse && Keyboard.current != null)
            {
                if (BananaKeybinds.IsDown(BindAction.WalkSimSpider))
                    ToggleSpiderMode();
                if (isSpiderMode && BananaKeybinds.IsDown(BindAction.WalkSimSpiderPounce))
                    TriggerSpiderPounce();
                if (BananaKeybinds.IsDown(BindAction.WalkSimSnake))
                    ToggleSnakeMode();
                if (BananaKeybinds.IsDown(BindAction.WalkSimDog))
                    ToggleDogMode();
                if (BananaKeybinds.IsDown(BindAction.WalkSimBird))
                    ToggleBirdMode();
            }
            else if (!spiderContext && (isSpiderMode || isSnakeMode || isDogMode || isBirdMode))
            {
                isSpiderMode = false;
                isSnakeMode = false;
                isDogMode = false;
                isBirdMode = false;
                birdFlapPhase = 0f;
                spiderTimer = 0f;
                hasSpiderLegYaw = false;
                spiderTurnStepPhase = 0f;
                ResetSpiderSurfaceState();
            }

            if (BananaEmoteWheel.IsLocalSoloEmoteActive)
            {
                CurrentGesture = WalkSimGesture.None;
                CurrentHeadGesture = WalkSimHeadGesture.None;
                isSitting = false;
                isLyingDown = false;
                isFlipping = false;
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
                bool soloMoveCancel = false;
                if ((walkSimEnabled || IsPuppetWalkSimActive) && !suppressKeyboard && Keyboard.current != null)
                {
                    var kb = Keyboard.current;
                    soloMoveCancel = kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed || kb.spaceKey.wasPressedThisFrame;
                }
                if (!soloMoveCancel)
                {
                    if (walkSimEnabled)
                        FreezeWalkSimBodyForSoloEmote(false);
                    return;
                }
                BananaEmoteWheel.StopLocalSoloEmote();
                if (ActiveBridge == null || !ActiveBridge.ShouldSuppressLocalPlayerEmote(ActiveBridge.ActiveEmote))
                    try { ActiveBridge?.StopEmote(); } catch { }
            }

            bool emotePlaying = IsLocalEmotePlaying;
            if (emotePlaying)
            {
                CurrentGesture = WalkSimGesture.None;
                CurrentHeadGesture = WalkSimHeadGesture.None;
                isSitting = false;
                isLyingDown = false;
                isFlipping = false;
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
                bool moveCancel = false;
                if (walkSimEnabled && !suppressKeyboard && Keyboard.current != null)
                {
                    var kb = Keyboard.current;
                    moveCancel = kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed;
                }
                if (!moveCancel)
                {
                    wasLocalEmotePlaying = true;
                    TickLocalPlayerEmote();
                    return;
                }
                ClearLocalEmoteFrame();
                if (ActiveBridge == null || !ActiveBridge.ShouldSuppressLocalPlayerEmote(ActiveBridge.ActiveEmote))
                    try { ActiveBridge?.StopEmote(); } catch { }
                wasLocalEmotePlaying = false;
                emotePlaying = false;
            }
            else
            {
                if (HasLocalEmoteRigRot || localEmoteAnchorValid)
                {
                    HasLocalEmoteRigRot = false;
                    localEmoteAnchorValid = false;
                }
                if (wasLocalEmotePlaying || (localHeadDirtyByEmote && !BananaEmoteWheel.IsLocalSoloEmoteActive))
                    ResetLocalHeadRigRotation();
                wasLocalEmotePlaying = false;
            }

            if (walkSimEnabled)
            {
                TickWalkSim(suppressKeyboard, unlockMouse, now, puppetVirtualMode: false);
            }
            else if (IsPuppetWalkSimActive)
            {
                TickWalkSim(suppressKeyboard, unlockMouse, now, puppetVirtualMode: true);
            }
            else if (isSpiderMode || spiderTransitionBlend > 0.001f)
            {
                float sDt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                spiderTimer += sDt;
                spiderTransitionBlend = Mathf.MoveTowards(spiderTransitionBlend, isSpiderMode ? 1f : 0f, sDt / (isSpiderMode ? 0.28f : 0.26f));
                if (!isSpiderMode && spiderTransitionBlend <= 0.001f)
                {
                    ResetSpiderSurfaceState();
                    if (!IsPuppetWalkSimActive && (walkSimEnabled || localHeadDirtyByEmote))
                        ResetLocalHeadRigRotation();
                    CurrentBodyPitchDeg = 0f;
                    CurrentBodyRollDeg = 0f;
                    CurrentAnimState = WalkSimAnimState.Off;
                    return;
                }
                float spEase = spiderTransitionBlend * spiderTransitionBlend * (3f - 2f * spiderTransitionBlend);
                float sPitch = 76f * spEase;
                float yawDelta = 0f;
                VRRig lr = VRRig.LocalRig;
                Vector3 lf = Vector3.forward;
                if (lr != null)
                {
                    lf = GetWalkSimForward(lr);
                    UpdateSpiderLegYawLag(Mathf.Atan2(lf.x, lf.z) * Mathf.Rad2Deg, sDt, out yawDelta);
                }
                CurrentBodyPitchDeg = sPitch;
                CurrentBodyRollDeg = spEase >= 0.85f
                    ? (Mathf.Sin(CurrentWalkPhase * Mathf.PI * 2f) * 5.5f * spEase + Mathf.Clamp(yawDelta * 0.14f, -6f, 6f) * spEase)
                    : 0f;
                CurrentWalkPhase = (CurrentWalkPhase + sDt * 1.9f) % 1f;
                CurrentWalkCycleSpeed = 1.9f;
                CurrentHorizSpeedNorm = 0.85f * spEase;
                CurrentAnimState = WalkSimAnimState.Spider;

                if (lr != null)
                {
                    var pl = GTPlayer.Instance;
                    float sc = pl != null ? Mathf.Max(0.25f, pl.scale) : 1f;
                    LayerMask lm = pl != null ? pl.locomotionEnabledLayers : (LayerMask)(~0);
                    float gap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * sc;
                    Vector3 spOrigin = IsPuppetRideActive ? GetPuppetPilotPosition() : lr.transform.position;
                    UpdateSpiderSurfaceFrameAndFeet(spOrigin, Vector3.up, lf, sPitch, CurrentBodyRollDeg,
                        CurrentWalkPhase + spiderTurnStepPhase, 0.85f * spEase, gap, sc, lm, sDt);
                }
                else
                {
                    ResetSpiderSurfaceState();
                }
            }
            else if (isSnakeMode || isDogMode || isBirdMode)
            {
                float cDt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                float cyc = isBirdMode ? 2.4f : 1.9f;
                CurrentWalkPhase = (CurrentWalkPhase + cDt * cyc) % 1f;
                CurrentWalkCycleSpeed = cyc;
                CurrentHorizSpeedNorm = 0.75f;
                if (isSnakeMode)
                {
                    CurrentBodyPitchDeg = 86f;
                    CurrentBodyRollDeg = Mathf.Sin(CurrentWalkPhase * Mathf.PI * 2f) * 8f;
                    CurrentAnimState = WalkSimAnimState.Snake;
                }
                else if (isDogMode)
                {
                    CurrentBodyPitchDeg = 82f;
                    CurrentBodyRollDeg = 0f;
                    CurrentAnimState = WalkSimAnimState.Dog;
                }
                else
                {
                    birdFlapPhase = (birdFlapPhase + cDt * 2.8f) % 1f;
                    CurrentWalkPhase = birdFlapPhase;
                    CurrentBodyPitchDeg = 84f;
                    CurrentBodyRollDeg = 0f;
                    CurrentAnimState = WalkSimAnimState.Bird;
                }
            }
            else if (Mathf.Abs(CurrentBodyPitchDeg) > 0.01f || Mathf.Abs(CurrentBodyRollDeg) > 0.01f || CurrentAnimState != WalkSimAnimState.Off)
            {
                ResetSpiderSurfaceState();
                CurrentBodyPitchDeg = 0f;
                CurrentBodyRollDeg = 0f;
                CurrentAnimState = WalkSimAnimState.Off;
                CurrentWalkPhase = 0f;
                CurrentWalkCycleSpeed = 0f;
                CurrentYawRateDeg = 0f;
                IsDecelerating = false;
                CurrentHorizSpeedNorm = 0f;
                CurrentCrouchBlend = 0f;
            }
        }

        private static void RecordWalkSimRbPos(Rigidbody rb)
        {
            if (rb == null) return;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            lastWalkSimRbPos = rb.transform.position;
            hasLastWalkSimRbPos = true;
        }

        private static void SuppressExternalPhysicsKick()
        {
            if (BananaEmoteWheel.IsLocalSoloEmoteActive || IsStreamedLocalEmoteActive)
                return;
            bool vrMove = QuestFullBodyTracker.IsVrChatLocomotionActive;
            if (!walkSimEnabled && !vrMove)
                return;
            var player = GTPlayer.Instance;
            Rigidbody rb = player != null ? player.playerRigidBody : null;
            if (rb == null) return;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            if (!walkSimEnabled)
                return;
            if (hasLastWalkSimRbPos && (rb.transform.position - lastWalkSimRbPos).sqrMagnitude < 16f)
            {
                rb.transform.position = lastWalkSimRbPos;
            }
            else
            {
                lastWalkSimRbPos = rb.transform.position;
                hasLastWalkSimRbPos = true;
            }
        }

        internal static void FixedTick()
        {
            SuppressExternalPhysicsKick();
        }

        internal static void LateTick()
        {
            if (BananaEmoteWheel.IsLocalSoloEmoteActive)
            {
                if (walkSimEnabled)
                    FreezeWalkSimBodyForSoloEmote(false);
                LateUpdateCamera();
                return;
            }
            if (IsStreamedLocalEmoteActive)
            {
                TickLocalPlayerEmote();
                LateUpdateCamera();
                return;
            }
            SuppressExternalPhysicsKick();
            LateUpdateCamera();
        }

        private static void TickWalkSim(bool suppressKeyboard, bool unlockMouse, float now, bool puppetVirtualMode = false)
        {
            var player = GTPlayer.Instance;
            if (player == null) return;
            Rigidbody rb = player.playerRigidBody;
            if (!puppetVirtualMode && rb == null) return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            float scale = Mathf.Max(0.25f, player.scale);
            float speedMult = SpeedMultipliers[Mathf.Clamp(SpeedPresetIndex, 0, SpeedMultipliers.Length - 1)];
            LayerMask layers = player.locomotionEnabledLayers;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool allowInput = !suppressKeyboard && kb != null;

            Transform lookParent = null;
            Transform refTf = null;
            Vector3 fwd, right, aimForward;

            if (puppetVirtualMode)
            {
                string curRoom = PhotonNetwork.InRoom ? (PhotonNetwork.CurrentRoom?.Name ?? "") : "";
                if (!puppetWsInitialized ||
                    !string.Equals(curRoom, lastPuppetWsRoom, StringComparison.Ordinal) ||
                    float.IsNaN(puppetWsPos.x) || float.IsNaN(puppetWsPos.y) || float.IsNaN(puppetWsPos.z) ||
                    puppetWsPos.y < -150f)
                {
                    ResetPuppetWalkSimAnchorToPlayer();
                }
                if (!suppressKeyboard)
                    UpdatePuppetWalkSimLook(kb, mouse, dt, !unlockMouse);
                Quaternion yawQ = Quaternion.Euler(0f, puppetWsYaw, 0f);
                fwd = yawQ * Vector3.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                fwd.Normalize();
                right = Vector3.Cross(Vector3.up, fwd).normalized;
                aimForward = (Quaternion.Euler(puppetWsPitch, puppetWsYaw, 0f) * Vector3.forward).normalized;
            }
            else
            {
                // Camera look (locked FPS mouse, RMB drag fallback, or Arrow keys)
                lookParent = GetLookParent();
                if (lookParent != null && !suppressKeyboard)
                    UpdateLook(lookParent, kb, mouse, dt, !unlockMouse);
                if (walkSimFirstPerson)
                    UpdateFirstPersonCameraTransform();

                // Compute horizontal forward/right from actual VR camera in VR (TurnParent does NOT rotate with physical head turns!),
                // or from lookParent on desktop.
                refTf = XRSettings.isDeviceActive
                    ? (QuestFullBodyTracker.ResolveVrLookTransform() ?? (lookParent != null ? lookParent : rb.transform))
                    : (lookParent != null
                        ? lookParent
                        : (player.headCollider != null ? player.headCollider.transform : rb.transform));
                if (XRSettings.isDeviceActive)
                {
                    QuestFullBodyTracker.ComputeHorizontalMoveBasis(
                        refTf,
                        lookParent != null ? lookParent : rb.transform,
                        out fwd, out right);
                }
                else
                {
                    fwd = Vector3.ProjectOnPlane(refTf.forward, Vector3.up);
                    if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                    fwd.Normalize();
                    right = Vector3.Cross(Vector3.up, fwd).normalized;
                }

                if (XRSettings.isDeviceActive && !suppressKeyboard && QuestFullBodyTracker.VrChatMoveEnabled)
                {
                    Vector2 rStick = QuestFullBodyTracker.ReadVrStick(isLeft: false);
                    float absRx = Mathf.Abs(rStick.x);
                    if (absRx > 0.18f)
                    {
                        float norm = Mathf.Clamp01((absRx - 0.18f) / 0.82f);
                        float curved = Mathf.Sign(rStick.x) * Mathf.Pow(norm, 1.15f);
                        try { player.Turn(curved * 145f * dt); } catch { }
                        QuestFullBodyTracker.ComputeHorizontalMoveBasis(
                            QuestFullBodyTracker.ResolveVrLookTransform(),
                            lookParent != null ? lookParent : rb.transform,
                            out fwd, out right);
                    }
                }
                aimForward = (refTf != null && refTf.forward.sqrMagnitude > 0.01f) ? refTf.forward.normalized : fwd;
            }
            bool useBotLegHeights = usingBotLegs || puppetVirtualMode;

            bool keyW = allowInput && kb.wKey.isPressed;
            bool keyS = allowInput && kb.sKey.isPressed;
            bool keyA = allowInput && kb.aKey.isPressed;
            bool keyD = allowInput && kb.dKey.isPressed;
            bool keyShift = allowInput && kb.leftShiftKey.isPressed;
            bool keyCtrl = allowInput && kb.leftCtrlKey.isPressed;
            bool keyE = allowInput && kb.eKey.isPressed;
            bool keyQ = allowInput && kb.qKey.isPressed;
            bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            bool hotkeyOk = allowInput && !unlockMouse && !altHeld && !keyCtrl;

            bool jumpPressed = false;
            if (!suppressKeyboard)
            {
                if (kb != null && kb.spaceKey.wasPressedThisFrame) jumpPressed = true;
                try { if (Input.GetKeyDown(KeyCode.Space)) jumpPressed = true; } catch { }
            }
            bool jumpHeld = false;
            if (!suppressKeyboard)
            {
                if (kb != null && kb.spaceKey.isPressed) jumpHeld = true;
                try { if (Input.GetKey(KeyCode.Space)) jumpHeld = true; } catch { }
            }
            if ((!isSpiderMode || isFlying || spiderPounceState != 0) &&
                (jumpPressed || (jumpHeld && isGrounded && now >= nextJumpAt)))
                jumpBufferUntil = now + 0.16f;

            // Gesture & pose hotkeys (suppressed when typing, menu/wheel open, Alt or Ctrl held)
            if (hotkeyOk)
            {
                if (BananaKeybinds.IsDown(BindAction.WalkSimWave)) ToggleGesture(WalkSimGesture.Wave);
                if (BananaKeybinds.IsDown(BindAction.WalkSimPoint)) ToggleGesture(WalkSimGesture.Point);
                bool rapidSnowball = ActiveBridge != null && ActiveBridge.LocalRapidSnowball;
                if (BananaKeybinds.IsDown(BindAction.WalkSimSalute) && !rapidSnowball) ToggleGesture(WalkSimGesture.Salute);
                if (BananaKeybinds.IsDown(BindAction.WalkSimClap)) ToggleGesture(WalkSimGesture.Clap);
                if (BananaKeybinds.IsDown(BindAction.WalkSimHandsUp)) ToggleGesture(WalkSimGesture.HandsUp);

                if (BananaKeybinds.IsDown(BindAction.WalkSimSit))
                {
                    isSitting = !isSitting;
                    if (isSitting)
                    {
                        isSpiderMode = false;
                        isLyingDown = false;
                        isSliding = false;
                        isFlying = false;
                        isFlipping = false;
                        CurrentFlipPitchDeg = 0f;
                        CurrentFlipRollDeg = 0f;
                        horizVelocity = Vector3.zero;
                    }
                }
                if (BananaKeybinds.IsDown(BindAction.WalkSimLayDown))
                {
                    isLyingDown = !isLyingDown;
                    if (isLyingDown)
                    {
                        isSpiderMode = false;
                        isSitting = false;
                        isSliding = false;
                        isFlying = false;
                        isFlipping = false;
                        CurrentFlipPitchDeg = 0f;
                        CurrentFlipRollDeg = 0f;
                        horizVelocity = Vector3.zero;
                    }
                }
                if (BananaKeybinds.IsDown(BindAction.WalkSimNodYes))
                {
                    CurrentHeadGesture = WalkSimHeadGesture.NodYes;
                    headGestureTimer = 0f;
                    if (!puppetVirtualMode) CaptureDefaultLocalHeadRot();
                }
                if (BananaKeybinds.IsDown(BindAction.WalkSimShakeNo))
                {
                    CurrentHeadGesture = WalkSimHeadGesture.ShakeNo;
                    headGestureTimer = 0f;
                    if (!puppetVirtualMode) CaptureDefaultLocalHeadRot();
                }
            }

            if (CurrentGesture != WalkSimGesture.None)
            {
                gestureTimer += dt;
                if (CurrentGesture == WalkSimGesture.Wave && gestureTimer >= 4.0f)
                {
                    CurrentGesture = WalkSimGesture.None;
                    gestureTimer = 0f;
                }
            }
            if (CurrentHeadGesture != WalkSimHeadGesture.None)
            {
                headGestureTimer += dt;
                if (headGestureTimer >= 1.35f)
                {
                    CurrentHeadGesture = WalkSimHeadGesture.None;
                    headGestureTimer = 0f;
                    if (!puppetVirtualMode) ResetLocalHeadRigRotation();
                }
            }

            Vector3 inputDir = Vector3.zero;
            if (keyW) inputDir += fwd;
            if (keyS) inputDir -= fwd;
            if (keyD) inputDir += right;
            if (keyA) inputDir -= right;
            bool hasMoveInput = inputDir.sqrMagnitude > 0.001f;
            if (!puppetVirtualMode && !hasMoveInput && !suppressKeyboard)
            {
                try
                {
                    if (XRSettings.isDeviceActive)
                    {
                        Vector2 vrStick = QuestFullBodyTracker.ReadVrStick(isLeft: true);
                        float mag = vrStick.magnitude;
                        if (mag > 0.15f)
                        {
                            Vector2 dirStick = vrStick / mag;
                            inputDir = fwd * dirStick.y + right * dirStick.x;
                            hasMoveInput = inputDir.sqrMagnitude > 0.001f;
                        }
                    }
                }
                catch { }
            }
            if (hasMoveInput) inputDir.Normalize();
            if ((hasMoveInput || jumpPressed || keyE || keyQ || (keyShift && keyCtrl)) &&
                (IsPuppetRideActive || usingBotLegs || puppetVirtualMode) &&
                ActiveBridge != null && ActiveBridge.ActiveEmote >= 0 &&
                !ActiveBridge.ShouldAnchorEmoteAtSpawn(ActiveBridge.ActiveEmote))
            {
                try { ActiveBridge.StopEmote(); } catch { }
            }

            // Probe ground underneath player body
            Vector3 bodyPos = puppetVirtualMode
                ? puppetWsPos
                : (player.bodyCollider != null ? player.bodyCollider.transform.position : rb.transform.position);
            float rayStartUp = 0.5f * scale;
            float rayMaxDist = 2.4f * scale;
            bool hitGround = Physics.Raycast(
                bodyPos + Vector3.up * rayStartUp,
                Vector3.down,
                out RaycastHit groundHit,
                rayStartUp + rayMaxDist,
                layers,
                QueryTriggerInteraction.Ignore);
            if (hitGround)
            {
                lastWalkSimGroundY = groundHit.point.y;
                hasWalkSimGroundY = true;
            }

            float standHeight = (useBotLegHeights ? (1.18f + (LegTorsoGap - 0.34f) - LegKneeBend * 0.6f) : 0.74f) * scale;
            float crouchHeight = (useBotLegHeights ? (0.86f + (LegTorsoGap - 0.34f)) : 0.42f) * scale;
            float slideHeight = (useBotLegHeights ? (0.38f + (LegTorsoGap - 0.34f) * 0.58f) : 0.32f) * scale;
            float sitHeight = (useBotLegHeights ? (0.44f + (LegTorsoGap - 0.34f)) : 0.36f) * scale;
            float lieHeight = (useBotLegHeights ? 0.13f : 0.18f) * scale;

            if ((isSitting || isLyingDown) && (hasMoveInput || keyE || keyQ || jumpPressed))
            {
                isSitting = false;
                isLyingDown = false;
            }

            // Vertical fly override (E up / Q down)
            if (keyE || keyQ)
            {
                isFlying = true;
                isGrounded = false;
                isSliding = false;
                isFlipping = false;
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
                float flyVertSpeed = 6.5f * speedMult * scale;
                verticalVelocity = (keyE ? flyVertSpeed : 0f) - (keyQ ? flyVertSpeed : 0f);
            }
            else if (isFlying)
            {
                verticalVelocity = Mathf.Lerp(verticalVelocity, 0f, 1f - Mathf.Exp(-10f * dt));
                // Settle back onto feet cleanly when descending near ground
                if (hitGround && groundHit.distance <= rayStartUp + 1.55f * scale)
                    isFlying = false;
            }

            if (isGrounded)
                lastGroundedAt = now;

            // Baseball Slide trigger: Left Shift + Left Ctrl while moving fast
            float curHorizSpeed = horizVelocity.magnitude;
            bool anyCreatureMode = isSpiderMode || isSnakeMode || isDogMode || isBirdMode;
            if (!isSliding && isGrounded && !isFlying && !anyCreatureMode && keyShift && keyCtrl && now >= slideCooldownUntil && (hasMoveInput || curHorizSpeed >= 2.2f * speedMult))
            {
                isSliding = true;
                slideTimer = 1.15f;
                slideLeftLead = !slideLeftLead;
                slideDir = hasMoveInput ? inputDir : (curHorizSpeed > 0.1f ? horizVelocity.normalized : fwd);
                float launch = Mathf.Max(curHorizSpeed, 12.2f * speedMult * scale);
                horizVelocity = slideDir * launch;
                if (FootstepSfxEnabled) PlayLocalFootTap(slideLeftLead, 0.25f);
            }

            // Advance smoothstep spider transition blend (entering 0.28s, exiting 0.26s)
            if (isSpiderMode && !isFlying)
                spiderTransitionBlend = Mathf.MoveTowards(spiderTransitionBlend, 1f, dt / 0.28f);
            else if (spiderTransitionBlend > 0f)
                spiderTransitionBlend = Mathf.MoveTowards(spiderTransitionBlend, 0f, dt / 0.26f);
            bool spiderExiting = !isSpiderMode && spiderTransitionBlend > 0.001f;
            bool spiderActive = isSpiderMode || spiderExiting;
            float spEaseNow = spiderTransitionBlend * spiderTransitionBlend * (3f - 2f * spiderTransitionBlend);
            bool spiderStalking = isSpiderMode && !isFlying && keyCtrl && !keyShift && spiderPounceState == 0;
            spiderStalkBlend = Mathf.Lerp(spiderStalkBlend, spiderStalking ? 1f : 0f, 1f - Mathf.Exp(-12f * dt));
            // Charged Jumping-Spider Super-Leap: tap Space for normal hop, hold Space to coil tight and launch high
            if (isSpiderMode && !isFlying && spiderPounceState == 0)
            {
                bool canChargeHere = isGrounded || (now - lastGroundedAt) <= 0.18f ||
                                     (SpiderWallClimbEnabled && SpiderSurfNormal.sqrMagnitude > 0.001f && SpiderSurfNormal.y < 0.72f);
                if (!spiderJumpCharging)
                {
                    if (jumpPressed)
                    {
                        if (canChargeHere)
                        {
                            spiderJumpCharging = true;
                            spiderJumpChargeTime = 0f;
                            spiderPendingJumpCharge = 0f;
                            spiderJumpChargeReadyPlayed = false;
                        }
                        else
                        {
                            jumpBufferUntil = now + 0.16f;
                            spiderPendingJumpCharge = 0f;
                        }
                    }
                }
                else if (jumpHeld && canChargeHere)
                {
                    spiderJumpChargeTime += dt;
                    float chNow = Mathf.Clamp01((spiderJumpChargeTime - 0.14f) / 0.51f);
                    if (chNow >= 0.85f && !spiderJumpChargeReadyPlayed)
                    {
                        spiderJumpChargeReadyPlayed = true;
                        if (!spiderStalking)
                            EmitSpiderSkitterTap(true, false, 0.08f);
                    }
                }
                else
                {
                    spiderPendingJumpCharge = Mathf.Clamp01((spiderJumpChargeTime - 0.14f) / 0.51f);
                    spiderJumpCharging = false;
                    spiderJumpChargeTime = 0f;
                    spiderJumpChargeReadyPlayed = false;
                    jumpBufferUntil = now + 0.16f;
                }
            }
            else if (spiderJumpCharging)
            {
                spiderJumpCharging = false;
                spiderJumpChargeTime = 0f;
                spiderPendingJumpCharge = 0f;
                spiderJumpChargeReadyPlayed = false;
            }
            float spiderChargeCoil = spiderJumpCharging ? Mathf.Clamp01((spiderJumpChargeTime - 0.10f) / 0.55f) : 0f;
            if (!spiderActive && HasSpiderSurfaceData)
            {
                ResetSpiderSurfaceState();
                if (!puppetVirtualMode) ResetLocalHeadRigRotation();
            }

            // Buffered Jump with Coyote Time + Slide-Jump boost (Spider Wall-Climb handles Space directly below)
            bool spiderClimbHandlesJump = spiderActive && SpiderWallClimbEnabled && !isFlying;
            bool canCoyoteJump = (now - lastGroundedAt) <= 0.15f;
            if (!spiderClimbHandlesJump && now <= jumpBufferUntil && now >= nextJumpAt && (isGrounded || canCoyoteJump || isFlying || isSliding))
            {
                jumpBufferUntil = -10f;
                nextJumpAt = now + 0.28f;
                jumpLockoutUntil = now + 0.14f;
                jumpTakeoffAt = now;
                landingSquashTimer = 0f;
                float chFloor = isSpiderMode ? spiderPendingJumpCharge : 0f;
                spiderPendingJumpCharge = 0f;
                verticalVelocity = (isSpiderMode ? Mathf.Lerp(7.8f, 15.2f, chFloor) : (keyCtrl && !isSliding ? 8.3f : 7.8f)) * scale;
                isGrounded = false;
                isFlying = false;
                if (isSpiderMode)
                {
                    if (chFloor >= 0.15f)
                    {
                        Vector3 boostDir = hasMoveInput ? inputDir : fwd;
                        horizVelocity += boostDir * (Mathf.Lerp(0f, 3.8f, chFloor) * scale);
                        if (!spiderStalking)
                            EmitSpiderSkitterTap(true, true, 0.14f);
                    }
                    if (puppetVirtualMode)
                        puppetWsPos += Vector3.up * (0.08f * scale);
                    else
                        rb.transform.position += Vector3.up * (0.08f * scale);
                    spiderFootInit = false;
                }
                if (isSliding)
                {
                    isSliding = false;
                    slideCooldownUntil = now + 0.30f;
                    horizVelocity *= 1.14f;
                }
                if (FootstepSfxEnabled) PlayLocalFootTap(true, 0.24f);
            }

            // Mid-air 360° flip (X key while airborne, or second Space tap within 0.36s of jump takeoff)
            bool xFlipPressed = hotkeyOk && BananaKeybinds.IsDown(BindAction.WalkSimFlip);
            bool airDoubleSpace = jumpPressed && !isGrounded && !isFlying && (now - jumpTakeoffAt) >= 0.08f && (now - jumpTakeoffAt) <= 0.36f;
            if (!isFlipping && !isGrounded && !isFlying && !anyCreatureMode && !spiderClimbHandlesJump && (xFlipPressed || airDoubleSpace))
            {
                isFlipping = true;
                flipTimer = 0f;
                flipDuration = 0.58f;
                if (keyW)
                {
                    flipTargetPitchDeg = 360f;
                    flipTargetRollDeg = 0f;
                }
                else if ((keyA || keyD) && !keyS)
                {
                    flipTargetPitchDeg = 0f;
                    flipTargetRollDeg = keyA ? 360f : -360f;
                }
                else
                {
                    flipTargetPitchDeg = -360f;
                    flipTargetRollDeg = 0f;
                }
                verticalVelocity = Mathf.Max(verticalVelocity, 2.8f * scale);
                jumpBufferUntil = -10f;
                if (FootstepSfxEnabled) PlayLocalFootTap(true, 0.20f);
            }

            if (isFlipping)
            {
                flipTimer += dt;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(flipTimer / flipDuration));
                CurrentFlipPitchDeg = flipTargetPitchDeg * t;
                CurrentFlipRollDeg = flipTargetRollDeg * t;
                if (flipTimer >= flipDuration || isGrounded || isFlying)
                {
                    isFlipping = false;
                    CurrentFlipPitchDeg = 0f;
                    CurrentFlipRollDeg = 0f;
                }
            }
            else if (Mathf.Abs(CurrentFlipPitchDeg) > 0.01f || Mathf.Abs(CurrentFlipRollDeg) > 0.01f)
            {
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
            }

            if (isSpiderMode)
                spiderTimer += dt;
            bool crouching = keyCtrl && !anyCreatureMode && !isSliding && !isFlying && !isSitting && !isLyingDown;
            float targetCrouch = crouching ? 1f : 0f;
            CurrentCrouchBlend = Mathf.Lerp(CurrentCrouchBlend, targetCrouch, 1f - Mathf.Exp(-14f * dt));

            // Horizontal velocity update
            if (isSitting)
            {
                horizVelocity = Vector3.Lerp(horizVelocity, Vector3.zero, 1f - Mathf.Exp(-18f * dt));
                targetBodyPitchDeg = -4f;
                targetBodyRollDeg = 0f;
            }
            else if (isLyingDown)
            {
                horizVelocity = Vector3.Lerp(horizVelocity, Vector3.zero, 1f - Mathf.Exp(-18f * dt));
                targetBodyPitchDeg = -86f;
                targetBodyRollDeg = 0f;
            }
            else if (isSliding)
            {
                slideTimer -= dt;
                // Slight steer + downhill boost
                if (hasMoveInput)
                    slideDir = Vector3.Slerp(slideDir, inputDir, dt * 1.4f).normalized;
                float slopeBoost = 0f;
                if (hitGround)
                {
                    Vector3 slopeDown = Vector3.ProjectOnPlane(Vector3.down, groundHit.normal);
                    slopeBoost = Vector3.Dot(slopeDown, slideDir) * 9.5f * dt * scale;
                }
                float slideSpeed = Mathf.Max(0f, horizVelocity.magnitude - 7.4f * dt * scale + slopeBoost);
                horizVelocity = slideDir * slideSpeed;
                targetBodyPitchDeg = -55f;
                targetBodyRollDeg = useBotLegHeights ? 0f : (slideLeftLead ? -10f : 10f);

                if (FootstepSfxEnabled && isGrounded && now >= nextSlideSfxAt && slideSpeed > 1.8f)
                {
                    nextSlideSfxAt = now + 0.14f;
                    PlayLocalFootTap(slideLeftLead, 0.10f);
                }

                if (slideTimer <= 0f || !keyCtrl || slideSpeed < 1.6f * scale || isFlying)
                {
                    isSliding = false;
                    slideCooldownUntil = now + 0.42f;
                }
            }
            else if (spiderActive)
            {
                float curYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                UpdateSpiderLegYawLag(curYaw, dt, out float spYawDelta);
                if (isGrounded && keyShift && horizVelocity.magnitude >= 6.8f * speedMult * scale)
                {
                    spiderFastSprintTimer = 0.22f;
                    spiderLastFastDir = horizVelocity.normalized;
                    spiderLastFastSpeed = horizVelocity.magnitude;
                }
                else
                {
                    spiderFastSprintTimer = Mathf.Max(0f, spiderFastSprintTimer - dt);
                }

                bool brakeTriggerF = isGrounded && spiderSkidTimer <= 0f && spiderFastSprintTimer > 0f && !spiderStalking &&
                                     (!hasMoveInput || Vector3.Dot(inputDir, spiderLastFastDir) < -0.50f);
                if (brakeTriggerF)
                {
                    spiderSkidTimer = 0.36f;
                    spiderSkidDir = spiderLastFastDir;
                    spiderSkidSpeed = spiderLastFastSpeed;
                    spiderFastSprintTimer = 0f;
                    nextSpiderSkidTapAt = now;
                }

                if (spiderSkidTimer > 0f)
                {
                    if (!isGrounded || spiderStalking || (keyShift && hasMoveInput && Vector3.Dot(inputDir, spiderSkidDir) > 0.5f))
                    {
                        spiderSkidTimer = 0f;
                        spiderFootInit = false;
                    }
                    else
                    {
                        spiderSkidSpeed = Mathf.Max(0f, spiderSkidSpeed - 21.5f * scale * dt);
                        horizVelocity = spiderSkidDir * spiderSkidSpeed;
                        spiderSkidTimer -= dt;
                        if (now >= nextSpiderSkidTapAt && spiderSkidSpeed > 1.2f * scale)
                        {
                            nextSpiderSkidTapAt = now + 0.09f;
                            EmitSpiderSkitterTap(true, (Time.frameCount & 1) == 0, 0.11f);
                        }
                        if (spiderSkidTimer <= 0f || spiderSkidSpeed < 0.7f * scale)
                        {
                            spiderSkidTimer = 0f;
                            spiderFootInit = false;
                        }
                    }
                }
                else if (hasMoveInput)
                {
                    float spSpd = (keyShift ? 9.2f : (spiderStalking ? 1.8f : 4.4f)) * Mathf.Lerp(1f, 0.28f, spiderChargeCoil) * speedMult * scale;
                    Vector3 desired = inputDir * spSpd;
                    float accel = isGrounded ? 18f : 9f;
                    horizVelocity = Vector3.Lerp(horizVelocity, desired, 1f - Mathf.Exp(-accel * dt));
                }
                else
                {
                    horizVelocity = Vector3.Lerp(horizVelocity, Vector3.zero, 1f - Mathf.Exp(-14f * dt));
                }
                float skidBlendF = Mathf.Clamp01(spiderSkidTimer / 0.36f);
                float spPitch = (Mathf.Lerp(76f, 80f, spiderStalkBlend) - 12f * skidBlendF + 8f * spiderChargeCoil) * spEaseNow;
                float spMoveAmp = Mathf.Clamp01(Mathf.Max(hasMoveInput || horizVelocity.magnitude > 0.2f * scale ? 1f : 0f, Mathf.Abs(spYawDelta) / 24f));
                targetBodyPitchDeg = spPitch;
                float strafeMoveX = Vector3.Dot(inputDir, right);
                float crabLean = (Mathf.Abs(strafeMoveX) > 0.2f ? -strafeMoveX * 7.5f : 0f) * spEaseNow;
                targetBodyRollDeg = spEaseNow >= 0.85f && skidBlendF < 0.05f
                    ? (Mathf.Sin(walkPhase * Mathf.PI * 2f) * (spiderStalking ? 2.5f : 5.5f) * spMoveAmp * spEaseNow + Mathf.Clamp(spYawDelta * 0.14f, -6f, 6f) * spEaseNow + crabLean)
                    : 0f;
            }
            else if (hasMoveInput)
            {
                float targetSpeed = keyShift && !crouching
                    ? 8.8f * speedMult * scale
                    : (crouching ? 2.6f * speedMult * scale : 4.8f * speedMult * scale);
                Vector3 desired = inputDir * targetSpeed;
                float accel = isGrounded ? 14f : 7f;
                horizVelocity = Vector3.Lerp(horizVelocity, desired, 1f - Mathf.Exp(-accel * dt));
                bool fastSprint = keyShift && !crouching && !isFlying && isGrounded;
                if (fastSprint)
                {
                    targetBodyPitchDeg = useBotLegHeights ? 8f : 11f;
                    targetBodyRollDeg = 0f;
                }
                else if (crouching)
                {
                    targetBodyPitchDeg = useBotLegHeights ? 6f : 9f;
                    targetBodyRollDeg = useBotLegHeights ? 0f : Mathf.Sin(walkPhase * Mathf.PI * 2f) * 3.5f;
                }
                else if (!isGrounded && !isFlying)
                {
                    targetBodyPitchDeg = verticalVelocity >= 0f ? -6f : 4f;
                    targetBodyRollDeg = 0f;
                }
                else
                {
                    targetBodyPitchDeg = 0f;
                    targetBodyRollDeg = 0f;
                }
            }
            else
            {
                float decel = isGrounded ? 16f : 4f;
                horizVelocity = Vector3.Lerp(horizVelocity, Vector3.zero, 1f - Mathf.Exp(-decel * dt));
                if (crouching)
                {
                    targetBodyPitchDeg = useBotLegHeights ? 6f : 9f;
                    targetBodyRollDeg = 0f;
                }
                else if (!isGrounded && !isFlying)
                {
                    targetBodyPitchDeg = verticalVelocity >= 0f ? -6f : 4f;
                    targetBodyRollDeg = 0f;
                }
                else
                {
                    targetBodyPitchDeg = 0f;
                    targetBodyRollDeg = 0f;
                }
            }

            bool useSpiderWallClimb = spiderActive && SpiderWallClimbEnabled && !isFlying;
            if ((!spiderActive || isFlying) && HasSpiderSurfaceData)
                ResetSpiderSurfaceState();

            if (useSpiderWallClimb && spiderPounceState != 0 && now <= jumpBufferUntil && now >= nextJumpAt)
            {
                spiderPounceState = 0;
                spiderPounceTimer = 0f;
            }
            if (isSpiderMode && !isFlying && spiderPounceState != 0)
            {
                Vector3 curPosW = puppetVirtualMode ? puppetWsPos : rb.transform.position;
                Vector3 bodyOffP = puppetVirtualMode ? Vector3.zero : (bodyPos - curPosW);
                Vector3 curNormP = SpiderSurfNormal.sqrMagnitude > 0.001f ? SpiderSurfNormal.normalized : Vector3.up;
                spiderPounceTimer += dt;
                float pHeight = spiderPounceState == 1 ? (0.34f * scale) : (0.54f * scale);
                float pPitch = spiderPounceState == 1 ? 84f : 76f;

                if (spiderPounceState == 1)
                {
                    spiderSurfVelocity = Vector3.Lerp(spiderSurfVelocity, Vector3.zero, 1f - Mathf.Exp(-18f * dt));
                    horizVelocity = Vector3.zero;
                    verticalVelocity = 0f;
                    if (useSpiderWallClimb && Physics.Raycast(bodyPos + curNormP * (0.35f * scale), -curNormP, out RaycastHit coilHit, 1.3f * scale, layers, QueryTriggerInteraction.Ignore))
                    {
                        Vector3 snapC = coilHit.point + curNormP * pHeight;
                        bodyPos = Vector3.Lerp(bodyPos, snapC, 1f - Mathf.Exp(-18f * dt));
                        if (puppetVirtualMode) puppetWsPos = bodyPos;
                        else rb.transform.position = bodyPos - bodyOffP;
                    }
                    else if (hitGround)
                    {
                        Vector3 snapC = new Vector3(bodyPos.x, groundHit.point.y + pHeight, bodyPos.z);
                        bodyPos = Vector3.Lerp(bodyPos, snapC, 1f - Mathf.Exp(-18f * dt));
                        if (puppetVirtualMode) puppetWsPos = bodyPos;
                        else rb.transform.position = bodyPos - bodyOffP;
                    }
                    if (spiderPounceTimer >= 0.14f)
                    {
                        spiderPounceState = 2;
                        spiderPounceTimer = 0f;
                        isGrounded = false;
                        spiderWaitForNormalGround = false;
                        spiderPounceAimDir = aimForward;
                        spiderPounceVel = spiderPounceAimDir * (13.2f * scale) + Vector3.up * (3.2f * scale) + (useSpiderWallClimb ? curNormP * (2.4f * scale) : Vector3.zero);
                        spiderSurfVelocity = spiderPounceVel;
                        verticalVelocity = spiderPounceVel.y;
                        EmitSpiderSkitterTap(true, false, 0.12f);
                    }
                }
                else
                {
                    spiderPounceVel.y = Mathf.Max(-26f * scale, spiderPounceVel.y - 16.5f * scale * dt);
                    Vector3 pDelta = spiderPounceVel * dt;
                    float pDist = pDelta.magnitude;
                    bool stuck = false;
                    RaycastHit pHit = default;
                    if (pDist > 0.001f &&
                        Physics.SphereCast(bodyPos, 0.22f * scale, pDelta / pDist, out pHit, pDist + 0.10f * scale, layers, QueryTriggerInteraction.Ignore) &&
                        !(spiderPounceTimer < 0.03f && Vector3.Angle(pHit.normal, curNormP) < 35f))
                    {
                        if (useSpiderWallClimb || pHit.normal.y >= 0.70f)
                        {
                            stuck = true;
                        }
                        else
                        {
                            spiderPounceVel = Vector3.ProjectOnPlane(spiderPounceVel, pHit.normal);
                            pDelta = spiderPounceVel * dt;
                        }
                    }
                    if (!stuck && spiderPounceTimer >= 0.05f && spiderPounceVel.y <= 0f &&
                        Physics.Raycast(bodyPos + Vector3.up * (0.35f * scale), Vector3.down, out RaycastHit pFloor, 0.85f * scale, layers, QueryTriggerInteraction.Ignore) &&
                        pFloor.normal.y >= 0.70f)
                    {
                        pHit = pFloor;
                        stuck = true;
                    }

                    if (stuck)
                    {
                        Vector3 newN = pHit.normal.normalized;
                        SpiderSurfNormal = newN;
                        SpiderBackNormal = newN;
                        curNormP = newN;
                        spiderSurfForward = ProjectTangent(spiderPounceAimDir, newN, fwd);
                        spiderBackForward = spiderSurfForward;
                        bodyPos = pHit.point + newN * (0.54f * scale);
                        if (puppetVirtualMode) puppetWsPos = bodyPos;
                        else rb.transform.position = bodyPos - bodyOffP;
                        spiderSurfVelocity = Vector3.zero;
                        horizVelocity = Vector3.zero;
                        verticalVelocity = 0f;
                        isGrounded = true;
                        lastGroundedAt = now;
                        spiderWaitForNormalGround = false;
                        spiderFootInit = false;
                        spiderPounceState = 0;
                        spiderPounceTimer = 0f;
                        EmitSpiderSkitterTap(true, true, 0.14f);
                        nextSpiderSkitterAt = -10f;
                        EmitSpiderSkitterTap(false, false, 0.12f);
                    }
                    else
                    {
                        bodyPos += pDelta;
                        if (puppetVirtualMode) puppetWsPos = bodyPos;
                        else rb.transform.position = bodyPos - bodyOffP;
                        spiderSurfVelocity = spiderPounceVel;
                        horizVelocity = new Vector3(spiderPounceVel.x, 0f, spiderPounceVel.z);
                        verticalVelocity = spiderPounceVel.y;
                        spiderSurfForward = ProjectTangent(spiderPounceAimDir, curNormP, fwd);
                        if (spiderPounceTimer >= 1.10f)
                        {
                            spiderPounceState = 0;
                            spiderPounceTimer = 0f;
                            spiderFootInit = false;
                        }
                    }
                }

                CurrentBodyPitchDeg = pPitch;
                CurrentBodyRollDeg = 0f;
                CurrentAnimState = WalkSimAnimState.Spider;
                currentHeightOffset = pHeight;
                if (!puppetVirtualMode) RecordWalkSimRbPos(rb);
                Vector3 pOrigin = (IsPuppetRideActive || puppetVirtualMode) ? bodyPos : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : bodyPos);
                float pGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                UpdateSpiderSurfaceFrameAndFeet(pOrigin, curNormP, spiderSurfForward, CurrentBodyPitchDeg, CurrentBodyRollDeg,
                    walkPhase + spiderTurnStepPhase, 0.8f, pGap, scale, layers, dt);
                if (!puppetVirtualMode)
                {
                    if (usingBotLegs)
                        AnimateUpperArmsForBotLegs(refTf, spiderSurfForward, Vector3.Cross(curNormP, spiderSurfForward).normalized, scale, false, false, false, dt, now);
                    else
                        AnimateFeet(refTf, spiderSurfForward, Vector3.Cross(curNormP, spiderSurfForward).normalized, layers, scale, false, false, false, dt, now);
                }
                return;
            }

            if (useSpiderWallClimb)
            {
                float spPitch = Mathf.Lerp(76f, 80f, spiderStalkBlend) * spEaseNow;
                float spHeight = Mathf.Lerp(standHeight, Mathf.Lerp(0.54f, 0.43f, spiderStalkBlend) * scale, spEaseNow);
                Vector3 curPosW = puppetVirtualMode ? puppetWsPos : rb.transform.position;
                Vector3 bodyOff = puppetVirtualMode ? Vector3.zero : (bodyPos - curPosW);

                // Smoothly unwind from wall/ceiling back to upright standing when exiting Spider Mode
                if (spiderExiting)
                {
                    if (now <= jumpBufferUntil && now >= nextJumpAt)
                    {
                        spiderTransitionBlend = 0f;
                        spiderActive = false;
                        spiderExiting = false;
                        spPitch = 0f;
                        ResetSpiderSurfaceState();
                        if (!puppetVirtualMode) ResetLocalHeadRigRotation();
                    }
                    else
                    {
                        Vector3 exitNorm = Vector3.Slerp(Vector3.up, spiderExitStartNorm, spEaseNow).normalized;
                        Vector3 exitFwd = ProjectTangent(fwd, exitNorm, Vector3.forward);
                        Vector3 nextExitPos = bodyPos;
                        if (spiderExitStartNorm.y < 0.70f)
                        {
                            Vector3 pushH = new Vector3(spiderExitStartNorm.x, 0f, spiderExitStartNorm.z);
                            if (pushH.sqrMagnitude > 0.01f)
                                nextExitPos += pushH.normalized * (0.65f * scale * dt);
                        }
                        if (hitGround && spEaseNow < 0.75f)
                        {
                            float targetY = groundHit.point.y + spHeight;
                            nextExitPos.y = Mathf.Lerp(nextExitPos.y, targetY, 1f - Mathf.Exp(-14f * dt));
                        }
                        else if (!hitGround)
                        {
                            verticalVelocity = Mathf.Max(-20f * scale, verticalVelocity - 16f * scale * dt);
                            nextExitPos.y += verticalVelocity * dt;
                        }
                        if (puppetVirtualMode) puppetWsPos = nextExitPos;
                        else rb.transform.position = nextExitPos - bodyOff;
                        bodyPos = nextExitPos;
                        CurrentBodyPitchDeg = spPitch;
                        CurrentBodyRollDeg = 0f;
                        CurrentAnimState = WalkSimAnimState.Spider;
                        currentHeightOffset = spHeight;
                        if (!puppetVirtualMode) RecordWalkSimRbPos(rb);
                        Vector3 exitOrigin = (IsPuppetRideActive || puppetVirtualMode) ? bodyPos : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : bodyPos);
                        float exitGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                        UpdateSpiderSurfaceFrameAndFeet(exitOrigin, exitNorm, exitFwd, CurrentBodyPitchDeg, 0f,
                            walkPhase + spiderTurnStepPhase, 0f, exitGap, scale, layers, dt);
                        if (!puppetVirtualMode)
                        {
                            if (usingBotLegs)
                                AnimateUpperArmsForBotLegs(refTf, exitFwd, Vector3.Cross(exitNorm, exitFwd).normalized, scale, false, false, false, dt, now);
                            else
                                AnimateFeet(refTf, exitFwd, Vector3.Cross(exitNorm, exitFwd).normalized, layers, scale, false, false, false, dt, now);
                        }
                        return;
                    }
                }

                // Jump preserves your launch surface rotation and smoothly blends onto the next surface (walls, trees, ramps, ceilings, floors)
                if (now <= jumpBufferUntil && now >= nextJumpAt &&
                    (isGrounded || (now - lastGroundedAt) <= 0.18f || (SpiderSurfNormal.sqrMagnitude > 0.001f && SpiderSurfNormal.y < 0.72f)))
                {
                    Vector3 prevNorm = SpiderSurfNormal.sqrMagnitude > 0.001f ? SpiderSurfNormal.normalized : Vector3.up;
                    float ch = spiderPendingJumpCharge;
                    spiderPendingJumpCharge = 0f;
                    // Keep exact launch surface orientation & forward tangent on takeoff
                    SpiderSurfNormal = prevNorm;
                    SpiderBackNormal = prevNorm;
                    spiderBackForward = spiderSurfForward;
                    spiderFootInit = false;
                    jumpBufferUntil = -10f;
                    nextJumpAt = now + 0.30f;
                    jumpLockoutUntil = now + 0.14f;
                    spiderWaitForNormalGround = true;
                    isGrounded = false;
                    Vector3 wallPush = Vector3.zero;
                    if (prevNorm.y < 0.72f)
                    {
                        spiderDetachUntil = now + Mathf.Lerp(0.18f, 0.22f, ch);
                        if ((hasMoveInput || ch >= 0.20f) && Vector3.Dot(aimForward, prevNorm) > 0.15f)
                        {
                            // Wall-to-wall / wall-to-ceiling aimed leap (charge boosts range & height)
                            spiderSurfVelocity = aimForward * (Mathf.Lerp(6.8f, 13.5f, ch) * scale)
                                               + Vector3.up * (Mathf.Lerp(4.4f, 8.2f, ch) * scale)
                                               + prevNorm * (Mathf.Lerp(2.0f, 2.8f, ch) * scale);
                            wallPush = prevNorm;
                        }
                        else
                        {
                            wallPush = new Vector3(prevNorm.x, 0f, prevNorm.z);
                            if (wallPush.sqrMagnitude > 0.01f)
                                wallPush = wallPush.normalized * (Mathf.Lerp(3.8f, 5.4f, ch) * scale);
                            float jumpVy = prevNorm.y < -0.35f ? (-1.5f * scale) : (Mathf.Lerp(7.6f, 14.5f, ch) * scale);
                            spiderSurfVelocity = new Vector3(spiderSurfVelocity.x * 0.45f, 0f, spiderSurfVelocity.z * 0.45f) + wallPush + Vector3.up * jumpVy;
                        }
                    }
                    else
                    {
                        float jumpVy = Mathf.Lerp(8.2f, 15.6f, ch) * scale;
                        spiderDetachUntil = now + Mathf.Lerp(0.12f, 0.18f, ch);
                        float targetH = (ch >= 0.20f ? Mathf.Lerp(5.8f, 9.2f, ch) : (keyShift ? 8.2f : 5.6f)) * speedMult * scale;
                        Vector3 launchHoriz = hasMoveInput
                            ? Vector3.Lerp(new Vector3(spiderSurfVelocity.x, 0f, spiderSurfVelocity.z), inputDir * targetH, 0.65f)
                            : (ch >= 0.20f && aimForward.y < 0.75f
                                ? fwd * (Mathf.Lerp(0f, 4.5f, ch) * scale)
                                : new Vector3(spiderSurfVelocity.x * 0.90f, 0f, spiderSurfVelocity.z * 0.90f));
                        spiderSurfVelocity = new Vector3(launchHoriz.x, jumpVy, launchHoriz.z);
                    }
                    verticalVelocity = spiderSurfVelocity.y;
                    Vector3 clearOff = Vector3.up * (0.08f * scale) + (wallPush.sqrMagnitude > 0.01f ? wallPush.normalized * (0.08f * scale) : Vector3.zero);
                    bodyPos += clearOff;
                    if (puppetVirtualMode) puppetWsPos = bodyPos;
                    else rb.transform.position = bodyPos - bodyOff;
                    if (ch >= 0.20f && !spiderStalking)
                        EmitSpiderSkitterTap(true, true, 0.14f);
                    else if (FootstepSfxEnabled)
                        PlayLocalFootTap(true, 0.24f);
                }

                float moveZ = Vector3.Dot(inputDir, fwd);
                float moveX = Vector3.Dot(inputDir, right);
                Vector3 curNorm = SpiderSurfNormal.sqrMagnitude > 0.001f ? SpiderSurfNormal.normalized : Vector3.up;

                // Project look direction onto current crawl surface; if staring straight at a wall, climb UP it when pressing W
                Vector3 surfFwdIn = Vector3.ProjectOnPlane(aimForward, curNorm);
                if (surfFwdIn.sqrMagnitude < (Mathf.Abs(curNorm.y) < 0.5f ? 0.16f : 0.09f))
                    surfFwdIn = Vector3.ProjectOnPlane(Vector3.up, curNorm);
                surfFwdIn = ProjectTangent(surfFwdIn, curNorm, spiderSurfForward);
                Vector3 surfRightIn = Vector3.Cross(curNorm, surfFwdIn).normalized;

                Vector3 desiredCrawlDir = surfFwdIn * moveZ + surfRightIn * moveX;
                bool hasCrawlInput = desiredCrawlDir.sqrMagnitude > 0.002f;
                if (hasCrawlInput) desiredCrawlDir.Normalize();

                if (now >= spiderDetachUntil && !spiderWaitForNormalGround)
                {
                    Vector3 probeDir = hasCrawlInput ? desiredCrawlDir : ProjectTangent(spiderSurfForward, curNorm, surfFwdIn);
                    bool wallMatched = false;
                    RaycastHit fwdHit = default;

                    // Compute 4-foot average normal so the torso follows where the legs have already stepped
                    Vector3 footAvgNorm = curNorm;
                    bool frontOnNewSurf = false;
                    if (HasSpiderSurfaceData)
                    {
                        Vector3 sumN = SpiderNormFL + SpiderNormFR + SpiderNormBL + SpiderNormBR;
                        if (sumN.sqrMagnitude > 0.001f)
                            footAvgNorm = sumN.normalized;
                        frontOnNewSurf = Vector3.Angle(curNorm, SpiderNormFL) > 18f || Vector3.Angle(curNorm, SpiderNormFR) > 18f;
                    }

                    // 1) Forward wall / steep slope / ceiling transition probe (legs-first, smooth torso follow-through)
                    if (hasCrawlInput)
                    {
                        bool fHit = Physics.SphereCast(bodyPos, 0.18f * scale, probeDir, out fwdHit, 1.10f * scale, layers, QueryTriggerInteraction.Ignore);
                        if (!fHit)
                            fHit = Physics.Raycast(bodyPos, probeDir, out fwdHit, 1.10f * scale, layers, QueryTriggerInteraction.Ignore);
                        if (fHit && fwdHit.distance <= spHeight + 0.16f * scale && Vector3.Angle(curNorm, fwdHit.normal) > 22f)
                        {
                            Vector3 wallTargetN = fwdHit.normal.normalized;
                            if (fwdHit.distance > spHeight + 0.04f * scale)
                                wallTargetN = Vector3.Slerp(footAvgNorm, wallTargetN, 0.55f).normalized;
                            Vector3 newN = Vector3.Slerp(curNorm, wallTargetN, 1f - Mathf.Exp(-8.0f * dt)).normalized;
                            Quaternion rotN = Quaternion.FromToRotation(curNorm, newN);
                            spiderSurfForward = ProjectTangent(rotN * spiderSurfForward, newN, rotN * surfFwdIn);
                            spiderSurfVelocity = rotN * spiderSurfVelocity;
                            curNorm = newN;
                            wallMatched = true;
                        }
                        else if (frontOnNewSurf)
                        {
                            // Front legs already stepped onto the wall/slope — begin tilting torso smoothly to follow them
                            Vector3 newN = Vector3.Slerp(curNorm, footAvgNorm, 1f - Mathf.Exp(-5.5f * dt)).normalized;
                            Quaternion rotN = Quaternion.FromToRotation(curNorm, newN);
                            spiderSurfForward = ProjectTangent(rotN * spiderSurfForward, newN, rotN * surfFwdIn);
                            spiderSurfVelocity = rotN * spiderSurfVelocity;
                            curNorm = newN;
                        }
                    }

                    // 2) Under-surface cling probe (works for floors, ramps, walls, and upside-down ceilings)
                    bool uHit = Physics.Raycast(bodyPos + curNorm * (0.35f * scale), -curNorm, out RaycastHit underHit, 1.60f * scale, layers, QueryTriggerInteraction.Ignore);
                    if (!uHit)
                        uHit = Physics.SphereCast(bodyPos + curNorm * (0.35f * scale), 0.16f * scale, -curNorm, out underHit, 1.50f * scale, layers, QueryTriggerInteraction.Ignore);

                    // 3) Convex edge-wrap probes when cresting a ledge, table rim, box, rock, or corner
                    bool wrappedEdge = false;
                    if (!uHit && !wallMatched)
                    {
                        Vector3 wrapDir = hasCrawlInput
                            ? desiredCrawlDir
                            : (spiderSurfVelocity.sqrMagnitude > 0.04f
                                ? Vector3.ProjectOnPlane(spiderSurfVelocity, curNorm).normalized
                                : ProjectTangent(spiderSurfForward, curNorm, surfFwdIn));
                        if (wrapDir.sqrMagnitude > 0.001f)
                        {
                            // a) Multi-depth back-sweep SphereCast/Raycast
                            float[] wrapDepths = { spHeight + 0.24f * scale, spHeight + 0.58f * scale };
                            for (int dIdx = 0; dIdx < wrapDepths.Length && !uHit; dIdx++)
                            {
                                Vector3 wrapOrigin = bodyPos + wrapDir * (0.34f * scale) - curNorm * wrapDepths[dIdx];
                                if (Physics.SphereCast(wrapOrigin, 0.14f * scale, -wrapDir, out underHit, 1.20f * scale, layers, QueryTriggerInteraction.Ignore) ||
                                    Physics.Raycast(wrapOrigin, -wrapDir, out underHit, 1.20f * scale, layers, QueryTriggerInteraction.Ignore))
                                {
                                    uHit = true;
                                    wrappedEdge = true;
                                }
                            }
                            // b) Diagonal wrap-around SphereCast
                            if (!uHit)
                            {
                                Vector3 diagOrigin = bodyPos + wrapDir * (0.28f * scale) - curNorm * (0.22f * scale);
                                Vector3 diagDir = (-curNorm * 0.78f - wrapDir * 0.62f).normalized;
                                if (Physics.SphereCast(diagOrigin, 0.14f * scale, diagDir, out underHit, 1.35f * scale, layers, QueryTriggerInteraction.Ignore))
                                {
                                    uHit = true;
                                    wrappedEdge = true;
                                }
                            }
                        }
                        // c) Top-of-object downward catch
                        if (!uHit && (curNorm.y < 0.72f || spiderSurfVelocity.y > 0.05f))
                        {
                            if (Physics.SphereCast(bodyPos + Vector3.up * (0.28f * scale), 0.16f * scale, Vector3.down, out underHit, spHeight + 0.80f * scale, layers, QueryTriggerInteraction.Ignore) &&
                                underHit.normal.y >= 0.45f)
                            {
                                uHit = true;
                                wrappedEdge = true;
                            }
                        }
                    }

                    if (uHit || wallMatched)
                    {
                        isGrounded = true;
                        lastGroundedAt = now;
                        verticalVelocity = 0f;
                        // Smoothly blend torso normal with under-surface + 4-foot average (never fight a wall climb or edge wrap)
                        if (uHit && !wallMatched)
                        {
                            Vector3 underTargetN = (wrappedEdge || !HasSpiderSurfaceData)
                                ? underHit.normal.normalized
                                : Vector3.Slerp(underHit.normal.normalized, footAvgNorm, 0.30f).normalized;
                            float blendRate = wrappedEdge ? 12.5f : 8.5f;
                            Vector3 newN = Vector3.Slerp(curNorm, underTargetN, 1f - Mathf.Exp(-blendRate * dt)).normalized;
                            Quaternion rotN = Quaternion.FromToRotation(curNorm, newN);
                            spiderSurfForward = ProjectTangent(rotN * spiderSurfForward, newN, rotN * surfFwdIn);
                            spiderSurfVelocity = wrappedEdge
                                ? Vector3.ProjectOnPlane(spiderSurfVelocity, newN)
                                : rotN * spiderSurfVelocity;
                            curNorm = newN;
                        }

                        surfFwdIn = ProjectTangent(Vector3.ProjectOnPlane(aimForward, curNorm).sqrMagnitude >= (Mathf.Abs(curNorm.y) < 0.5f ? 0.16f : 0.09f) ? aimForward : Vector3.up, curNorm, spiderSurfForward);
                        surfRightIn = Vector3.Cross(curNorm, surfFwdIn).normalized;
                        desiredCrawlDir = surfFwdIn * moveZ + surfRightIn * moveX;
                        bool hasDesCrawl = desiredCrawlDir.sqrMagnitude > 0.002f;
                        if (hasDesCrawl) desiredCrawlDir.Normalize();

                        // Track recent Shift-sprint momentum for Skid-Stop Brake
                        if (keyShift && spiderSurfVelocity.magnitude >= 6.8f * speedMult * scale)
                        {
                            spiderFastSprintTimer = 0.22f;
                            spiderLastFastDir = spiderSurfVelocity.normalized;
                            spiderLastFastSpeed = spiderSurfVelocity.magnitude;
                        }
                        else
                        {
                            spiderFastSprintTimer = Mathf.Max(0f, spiderFastSprintTimer - dt);
                        }
                        bool brakeTriggerW = spiderSkidTimer <= 0f && spiderFastSprintTimer > 0f && !spiderStalking &&
                                             (!hasDesCrawl || Vector3.Dot(desiredCrawlDir, spiderLastFastDir) < -0.50f);
                        if (brakeTriggerW)
                        {
                            spiderSkidTimer = 0.36f;
                            spiderSkidDir = ProjectTangent(spiderLastFastDir, curNorm, spiderSurfForward);
                            spiderSkidSpeed = spiderLastFastSpeed;
                            spiderFastSprintTimer = 0f;
                            nextSpiderSkidTapAt = now;
                        }

                        if (spiderSkidTimer > 0f)
                        {
                            if (spiderStalking || (keyShift && hasDesCrawl && Vector3.Dot(desiredCrawlDir, spiderSkidDir) > 0.5f))
                            {
                                spiderSkidTimer = 0f;
                                spiderFootInit = false;
                            }
                            else
                            {
                                spiderSkidSpeed = Mathf.Max(0f, spiderSkidSpeed - 21.5f * scale * dt);
                                spiderSkidDir = ProjectTangent(spiderSkidDir, curNorm, spiderSurfForward);
                                spiderSurfVelocity = spiderSkidDir * spiderSkidSpeed;
                                spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, surfFwdIn);
                                spiderSkidTimer -= dt;
                                if (now >= nextSpiderSkidTapAt && spiderSkidSpeed > 1.2f * scale)
                                {
                                    nextSpiderSkidTapAt = now + 0.09f;
                                    EmitSpiderSkitterTap(true, (Time.frameCount & 1) == 0, 0.11f);
                                }
                                if (spiderSkidTimer <= 0f || spiderSkidSpeed < 0.7f * scale)
                                {
                                    spiderSkidTimer = 0f;
                                    spiderFootInit = false;
                                }
                            }
                        }
                        else if (hasDesCrawl)
                        {
                            float spSpd = (keyShift ? 9.2f : (spiderStalking ? 1.8f : 4.4f)) * Mathf.Lerp(1f, 0.28f, spiderChargeCoil) * speedMult * scale;
                            Vector3 targetVel = desiredCrawlDir * spSpd;
                            spiderSurfVelocity = Vector3.Lerp(spiderSurfVelocity, targetVel, 1f - Mathf.Exp(-16f * dt));
                            float absMoveX = Mathf.Abs(moveX);
                            float absMoveZ = Mathf.Abs(moveZ);
                            bool crabStrafe = absMoveX > 0.25f && absMoveX >= absMoveZ * 0.85f;
                            bool backingUp = moveZ < -0.25f && absMoveZ > absMoveX;
                            Vector3 targetSurfFwd = (crabStrafe || backingUp) ? surfFwdIn : desiredCrawlDir;
                            spiderSurfForward = Vector3.Slerp(ProjectTangent(spiderSurfForward, curNorm, surfFwdIn), targetSurfFwd, 1f - Mathf.Exp(-9f * dt)).normalized;
                        }
                        else
                        {
                            spiderSurfVelocity = Vector3.Lerp(spiderSurfVelocity, Vector3.zero, 1f - Mathf.Exp(-14f * dt));
                            spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, surfFwdIn);
                        }

                        Vector3 moveDelta = Vector3.ProjectOnPlane(spiderSurfVelocity, curNorm) * dt;
                        float moveDist = moveDelta.magnitude;
                        if (moveDist > 0.0005f)
                        {
                            if (Physics.SphereCast(bodyPos, 0.20f * scale, moveDelta / moveDist, out RaycastHit obsHit, moveDist + 0.04f * scale, layers, QueryTriggerInteraction.Ignore))
                            {
                                moveDelta = Vector3.ProjectOnPlane(moveDelta, obsHit.normal);
                            }
                        }

                        Vector3 targetBodyPos = bodyPos + moveDelta;
                        if (wallMatched)
                        {
                            // Gentle clearance pushout instead of harshly snapping the rig sideways onto the wall
                            Vector3 wNorm = fwdHit.normal.normalized;
                            float wallClear = Vector3.Dot(targetBodyPos - fwdHit.point, wNorm);
                            if (wallClear < spHeight)
                            {
                                Vector3 pushTarget = targetBodyPos + wNorm * (spHeight - wallClear);
                                targetBodyPos = Vector3.Lerp(targetBodyPos, pushTarget, 1f - Mathf.Exp(-10f * dt));
                            }
                            else if (uHit)
                            {
                                Vector3 cornerTarget = underHit.point + curNorm * spHeight + moveDelta;
                                targetBodyPos = Vector3.Lerp(targetBodyPos, cornerTarget, 1f - Mathf.Exp(-9f * dt));
                            }
                        }
                        else if (uHit)
                        {
                            Vector3 snapBodyPos = underHit.point + curNorm * spHeight + moveDelta;
                            targetBodyPos = Vector3.Lerp(targetBodyPos, snapBodyPos, 1f - Mathf.Exp(-12f * dt));
                        }
                        if (puppetVirtualMode) puppetWsPos = targetBodyPos;
                        else rb.transform.position = targetBodyPos - bodyOff;
                        bodyPos = targetBodyPos;
                    }
                    else
                    {
                        // Mid-air fallback (non-jump): never auto-launch upward when losing surface contact
                        isGrounded = false;
                        if (spiderSurfVelocity.y > 0f)
                            spiderSurfVelocity.y = 0f;
                        if (curNorm.y < 0.60f)
                        {
                            float horizDamp = 1f - Mathf.Exp(-10f * dt);
                            spiderSurfVelocity.x = Mathf.Lerp(spiderSurfVelocity.x, 0f, horizDamp);
                            spiderSurfVelocity.z = Mathf.Lerp(spiderSurfVelocity.z, 0f, horizDamp);
                        }
                        spiderSurfVelocity.y = Mathf.Max(-26f * scale, spiderSurfVelocity.y - 18.5f * scale * dt);
                        Vector3 nextAirBody = bodyPos + spiderSurfVelocity * dt;
                        if (Physics.Raycast(nextAirBody + Vector3.up * (0.35f * scale), Vector3.down, out RaycastHit dropHit, spHeight + 0.45f * scale, layers, QueryTriggerInteraction.Ignore) &&
                            nextAirBody.y <= dropHit.point.y + spHeight + 0.08f * scale)
                        {
                            Vector3 dropN = dropHit.normal.normalized;
                            curNorm = Vector3.Slerp(curNorm, dropN, 1f - Mathf.Exp(-14f * dt)).normalized;
                            spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, fwd);
                            nextAirBody = dropHit.point + dropN * spHeight;
                            spiderSurfVelocity = Vector3.ProjectOnPlane(spiderSurfVelocity, dropN);
                            verticalVelocity = 0f;
                            isGrounded = true;
                            lastGroundedAt = now;
                        }
                        else
                        {
                            verticalVelocity = spiderSurfVelocity.y;
                            curNorm = Vector3.Slerp(curNorm, Vector3.up, 1f - Mathf.Exp(-5f * dt)).normalized;
                            spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, fwd);
                        }
                        if (puppetVirtualMode) puppetWsPos = nextAirBody;
                        else rb.transform.position = nextAirBody - bodyOff;
                        bodyPos = nextAirBody;
                    }
                }
                else
                {
                    // Airborne jump arc: hold launch rotation, predictively pre-align to upcoming surface, and seamlessly blend on landing
                    isGrounded = false;
                    Vector3 airTargetHoriz = inputDir * ((keyShift ? 8.2f : 5.6f) * speedMult * scale);
                    Vector3 curHoriz = new Vector3(spiderSurfVelocity.x, 0f, spiderSurfVelocity.z);
                    curHoriz = Vector3.Lerp(curHoriz, airTargetHoriz, 1f - Mathf.Exp(-6.5f * dt));
                    spiderSurfVelocity.x = curHoriz.x;
                    spiderSurfVelocity.z = curHoriz.z;
                    spiderSurfVelocity.y = Mathf.Max(-26f * scale, spiderSurfVelocity.y - 18.5f * scale * dt);
                    verticalVelocity = spiderSurfVelocity.y;

                    Vector3 airDelta = spiderSurfVelocity * dt;
                    Vector3 nextAirBody = bodyPos + airDelta;
                    bool latchedAny = false;
                    RaycastHit jumpHit = default;

                    if (now >= spiderDetachUntil)
                    {
                        float airDist = airDelta.magnitude;
                        // 1) 3D flight-path SphereCast catches walls, trees, ramps, ledges, ceilings, and floors
                        if (airDist > 0.001f &&
                            Physics.SphereCast(bodyPos, 0.24f * scale, airDelta / airDist, out jumpHit, airDist + 0.14f * scale, layers, QueryTriggerInteraction.Ignore))
                        {
                            latchedAny = true;
                        }
                        // 2) Directional WASD wall/tree probe
                        if (!latchedAny && hasMoveInput &&
                            Physics.SphereCast(bodyPos, 0.22f * scale, inputDir, out jumpHit, 0.52f * scale, layers, QueryTriggerInteraction.Ignore))
                        {
                            latchedAny = true;
                        }
                        // 3) Overhead ceiling probe while ascending
                        if (!latchedAny && spiderSurfVelocity.y > 0f &&
                            Physics.SphereCast(bodyPos, 0.22f * scale, Vector3.up, out jumpHit, 0.52f * scale, layers, QueryTriggerInteraction.Ignore))
                        {
                            latchedAny = true;
                        }
                        // 4) Downward ground/slope probe while descending or hovering near floor
                        if (!latchedAny && spiderSurfVelocity.y <= 0.1f &&
                            Physics.Raycast(bodyPos + Vector3.up * (0.4f * scale), Vector3.down, out jumpHit, spHeight + 0.85f * scale, layers, QueryTriggerInteraction.Ignore) &&
                            nextAirBody.y <= jumpHit.point.y + spHeight + 0.15f * scale)
                        {
                            latchedAny = true;
                        }

                        // Predictive look-ahead rotation alignment when approaching the next surface
                        if (!latchedAny)
                        {
                            bool hasPred = false;
                            RaycastHit predHit = default;
                            if (airDist > 0.001f &&
                                Physics.SphereCast(bodyPos, 0.24f * scale, airDelta / airDist, out predHit, Mathf.Max(airDist + 1.8f * scale, 2.4f * scale), layers, QueryTriggerInteraction.Ignore))
                            {
                                hasPred = true;
                            }
                            if (!hasPred && hasMoveInput &&
                                Physics.SphereCast(bodyPos, 0.22f * scale, inputDir, out predHit, 1.8f * scale, layers, QueryTriggerInteraction.Ignore))
                            {
                                hasPred = true;
                            }
                            if (!hasPred && spiderSurfVelocity.y > 0f &&
                                Physics.SphereCast(bodyPos, 0.22f * scale, Vector3.up, out predHit, 1.8f * scale, layers, QueryTriggerInteraction.Ignore))
                            {
                                hasPred = true;
                            }
                            if (!hasPred && spiderSurfVelocity.y <= 0.1f &&
                                Physics.Raycast(bodyPos + Vector3.up * (0.4f * scale), Vector3.down, out predHit, spHeight + 2.4f * scale, layers, QueryTriggerInteraction.Ignore))
                            {
                                hasPred = true;
                            }

                            if (hasPred)
                            {
                                Vector3 targetN = predHit.normal.normalized;
                                float closeness = 1f - Mathf.Clamp01(predHit.distance / (2.4f * scale));
                                float alignRate = Mathf.Lerp(6.5f, 22f, closeness);
                                Vector3 newN = Vector3.Slerp(curNorm, targetN, 1f - Mathf.Exp(-alignRate * dt)).normalized;
                                Quaternion rotDelta = Quaternion.FromToRotation(curNorm, newN);
                                Vector3 aimDir = hasMoveInput ? inputDir : aimForward;
                                Vector3 rotFwd = ProjectTangent(rotDelta * spiderSurfForward, newN, aimDir);
                                Vector3 targetFwd = ProjectTangent(aimDir, newN, rotFwd);
                                spiderSurfForward = Vector3.Slerp(rotFwd, targetFwd, 1f - Mathf.Exp(-alignRate * 0.7f * dt)).normalized;
                                curNorm = newN;
                            }
                            else if (now >= spiderDetachUntil + 0.35f && spiderSurfVelocity.y < -4.0f * scale)
                            {
                                // Only gently drift upright during a long open-air drop
                                Vector3 newN = Vector3.Slerp(curNorm, Vector3.up, 1f - Mathf.Exp(-2.5f * dt)).normalized;
                                Quaternion rotDelta = Quaternion.FromToRotation(curNorm, newN);
                                spiderSurfForward = ProjectTangent(rotDelta * spiderSurfForward, newN, fwd);
                                curNorm = newN;
                            }
                        }
                    }
                    else
                    {
                        // During brief takeoff clearance window, prevent clipping through adjacent walls AND ceilings
                        float airDistFull = airDelta.magnitude;
                        if (airDistFull > 0.001f &&
                            Physics.SphereCast(bodyPos, 0.20f * scale, airDelta / airDistFull, out RaycastHit airWallHit, airDistFull + 0.04f * scale, layers, QueryTriggerInteraction.Ignore) &&
                            Vector3.Angle(airWallHit.normal, curNorm) > 35f)
                        {
                            airDelta = Vector3.ProjectOnPlane(airDelta, airWallHit.normal);
                            spiderSurfVelocity = Vector3.ProjectOnPlane(spiderSurfVelocity, airWallHit.normal);
                            verticalVelocity = spiderSurfVelocity.y;
                            nextAirBody = bodyPos + airDelta;
                        }
                    }

                    if (latchedAny)
                    {
                        Vector3 hitN = jumpHit.normal.normalized;
                        float remAng = Vector3.Angle(curNorm, hitN);
                        Vector3 landN = remAng <= 14f ? hitN : Vector3.Slerp(curNorm, hitN, remAng > 40f ? 0.45f : 0.35f).normalized;
                        Quaternion landRot = Quaternion.FromToRotation(curNorm, landN);
                        Vector3 aimFwd = hasMoveInput ? inputDir : aimForward;
                        Vector3 carriedFwd = ProjectTangent(landRot * spiderSurfForward, landN, aimFwd);
                        spiderSurfForward = Vector3.Slerp(carriedFwd, ProjectTangent(aimFwd, landN, carriedFwd), 0.35f).normalized;
                        curNorm = landN;
                        SpiderSurfNormal = landN;
                        SpiderBackNormal = landN;
                        spiderBackForward = spiderSurfForward;
                        Vector3 targetLandPos = jumpHit.point + hitN * spHeight;
                        nextAirBody = Vector3.Lerp(nextAirBody, targetLandPos, 0.50f);
                        float minClear = Vector3.Dot(nextAirBody - jumpHit.point, hitN);
                        if (minClear < spHeight * 0.65f)
                            nextAirBody += hitN * (spHeight * 0.65f - minClear);
                        spiderSurfVelocity = Vector3.ProjectOnPlane(spiderSurfVelocity, hitN) * 0.45f;
                        verticalVelocity = 0f;
                        isGrounded = true;
                        lastGroundedAt = now;
                        spiderWaitForNormalGround = false;
                        spiderFootInit = false;
                        if (!spiderStalking)
                            EmitSpiderSkitterTap(true, true, 0.12f);
                    }
                    else
                    {
                        SpiderSurfNormal = curNorm;
                        SpiderBackNormal = curNorm;
                        spiderBackForward = spiderSurfForward;
                    }
                    if (puppetVirtualMode) puppetWsPos = nextAirBody;
                    else rb.transform.position = nextAirBody - bodyOff;
                    bodyPos = nextAirBody;
                }

                float crawlSpd = spiderSurfVelocity.magnitude;
                bool spMoving = hasCrawlInput || crawlSpd > 0.20f * scale;
                float spRatio = Mathf.Clamp(crawlSpd / Mathf.Max(0.2f, 4.8f * speedMult * scale), 0f, 2.2f);
                float spCycleSpd = spMoving && isGrounded ? Mathf.Clamp(1.5f + spRatio * 2.1f, 1.5f, 5.2f) : 0f;
                if (spCycleSpd > 0f)
                    walkPhase = (walkPhase + spCycleSpd * dt) % 1f;
                CurrentWalkCycleSpeed = spCycleSpd;
                CurrentWalkPhase = walkPhase;
                CurrentHorizSpeedNorm = Mathf.Clamp(crawlSpd / Mathf.Max(0.1f, 8.8f * speedMult * scale), 0f, 1.5f);
                CurrentMoveDirX = moveX;
                CurrentMoveDirZ = moveZ;
                horizVelocity = new Vector3(spiderSurfVelocity.x, 0f, spiderSurfVelocity.z);
                prevHorizVelocity = horizVelocity;
                IsDecelerating = !hasCrawlInput && crawlSpd > 0.2f;
                idleBreathPhase = (idleBreathPhase + dt * 1.4f) % (Mathf.PI * 2f);
                if (!isGrounded && spiderSkidTimer > 0f)
                {
                    spiderSkidTimer = 0f;
                    spiderFootInit = false;
                }
                float skidBlendW = Mathf.Clamp01(spiderSkidTimer / 0.36f);
                float spHeightEff = spHeight - (0.11f * skidBlendW + 0.20f * spiderChargeCoil) * spEaseNow * scale;
                float spPitchEff = spPitch + (-12f * skidBlendW + 8f * spiderChargeCoil) * spEaseNow;
                currentHeightOffset = spHeightEff;

                float backAng = Vector3.Angle(spiderSurfForward, spiderBackForward);
                float spAmp = Mathf.Clamp01(Mathf.Max(spMoving ? Mathf.Clamp(CurrentHorizSpeedNorm * 1.15f, 0.35f, 1.25f) : 0f, backAng / 24f));
                CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, spPitchEff, 1f - Mathf.Exp(-12f * dt));
                float crabLeanW = (Mathf.Abs(moveX) > 0.2f ? -moveX * 7.5f : 0f) * spEaseNow;
                CurrentBodyRollDeg = Mathf.Lerp(CurrentBodyRollDeg, skidBlendW > 0.05f ? 0f : (Mathf.Sin(walkPhase * Mathf.PI * 2f) * (spiderStalking ? 2.5f : 5.0f) * spAmp + crabLeanW), 1f - Mathf.Exp(-12f * dt));
                CurrentAnimState = WalkSimAnimState.Spider;

                if (!puppetVirtualMode) RecordWalkSimRbPos(rb);
                Vector3 spiderOriginNow = (IsPuppetRideActive || puppetVirtualMode) ? bodyPos : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : bodyPos);
                float topGapNow = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                bool spiderAirAnimW = !isGrounded && (spiderWaitForNormalGround || now < spiderDetachUntil || (now - lastGroundedAt) > 0.15f);
                UpdateSpiderSurfaceFrameAndFeet(spiderOriginNow, curNorm, spiderSurfForward, CurrentBodyPitchDeg, CurrentBodyRollDeg,
                    walkPhase + spiderTurnStepPhase, spAmp, topGapNow, scale, layers, dt, isAirborne: spiderAirAnimW, isStalking: spiderStalking, stalkBlend: spiderStalkBlend, skidBlend: skidBlendW, skidDir: spiderSkidDir, chargeCoil: spiderChargeCoil);

                if (!puppetVirtualMode)
                {
                    if (usingBotLegs)
                        AnimateUpperArmsForBotLegs(refTf, spiderSurfForward, Vector3.Cross(curNorm, spiderSurfForward).normalized, scale, spMoving, keyShift, false, dt, now);
                    else
                        AnimateFeet(refTf, spiderSurfForward, Vector3.Cross(curNorm, spiderSurfForward).normalized, layers, scale, hasCrawlInput, keyShift, false, dt, now);
                }
                return;
            }

            // Smooth body pitch & roll tilt
            float tiltAlpha = 1f - Mathf.Exp(-12f * dt);
            CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, targetBodyPitchDeg, tiltAlpha);
            CurrentBodyRollDeg = Mathf.Lerp(CurrentBodyRollDeg, targetBodyRollDeg, tiltAlpha);

            // Advance shared walkPhase for both solo legs and Mode 120/124 bot legs (velocity-scaled & 2D-directional)
            float horizSpeed = horizVelocity.magnitude;
            float localVelFwd = Vector3.Dot(horizVelocity, fwd);
            float localVelRight = Vector3.Dot(horizVelocity, right);
            if (horizSpeed > 0.12f * scale)
            {
                CurrentMoveDirX = Mathf.Clamp(localVelRight / horizSpeed, -1f, 1f);
                CurrentMoveDirZ = Mathf.Clamp(localVelFwd / horizSpeed, -1f, 1f);
            }
            else
            {
                float dirDecay = 1f - Mathf.Exp(-14f * dt);
                CurrentMoveDirX = Mathf.Lerp(CurrentMoveDirX, 0f, dirDecay);
                CurrentMoveDirZ = Mathf.Lerp(CurrentMoveDirZ, 0f, dirDecay);
            }
            Vector3 horizDeltaVel = horizVelocity - prevHorizVelocity;
            IsDecelerating = horizVelocity.sqrMagnitude > 0.04f &&
                             ((!hasMoveInput && !isSliding) || Vector3.Dot(horizVelocity, horizDeltaVel) < -0.35f);
            prevHorizVelocity = horizVelocity;

            bool birdFlapping = isBirdMode && !isFlying && jumpHeld && !suppressKeyboard;
            if (isBirdMode && !isFlying)
            {
                birdFlapPhase = (birdFlapPhase + dt * (birdFlapping ? 4.2f : (!isGrounded ? 2.8f : 2.2f))) % 1f;
                if (birdFlapping)
                {
                    verticalVelocity = Mathf.Lerp(verticalVelocity, 5.4f * scale, 1f - Mathf.Exp(-10f * dt));
                    isGrounded = false;
                    jumpLockoutUntil = now + 0.10f;
                }
            }
            bool moving = hasMoveInput || horizSpeed > 0.20f * scale;
            bool sprinting = keyShift && hasMoveInput && !crouching && !isSliding && !isFlying;
            idleBreathPhase = (idleBreathPhase + dt * 1.4f) % (Mathf.PI * 2f);
            float activeCycleSpeed = 0f;
            if (isGrounded && !isSliding && moving && horizSpeed > 0.08f * scale)
            {
                float strideRef = (sprinting ? 1.24f : (crouching ? 0.52f : 0.78f)) * scale;
                float speedRatio = Mathf.Clamp(horizSpeed / Mathf.Max(0.2f, 4.8f * speedMult * scale), 0f, 2.2f);
                activeCycleSpeed = isSpiderMode
                    ? Mathf.Clamp(1.5f + speedRatio * 2.1f, 1.5f, 5.2f)
                    : (isSnakeMode
                        ? Mathf.Clamp(1.8f + speedRatio * 2.4f, 1.8f, 4.8f)
                        : (isDogMode
                            ? Mathf.Clamp(1.5f + speedRatio * 2.6f, 1.5f, 4.6f)
                            : (isBirdMode
                                ? Mathf.Clamp(1.6f + speedRatio * 1.8f, 1.6f, 3.8f)
                                : (useBotLegHeights
                                    ? Mathf.Clamp(0.65f + speedRatio * 1.05f, 0.65f, 2.55f)
                                    : Mathf.Clamp(horizSpeed / Mathf.Max(0.4f, strideRef * 1.45f), 0.65f, 3.8f)))));
                // Always keep walkPhase advancing forward [0, 1) so stance/swing lift timing stays upright;
                // actual backup reversal & lateral strafing apply via CurrentMoveDirX/Z in the stride evaluator!
                walkPhase = (walkPhase + activeCycleSpeed * dt) % 1f;
            }
            CurrentWalkCycleSpeed = activeCycleSpeed;
            CurrentWalkPhase = isBirdMode ? birdFlapPhase : walkPhase;
            CurrentHorizSpeedNorm = Mathf.Clamp(horizSpeed / Mathf.Max(0.1f, 8.8f * speedMult * scale), 0f, 1.5f);

            // Apply creature mode posture (pitch/roll) smoothly
            if (isSnakeMode && !isFlying)
            {
                CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, 86f, 1f - Mathf.Exp(-14f * dt));
                CurrentBodyRollDeg = Mathf.Sin(walkPhase * Mathf.PI * 2f) * (moving ? 8f : 2.5f);
            }
            else if (isDogMode && !isFlying)
            {
                float dogPitch = 82f + (sprinting && moving ? Mathf.Sin(walkPhase * Mathf.PI * 2f) * 8f : 0f);
                CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, dogPitch, 1f - Mathf.Exp(-14f * dt));
                CurrentBodyRollDeg = Mathf.Sin(walkPhase * Mathf.PI * 2f) * (moving ? 4f : 0f);
            }
            else if (isBirdMode && !isFlying)
            {
                float birdTargetPitch = !isGrounded ? 86f : 84f;
                CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, birdTargetPitch, 1f - Mathf.Exp(-10f * dt));
                float birdBank = Mathf.Clamp(-CurrentMoveDirX * (!isGrounded ? 22f : 6f), -24f, 24f);
                CurrentBodyRollDeg = Mathf.Lerp(CurrentBodyRollDeg, birdBank, 1f - Mathf.Exp(-10f * dt));
            }

            // Zero physics velocity so Gorilla Tag gravity/forces never fight us
            if (!puppetVirtualMode)
                rb.linearVelocity = Vector3.zero;

            // Wall-aware horizontal move (SphereCast)
            Vector3 curPos = puppetVirtualMode ? puppetWsPos : rb.transform.position;
            Vector3 horizDelta = (isBirdMode && !isGrounded && !isFlying) ? (horizVelocity * (1.30f * dt)) : (horizVelocity * dt);
            float horizDist = horizDelta.magnitude;
            if (horizDist > 0.0005f)
            {
                Vector3 moveDir = horizDelta / horizDist;
                float probeRadius = 0.24f * scale;
                if (Physics.SphereCast(bodyPos, probeRadius, moveDir, out RaycastHit wallHit, horizDist + 0.04f * scale, layers, QueryTriggerInteraction.Ignore))
                {
                    Vector3 slideHoriz = Vector3.ProjectOnPlane(horizDelta, wallHit.normal);
                    slideHoriz.y = 0f;
                    horizDelta = slideHoriz;
                }
            }

            // Height target with landing squash dip & subtle walk/sprint hip bob
            if (landingSquashTimer > 0f)
                landingSquashTimer = Mathf.Max(0f, landingSquashTimer - dt);
            float squashProgress = landingSquashTimer > 0f ? (1f - landingSquashTimer / 0.16f) : 0f;
            float squashDip = landingSquashTimer > 0f ? Mathf.Sin(squashProgress * Mathf.PI) * 0.10f * scale : 0f;
            float bobY = (moving && isGrounded && !isSliding && !crouching)
                ? Mathf.Abs(Mathf.Sin(walkPhase * Mathf.PI * 2f)) * (sprinting ? 0.045f : 0.025f) * scale
                : 0f;

            float skidBlendNow = Mathf.Clamp01(spiderSkidTimer / 0.36f);
            float spiderHeight = Mathf.Lerp(standHeight, (Mathf.Lerp(0.54f, 0.43f, spiderStalkBlend) - 0.11f * skidBlendNow - 0.20f * spiderChargeCoil) * scale, spEaseNow);
            float creatureHeight = isSnakeMode
                ? (0.16f * scale)
                : (isDogMode
                    ? ((0.76f + (sprinting && moving ? Mathf.Abs(Mathf.Sin(walkPhase * Mathf.PI * 2f)) * 0.06f : 0f)) * scale)
                    : (0.72f * scale));
            float targetHeight = (spiderActive ? spiderHeight : ((isSnakeMode || isDogMode || isBirdMode) ? creatureHeight : (isLyingDown ? lieHeight : (isSitting ? sitHeight : (isSliding ? slideHeight : (crouching ? crouchHeight : standHeight)))))) - squashDip + bobY;
            currentHeightOffset = Mathf.Lerp(currentHeightOffset, targetHeight, 1f - Mathf.Exp(-14f * dt));

            bool wasGrounded = isGrounded;
            float prevVertVel = verticalVelocity;

            Vector3 nextPos = curPos + horizDelta;
            if (isFlying)
            {
                nextPos.y += verticalVelocity * dt;
                isGrounded = false;
            }
            else if (hitGround && now >= jumpLockoutUntil && verticalVelocity <= 0.1f && (groundHit.distance <= rayStartUp + targetHeight + 0.65f * scale))
            {
                isGrounded = true;
                verticalVelocity = 0f;
                float desiredPlayerY = curPos.y + (groundHit.point.y + currentHeightOffset - bodyPos.y);
                nextPos.y = Mathf.Lerp(curPos.y, desiredPlayerY, 1f - Mathf.Exp(-18f * dt));
            }
            else
            {
                isGrounded = false;
                if (isBirdMode && !birdFlapping)
                    verticalVelocity = Mathf.Max((keyCtrl ? -10f : -2.6f) * scale, verticalVelocity - (keyCtrl ? 16f : 4.2f) * scale * dt);
                else if (!birdFlapping)
                    verticalVelocity = Mathf.Max(-26f * scale, verticalVelocity - 18.5f * scale * dt);
                nextPos.y += verticalVelocity * dt;
                // Catch floor landing
                if (hitGround && now >= jumpLockoutUntil && verticalVelocity < 0f)
                {
                    float floorPlayerY = curPos.y + (groundHit.point.y + currentHeightOffset - bodyPos.y);
                    if (nextPos.y < floorPlayerY)
                    {
                        nextPos.y = floorPlayerY;
                        verticalVelocity = 0f;
                        isGrounded = true;
                    }
                }
            }

            if (!wasGrounded && isGrounded && prevVertVel < -1.5f * scale)
            {
                landingSquashTimer = 0.16f;
                if (FootstepSfxEnabled) PlayLocalFootTap(false, 0.26f);
            }

            if (puppetVirtualMode)
            {
                puppetWsPos = nextPos;
            }
            else
            {
                rb.transform.position = nextPos;
                RecordWalkSimRbPos(rb);
            }

            // Update public animation state for both Mode 120 bot legs and solo leg mode
            if (isFlipping)
                CurrentAnimState = WalkSimAnimState.Flip;
            else if (isLyingDown)
                CurrentAnimState = WalkSimAnimState.LieDown;
            else if (spiderActive)
                CurrentAnimState = WalkSimAnimState.Spider;
            else if (isSnakeMode)
                CurrentAnimState = WalkSimAnimState.Snake;
            else if (isDogMode)
                CurrentAnimState = WalkSimAnimState.Dog;
            else if (isBirdMode)
                CurrentAnimState = WalkSimAnimState.Bird;
            else if (isSitting)
                CurrentAnimState = WalkSimAnimState.Sit;
            else if (isSliding)
                CurrentAnimState = WalkSimAnimState.Slide;
            else if (isFlying)
                CurrentAnimState = WalkSimAnimState.Fly;
            else if (!isGrounded)
                CurrentAnimState = verticalVelocity >= 0f ? WalkSimAnimState.JumpUp : WalkSimAnimState.JumpFall;
            else if (landingSquashTimer > 0.02f)
                CurrentAnimState = WalkSimAnimState.Land;
            else if (crouching)
                CurrentAnimState = moving ? WalkSimAnimState.CrouchWalk : WalkSimAnimState.Crouch;
            else if (sprinting)
                CurrentAnimState = WalkSimAnimState.Sprint;
            else if (moving)
                CurrentAnimState = WalkSimAnimState.Walk;
            else
                CurrentAnimState = WalkSimAnimState.Idle;

            if (CurrentAnimState == WalkSimAnimState.Spider && !isFlying)
            {
                Vector3 spiderOriginNow = (IsPuppetRideActive || puppetVirtualMode) ? bodyPos : (VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : bodyPos);
                float topGapNow = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                float spAmpNow = moving ? Mathf.Clamp(CurrentHorizSpeedNorm * 1.15f, 0.35f, 1.25f) : 0f;
                bool spiderAirAnimF = !isGrounded && (now < jumpLockoutUntil || verticalVelocity > 0.5f * scale || (now - lastGroundedAt) > 0.15f);
                UpdateSpiderSurfaceFrameAndFeet(spiderOriginNow, Vector3.up, fwd, CurrentBodyPitchDeg, CurrentBodyRollDeg,
                    walkPhase + spiderTurnStepPhase, spAmpNow, topGapNow, scale, layers, dt, isAirborne: spiderAirAnimF, isStalking: spiderStalking, stalkBlend: spiderStalkBlend, skidBlend: skidBlendNow, skidDir: spiderSkidDir, chargeCoil: spiderChargeCoil);
            }
            else if (HasSpiderSurfaceData)
            {
                ResetSpiderSurfaceState();
            }

            if (!puppetVirtualMode)
            {
                if (usingBotLegs)
                {
                    // Real arms stay on top while Mode 120 bot animates legs beneath
                    AnimateUpperArmsForBotLegs(refTf, fwd, right, scale, moving, sprinting, crouching, dt, now);
                }
                else
                {
                    // Solo Legs Not Arms mode: drive networked bipedal feet on floor
                    AnimateFeet(refTf, fwd, right, layers, scale, hasMoveInput, sprinting, crouching, dt, now);
                }
            }
        }

        private static void UpdateLook(Transform lookParent, Keyboard kb, Mouse mouse, float dt, bool allowMouseLook)
        {
            float turnSpeed = 165f;
            float yaw = lookParent.eulerAngles.y;

            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed) yaw -= turnSpeed * dt;
                if (kb.rightArrowKey.isPressed) yaw += turnSpeed * dt;
                if (kb.upArrowKey.isPressed) lookPitchDeg -= turnSpeed * dt;
                if (kb.downArrowKey.isPressed) lookPitchDeg += turnSpeed * dt;
            }

            bool isLocked = false;
            try { isLocked = Cursor.lockState == CursorLockMode.Locked; } catch { }

            if (allowMouseLook && !XRSettings.isDeviceActive && Application.isFocused && isLocked)
            {
                rmbDragging = false;
                if (skipNextMouseDeltaFrames > 0)
                {
                    skipNextMouseDeltaFrames--;
                }
                else
                {
                    Vector2 delta = Vector2.zero;
                    if (mouse != null)
                    {
                        delta = mouse.delta.ReadValue();
                    }
                    else
                    {
                        try { delta = new Vector2(Input.GetAxisRaw("Mouse X") * 12f, Input.GetAxisRaw("Mouse Y") * 12f); } catch { }
                    }
                    delta.x = Mathf.Clamp(delta.x, -120f, 120f);
                    delta.y = Mathf.Clamp(delta.y, -120f, 120f);
                    const float mouseSens = 0.16f;
                    yaw += delta.x * mouseSens;
                    lookPitchDeg -= delta.y * mouseSens;
                }
            }
            else if (allowMouseLook && mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 mNorm = new Vector2(
                    mouse.position.ReadValue().x / Mathf.Max(1f, Screen.width),
                    mouse.position.ReadValue().y / Mathf.Max(1f, Screen.height));
                if (!rmbDragging)
                {
                    rmbDragging = true;
                    rmbStartYaw = yaw;
                    rmbStartPitch = lookPitchDeg;
                    rmbStartMouseNorm = mNorm;
                }
                yaw = rmbStartYaw + (mNorm.x - rmbStartMouseNorm.x) * 360f * 1.25f;
                lookPitchDeg = rmbStartPitch - (mNorm.y - rmbStartMouseNorm.y) * 360f * 1.0f;
            }
            else
            {
                rmbDragging = false;
            }

            lookPitchDeg = Mathf.Clamp(lookPitchDeg, -75f, 75f);
            lookParent.rotation = Quaternion.Euler(lookPitchDeg, yaw, 0f);
            if (hasPrevLookYaw && dt > 0.0005f)
            {
                float rawRate = Mathf.Clamp(Mathf.DeltaAngle(prevLookYawDeg, yaw) / dt, -480f, 480f);
                CurrentYawRateDeg = Mathf.Lerp(CurrentYawRateDeg, rawRate, 1f - Mathf.Exp(-18f * dt));
            }
            else
            {
                CurrentYawRateDeg = 0f;
            }
            prevLookYawDeg = yaw;
            hasPrevLookYaw = true;
        }

        private static Vector3 GetDefaultFootAnchor(Transform headRef, Vector3 fwd, Vector3 right, bool isLeft, float scale)
        {
            Vector3 headPos = headRef != null ? headRef.position : Vector3.zero;
            float sideSpread = Mathf.Lerp(0.18f, 0.30f, CurrentCrouchBlend) * scale;
            return headPos + right * ((isLeft ? -1f : 1f) * sideSpread) + Vector3.down * (0.72f * scale) + fwd * (0.04f * scale);
        }

        private static (Vector3 point, Vector3 normal) RaycastFootFloor(Vector3 anchor, WalkLimb limb, LayerMask layers, float scale)
        {
            if (Physics.Raycast(anchor + Vector3.up * (0.55f * scale), Vector3.down, out RaycastHit hit, 1.85f * scale, layers, QueryTriggerInteraction.Ignore))
                return (hit.point + hit.normal * (0.04f * scale), hit.normal);
            return (anchor, limb.Planted ? limb.PlantNormal : Vector3.up);
        }

        private static void AnimateUpperArmsForBotLegs(Transform headRef, Vector3 fwd, Vector3 right, float scale, bool moving, bool sprint, bool crouching, float dt, float now)
        {
            WalkLimb[] limbs = { leftFoot, rightFoot };
            float phaseRad = walkPhase * Mathf.PI * 2f;
            float sinP = Mathf.Sin(phaseRad);
            float breath = Mathf.Sin(idleBreathPhase) * 0.015f;
            float speedScale = Mathf.Clamp(CurrentHorizSpeedNorm * 1.35f, 0f, 1.25f);
            float dirRev = CurrentMoveDirZ < -0.15f ? -1f : 1f;
            Vector3 origin = headRef != null ? headRef.position : Vector3.zero;
            Vector3 slideRight = Vector3.Cross(Vector3.up, slideDir).normalized;

            bool isTwoHandGesture = CurrentGesture == WalkSimGesture.Clap || CurrentGesture == WalkSimGesture.HandsUp;
            for (int i = 0; i < limbs.Length; i++)
            {
                WalkLimb limb = limbs[i];
                float sideSign = limb.Left ? -1f : 1f;
                float oppSign = limb.Left ? 1f : -1f; // opposite-phase arm swing
                Vector3 inwardPalm = limb.Left ? right : -right;
                Vector3 desired;
                Vector3 fingerDir;
                Vector3 palmDir = inwardPalm;

                switch (CurrentAnimState)
                {
                    case WalkSimAnimState.Spider:
                        {
                            if (HasSpiderSurfaceData)
                            {
                                desired = limb.Left ? SpiderWorldFL : SpiderWorldFR;
                                Vector3 limbN = limb.Left ? SpiderNormFL : SpiderNormFR;
                                palmDir = -limbN;
                                Vector3 tan = Vector3.ProjectOnPlane(fwd * 0.82f + right * (sideSign * 0.45f), limbN);
                                fingerDir = (tan.sqrMagnitude > 0.001f ? tan.normalized : fwd) - limbN * 0.20f;
                                fingerDir.Normalize();
                                break;
                            }
                            float sBlend = Mathf.Clamp01(spiderTimer / 0.18f);
                            float floorY = hasWalkSimGroundY ? lastWalkSimGroundY : (origin.y - 0.54f * scale);
                            float userYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                            float legYawDiff = hasSpiderLegYaw ? Mathf.Abs(Mathf.DeltaAngle(userYaw, spiderLegYaw)) : 0f;
                            float spAmp = Mathf.Clamp01(Mathf.Max(moving ? Mathf.Clamp(CurrentHorizSpeedNorm * 1.15f, 0.35f, 1.25f) : 0f, legYawDiff / 24f));
                            float frontPhase = walkPhase + spiderTurnStepPhase + (limb.Left ? 0f : 0.50f);
                            EvaluateSpiderStep(frontPhase, spAmp, 0.22f, 0.18f, 0.18f, 0.08f, out float sf, out float sl, out float so);
                            float lat = (Mathf.Lerp(0.28f, 0.44f, sBlend) + so) * scale;
                            float reachFwd = (Mathf.Lerp(0.14f, 0.44f, sBlend) + sf) * scale;
                            Vector3 rawTarget = origin + right * (sideSign * lat) + fwd * reachFwd;
                            float targetY = Mathf.Lerp(origin.y - 0.46f * scale, floorY + (0.04f + sl) * scale, sBlend);
                            desired = new Vector3(rawTarget.x, targetY, rawTarget.z);
                            fingerDir = (fwd * 0.82f + right * (sideSign * 0.45f) + Vector3.down * 0.25f).normalized;
                            palmDir = Vector3.down;
                            break;
                        }
                    case WalkSimAnimState.Snake:
                        {
                            float w = Mathf.Sin(phaseRad) * (moving ? 0.025f : 0.01f);
                            desired = origin + (-fwd * 0.64f + right * (sideSign * (0.06f + w)) + Vector3.down * 0.12f) * scale;
                            fingerDir = (-fwd * 0.90f + Vector3.down * 0.35f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Dog:
                        {
                            float floorY = hasWalkSimGroundY ? lastWalkSimGroundY : (origin.y - 0.76f * scale);
                            bool gallop = sprint && moving;
                            float legPhase = gallop ? walkPhase : (walkPhase + (limb.Left ? 0f : 0.50f));
                            float sw = Mathf.Sin(legPhase * Mathf.PI * 2f) * (moving ? (gallop ? 0.24f : 0.18f) : 0f);
                            float lift = Mathf.Max(0f, Mathf.Cos(legPhase * Mathf.PI * 2f)) * (moving ? (gallop ? 0.14f : 0.09f) : 0f);
                            Vector3 raw = origin + right * (sideSign * 0.20f * scale) + fwd * ((0.22f + sw) * scale);
                            desired = new Vector3(raw.x, floorY + (0.05f + lift) * scale, raw.z);
                            fingerDir = (fwd * 0.92f + Vector3.down * 0.25f).normalized;
                            palmDir = Vector3.down;
                            break;
                        }
                    case WalkSimAnimState.Bird:
                        {
                            float wingLen = 0.86f * scale;
                            float flapAng = Mathf.Sin(birdFlapPhase * Mathf.PI * 2f) * (isGrounded ? 0.95f : 1.12f);
                            float wingOut = Mathf.Cos(flapAng) * wingLen;
                            float wingUp = Mathf.Sin(flapAng) * wingLen;
                            float wingFwd = (-0.06f - Mathf.Cos(birdFlapPhase * Mathf.PI * 2f) * 0.14f) * scale;
                            desired = origin + right * (sideSign * wingOut) + Vector3.up * wingUp + fwd * wingFwd;
                            fingerDir = (right * (sideSign * Mathf.Cos(flapAng)) + Vector3.up * Mathf.Sin(flapAng) - fwd * 0.25f).normalized;
                            palmDir = Vector3.down;
                            break;
                        }
                    case WalkSimAnimState.Sit:
                        {
                            desired = origin
                                + (right * (sideSign * 0.22f) + fwd * 0.18f + Vector3.down * 0.44f) * scale;
                            fingerDir = (fwd * 0.72f + Vector3.down * 0.69f).normalized;
                            palmDir = Vector3.down;
                            break;
                        }
                    case WalkSimAnimState.LieDown:
                        {
                            desired = origin
                                + (right * (sideSign * 0.26f) + fwd * -0.10f + Vector3.down * 0.12f) * scale;
                            fingerDir = (fwd * 0.8f + Vector3.up * 0.2f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Flip:
                        {
                            desired = origin
                                + (right * (sideSign * 0.26f) + fwd * 0.20f + Vector3.down * 0.34f) * scale;
                            fingerDir = (fwd * 0.7f + Vector3.down * 0.3f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Slide:
                        {
                            // Match reference low-angle slide arms
                            bool isBackStabilizer = limb.Left != slideLeftLead;
                            if (isBackStabilizer)
                            {
                                desired = origin
                                    + (-slideDir * 0.44f + slideRight * (sideSign * 0.34f) + Vector3.down * 0.22f) * scale;
                                fingerDir = (-slideDir + Vector3.down * 0.25f).normalized;
                                palmDir = Vector3.down;
                            }
                            else
                            {
                                desired = origin
                                    + (slideRight * (sideSign * 0.34f) + slideDir * 0.10f + Vector3.down * 0.22f) * scale;
                                fingerDir = (slideDir + Vector3.down * 0.15f).normalized;
                                palmDir = inwardPalm;
                            }
                            break;
                        }
                    case WalkSimAnimState.JumpUp:
                        {
                            desired = origin
                                + (right * (sideSign * 0.28f) + fwd * 0.18f + Vector3.down * 0.30f) * scale;
                            fingerDir = (fwd + Vector3.up * 0.15f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.JumpFall:
                        {
                            desired = origin
                                + (right * (sideSign * 0.32f) + fwd * 0.12f + Vector3.down * 0.34f) * scale;
                            fingerDir = (fwd + Vector3.down * 0.15f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Land:
                        {
                            desired = origin
                                + (right * (sideSign * 0.28f) + fwd * 0.14f + Vector3.down * 0.46f) * scale;
                            fingerDir = (fwd + Vector3.down * 0.30f).normalized;
                            palmDir = Vector3.down;
                            break;
                        }
                    case WalkSimAnimState.Fly:
                        {
                            desired = origin
                                + (right * (sideSign * 0.30f) + fwd * 0.06f + Vector3.down * 0.42f) * scale;
                            fingerDir = (fwd + Vector3.down * 0.20f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Crouch:
                    case WalkSimAnimState.CrouchWalk:
                        {
                            float cSpd = moving ? Mathf.Clamp(CurrentHorizSpeedNorm * 1.25f, 0.10f, 1.30f) : 0f;
                            float cLat = moving ? Mathf.Clamp01((Mathf.Abs(CurrentMoveDirX) - 0.15f) / 0.70f) : 0f;
                            float waddle = moving ? sinP * oppSign * 0.08f * cSpd * dirRev * (1f - cLat * 0.75f) : 0f;
                            desired = origin
                                + (right * (sideSign * (0.26f + 0.06f * cLat)) + fwd * (0.18f + waddle) + Vector3.down * 0.42f) * scale;
                            fingerDir = (fwd + Vector3.down * 0.25f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Sprint:
                        {
                            float sLat = Mathf.Clamp01((Mathf.Abs(CurrentMoveDirX) - 0.15f) / 0.70f);
                            float pump = Mathf.Cos(phaseRad) * oppSign * Mathf.Clamp(CurrentHorizSpeedNorm * 1.25f, 0.10f, 1.30f) * dirRev * (1f - sLat * 0.75f);
                            float sw = pump * 0.30f;
                            float latLift = Mathf.Abs(Mathf.Sin(phaseRad)) * 0.025f * sLat;
                            float armRad = 0.66f;
                            float armY = Mathf.Sqrt(Mathf.Max(0.30f, armRad * armRad - sw * sw)) - latLift;
                            desired = origin
                                + (right * (sideSign * (0.38f + 0.05f * sLat)) + fwd * (0.12f + sw) + Vector3.down * armY) * scale;
                            fingerDir = (Vector3.down * 0.90f + fwd * (0.28f + sw * 1.4f)).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Walk:
                        {
                            float wLat = Mathf.Clamp01((Mathf.Abs(CurrentMoveDirX) - 0.15f) / 0.70f);
                            float swing = Mathf.Cos(phaseRad) * oppSign * Mathf.Clamp(CurrentHorizSpeedNorm * 1.25f, 0.10f, 1.30f) * dirRev * (1f - wLat * 0.75f);
                            float sw = swing * 0.24f;
                            float latLift = Mathf.Abs(Mathf.Sin(phaseRad)) * 0.02f * wLat;
                            float armRad = 0.69f;
                            float armY = Mathf.Sqrt(Mathf.Max(0.32f, armRad * armRad - sw * sw)) - latLift;
                            desired = origin
                                + (right * (sideSign * (0.38f + 0.05f * wLat)) + fwd * (0.10f + sw) + Vector3.down * armY) * scale;
                            fingerDir = (Vector3.down * 0.90f + fwd * (0.28f + sw * 1.4f)).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    default: // Idle
                        {
                            desired = origin
                                + (right * (sideSign * 0.38f) + fwd * 0.11f + Vector3.down * 0.70f) * scale;
                            fingerDir = (Vector3.down * 0.94f + fwd * 0.34f).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                }

                // Apply WalkSim upper-body gestures with proper palm-facing controller rotations
                switch (CurrentGesture)
                {
                    case WalkSimGesture.Wave:
                        if (limb.Left)
                        {
                            float waveSin = Mathf.Sin(gestureTimer * 9.5f);
                            desired = origin + (right * (-0.34f + waveSin * 0.18f) + Vector3.up * 0.34f + fwd * 0.14f) * scale;
                            fingerDir = (Vector3.up + right * (waveSin * 0.38f)).normalized;
                            palmDir = fwd;
                        }
                        break;
                    case WalkSimGesture.Point:
                        if (limb.Left)
                        {
                            desired = origin + (right * -0.14f + fwd * 0.56f + Vector3.down * 0.06f) * scale;
                            fingerDir = fwd;
                            palmDir = (Vector3.down * 0.65f + right * 0.76f).normalized;
                        }
                        break;
                    case WalkSimGesture.Salute:
                        if (limb.Left)
                        {
                            desired = origin + (right * -0.12f + fwd * 0.20f + Vector3.up * 0.14f) * scale;
                            fingerDir = (right * 0.82f + Vector3.up * 0.42f + fwd * 0.38f).normalized;
                            palmDir = (Vector3.down * 0.85f + fwd * 0.52f).normalized;
                        }
                        break;
                    case WalkSimGesture.Clap:
                        {
                            float cSin = Mathf.Cos(gestureTimer * 11f);
                            float gap = 0.025f + 0.145f * (0.5f - 0.5f * cSin);
                            desired = origin + (right * (sideSign * gap) + fwd * 0.34f + Vector3.down * 0.24f) * scale;
                            fingerDir = (fwd * 0.45f + Vector3.up * 0.89f).normalized;
                            palmDir = inwardPalm; // palms flat facing directly toward each other!
                            if (limb.Left && prevClapSin < 0.92f && cSin >= 0.92f && FootstepSfxEnabled)
                                PlayLocalFootTap(true, 0.14f);
                            if (limb.Left) prevClapSin = cSin;
                            break;
                        }
                    case WalkSimGesture.HandsUp:
                        desired = origin + (right * (sideSign * 0.34f) + Vector3.up * 0.34f + fwd * 0.10f) * scale;
                        fingerDir = (Vector3.up * 0.92f + fwd * 0.38f).normalized;
                        palmDir = fwd;
                        break;
                }

                if (!limb.Left && usingBotLegs && !isTwoHandGesture &&
                    CurrentAnimState != WalkSimAnimState.Spider &&
                    CurrentAnimState != WalkSimAnimState.Snake &&
                    CurrentAnimState != WalkSimAnimState.Dog &&
                    CurrentAnimState != WalkSimAnimState.Bird)
                {
                    // Lock right hand strictly to a relaxed natural pose across held states
                    // so rightHandHoldsPlayer (holdOff) stays rock-solid constant on all remote clients.
                    float drop = (CurrentAnimState == WalkSimAnimState.Slide ||
                                  CurrentAnimState == WalkSimAnimState.Crouch ||
                                  CurrentAnimState == WalkSimAnimState.CrouchWalk ||
                                  CurrentAnimState == WalkSimAnimState.Sit)
                        ? 0.56f
                        : 0.72f;
                    Vector3 rDesired = origin + (right * 0.22f + fwd * 0.04f + Vector3.down * drop) * scale;
                    fingerDir = (Vector3.down * 0.90f + fwd * 0.10f).normalized;
                    palmDir = -right;
                    limb.Position = rDesired;
                    limb.Placed = true;
                    ApplyHandPose(limb, limb.Position, fingerDir, palmDir);
                    continue;
                }

                if (CurrentAnimState == WalkSimAnimState.Spider && !isGrounded)
                    limb.Position = desired;
                else
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-18f * dt)) : desired;
                limb.Placed = true;
                ApplyHandPose(limb, limb.Position, fingerDir, palmDir);
            }

            // Footstep SFX synced cleanly with walkPhase crossings
            if (FootstepSfxEnabled && isGrounded && moving && !isSliding && now >= nextStepSfxAt)
            {
                float halfDist = Mathf.Abs((walkPhase % 0.5f));
                if (halfDist < 0.08f)
                {
                    nextStepSfxAt = now + (sprint ? 0.13f : (crouching ? 0.28f : 0.22f));
                    PlayLocalFootTap(walkPhase < 0.5f, sprint ? 0.22f : (crouching ? 0.09f : 0.13f));
                }
            }
        }

        private static void AnimateFeet(Transform headRef, Vector3 fwd, Vector3 right, LayerMask layers, float scale, bool hasMoveInput, bool sprint, bool crouching, float dt, float now)
        {
            WalkLimb[] limbs = { leftFoot, rightFoot };

            if (isSitting || isLyingDown)
            {
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float sideOff = (limb.Left ? -1f : 1f) * 0.18f * scale;
                    float fwdOff = (isLyingDown ? 0.64f : 0.46f) * scale;
                    float downOff = (isLyingDown ? 0.12f : 0.34f) * scale;
                    Vector3 targetWorld = headRef.position + fwd * fwdOff + right * sideOff + Vector3.down * downOff;
                    var floor = RaycastFootFloor(targetWorld, limb, layers, scale);
                    Vector3 desired = isLyingDown ? targetWorld : new Vector3(floor.point.x, floor.point.y + 0.05f * scale, floor.point.z);
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-14f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    Vector3 toeFwd = (fwd + Vector3.up * (isLyingDown ? 0.55f : 0.35f)).normalized;
                    ApplyFootTransform(limb, limb.Position, toeFwd, Vector3.up);
                }
                walkWasMoving = false;
                return;
            }

            // Slide pose: lead leg extended far forward skimming floor, trail leg tucked back & outward
            if (isSnakeMode)
            {
                float wave = Mathf.Sin(walkPhase * Mathf.PI * 2f - 2.2f) * 0.22f * scale;
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float side = limb.Left ? -1f : 1f;
                    Vector3 desired = headRef.position - fwd * (0.95f * scale) + right * (side * 0.05f * scale + wave) + Vector3.down * (0.14f * scale);
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-18f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    ApplyFootTransform(limb, limb.Position, -fwd, Vector3.up);
                }
                walkWasMoving = hasMoveInput || horizVelocity.magnitude > 0.2f * scale;
                return;
            }
            if (isDogMode)
            {
                bool dMoving = hasMoveInput || horizVelocity.magnitude > 0.2f * scale;
                bool gallop = sprint && dMoving;
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float side = limb.Left ? -1f : 1f;
                    float legPhase = gallop ? (walkPhase + 0.42f) : (walkPhase + (limb.Left ? 0.50f : 0f));
                    float sw = Mathf.Sin(legPhase * Mathf.PI * 2f) * (dMoving ? (gallop ? 0.26f : 0.20f) : 0f);
                    float lift = Mathf.Max(0f, Mathf.Cos(legPhase * Mathf.PI * 2f)) * (dMoving ? (gallop ? 0.16f : 0.10f) : 0f);
                    Vector3 targetWorld = headRef.position - fwd * ((0.52f - sw) * scale) + right * (side * 0.17f * scale) + Vector3.down * (0.48f * scale);
                    var floor = RaycastFootFloor(targetWorld, limb, layers, scale);
                    Vector3 desired = new Vector3(floor.point.x, floor.point.y + (0.05f + lift) * scale, floor.point.z);
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-20f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    ApplyFootTransform(limb, limb.Position, fwd, floor.normal);
                }
                walkWasMoving = dMoving;
                return;
            }
            if (isBirdMode && !isGrounded)
            {
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float side = limb.Left ? -1f : 1f;
                    Vector3 desired = headRef.position - fwd * (0.46f * scale) + right * (side * 0.11f * scale) + Vector3.down * (0.34f * scale);
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-14f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    ApplyFootTransform(limb, limb.Position, -fwd, Vector3.up);
                }
                walkWasMoving = true;
                return;
            }
            if (isSpiderMode)
            {
                if (HasSpiderSurfaceData)
                {
                    for (int i = 0; i < limbs.Length; i++)
                    {
                        WalkLimb limb = limbs[i];
                        float side = limb.Left ? -1f : 1f;
                        Vector3 desired = limb.Left ? SpiderWorldBL : SpiderWorldBR;
                        Vector3 surfN = limb.Left ? SpiderNormBL : SpiderNormBR;
                        limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-24f * dt)) : desired;
                        limb.Placed = true;
                        limb.Planted = false;
                        Vector3 toeTan = Vector3.ProjectOnPlane(right * (side * 0.72f) - fwd * 0.55f, surfN);
                        Vector3 toeFwd = (toeTan.sqrMagnitude > 0.001f ? toeTan.normalized : -fwd) - surfN * 0.18f;
                        ApplyFootTransform(limb, limb.Position, toeFwd.normalized, surfN);
                    }
                    walkWasMoving = hasMoveInput || horizVelocity.magnitude > 0.35f * scale;
                    return;
                }
                bool spMoving = hasMoveInput || horizVelocity.magnitude > 0.35f * scale;
                float spBlend = Mathf.Clamp01(spiderTimer / 0.18f);
                float userYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                float legYaw = hasSpiderLegYaw ? spiderLegYaw : userYaw;
                float yawRad = legYaw * Mathf.Deg2Rad;
                Vector3 legFwd = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
                Vector3 legRight = new Vector3(legFwd.z, 0f, -legFwd.x);
                float spAmp = Mathf.Clamp01(Mathf.Max(spMoving ? 1f : 0f, Mathf.Abs(Mathf.DeltaAngle(userYaw, legYaw)) / 24f));
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float side = limb.Left ? -1f : 1f;
                    float legPhase = walkPhase + spiderTurnStepPhase + (limb.Left ? 0.75f : 0.25f);
                    EvaluateSpiderStep(legPhase, spAmp, 0.22f, 0.18f, 0.18f, 0.09f, out float sf, out float sl, out float so);
                    float lat = (Mathf.Lerp(0.32f, 0.48f, spBlend) + so) * scale;
                    float back = (Mathf.Lerp(0.14f, 0.44f, spBlend) - sf) * scale;
                    Vector3 targetWorld = headRef.position - legFwd * back + legRight * (side * lat) + Vector3.down * (0.34f * scale);
                    var floor = RaycastFootFloor(targetWorld, limb, layers, scale);
                    Vector3 desired = new Vector3(floor.point.x, floor.point.y + (0.04f + sl) * scale, floor.point.z);
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-20f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    Vector3 toeFwd = (legRight * (side * 0.72f) - legFwd * 0.55f + Vector3.down * 0.20f).normalized;
                    ApplyFootTransform(limb, limb.Position, toeFwd, floor.normal);
                }
                walkWasMoving = spMoving;
                return;
            }
            if (QuestFullBodyTracker.IsTrackingActive && !isSliding && !isSitting && !isLyingDown)
            {
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    Vector3 desired = limb.Left ? QuestFullBodyTracker.WorldLeftFootPos : QuestFullBodyTracker.WorldRightFootPos;
                    Vector3 toeFwd = limb.Left ? QuestFullBodyTracker.WorldLeftFootFwd : QuestFullBodyTracker.WorldRightFootFwd;
                    Vector3 footUp = limb.Left ? QuestFullBodyTracker.WorldLeftFootUp : QuestFullBodyTracker.WorldRightFootUp;
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-26f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    ApplyFootTransform(limb, limb.Position, toeFwd, footUp);
                }
                walkWasMoving = hasMoveInput || horizVelocity.magnitude > 0.25f * scale;
                return;
            }
            if (isSliding)
            {
                Vector3 slideRight = Vector3.Cross(Vector3.up, slideDir).normalized;
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    bool isLead = limb.Left == slideLeftLead;
                    float fwdOff = (isLead ? 0.58f : -0.30f) * scale;
                    float sideOff = (limb.Left ? -1f : 1f) * (isLead ? 0.14f : 0.29f) * scale;
                    Vector3 targetWorld = headRef.position + slideDir * fwdOff + slideRight * sideOff + Vector3.down * (0.28f * scale);
                    var floor = RaycastFootFloor(targetWorld, limb, layers, scale);
                    float yOff = isLead ? 0.05f * scale : 0.04f * scale;
                    Vector3 desired = new Vector3(floor.point.x, floor.point.y + yOff, floor.point.z);
                    if (CurrentAnimState == WalkSimAnimState.Spider && !isGrounded)
                    limb.Position = desired;
                else
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, desired, 1f - Mathf.Exp(-18f * dt)) : desired;
                    limb.Placed = true;
                    limb.Planted = false;
                    Vector3 toeFwd = isLead ? (slideDir + Vector3.up * 0.48f).normalized : (-slideDir + Vector3.down * 0.25f).normalized;
                    ApplyFootTransform(limb, limb.Position, toeFwd, floor.normal);
                }
                walkWasMoving = false;
                return;
            }

            // Airborne / Jump / Flying pose
            if (!isGrounded)
            {
                bool jumpUp = !isFlying && verticalVelocity >= 0f;
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    limb.Planted = false;
                    limb.SwingT = 0f;
                    limb.LiftPoint = limb.Position;
                    Vector3 baseAnchor = GetDefaultFootAnchor(headRef, fwd, right, limb.Left, scale);
                    Vector3 airTarget;
                    Vector3 toeDir;
                    if (isFlying)
                    {
                        airTarget = baseAnchor + Vector3.up * (0.16f * scale) - fwd * (0.08f * scale);
                        toeDir = (fwd + Vector3.down * 0.35f).normalized;
                    }
                    else if (jumpUp)
                    {
                        // Athletic tucked jump: lead knee pulled high forward, trail leg tucked back
                        bool lead = limb.Left;
                        airTarget = baseAnchor
                            + Vector3.up * ((lead ? 0.30f : 0.20f) * scale)
                            + fwd * ((lead ? 0.16f : -0.14f) * scale);
                        toeDir = (fwd + Vector3.down * 0.55f).normalized;
                    }
                    else
                    {
                        // Descending: legs extend down & slightly forward preparing to land
                        airTarget = baseAnchor + Vector3.up * (0.06f * scale) + fwd * (0.10f * scale);
                        toeDir = (fwd + Vector3.down * 0.25f).normalized;
                    }
                    limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, airTarget, 1f - Mathf.Exp(-14f * dt)) : airTarget;
                    limb.Placed = true;
                    ApplyFootTransform(limb, limb.Position, toeDir, Vector3.up);
                }
                walkWasGrounded = false;
                walkWasMoving = false;
                return;
            }

            if (!walkWasGrounded)
            {
                for (int i = 0; i < limbs.Length; i++)
                {
                    Vector3 landAnchor = GetDefaultFootAnchor(headRef, fwd, right, limbs[i].Left, scale);
                    if (landingSquashTimer > 0.02f)
                        landAnchor += right * ((limbs[i].Left ? -0.06f : 0.06f) * scale);
                    var spot = RaycastFootFloor(landAnchor, limbs[i], layers, scale);
                    limbs[i].Planted = true;
                    limbs[i].SwingT = 0f;
                    limbs[i].PlantPoint = spot.point;
                    limbs[i].PlantNormal = spot.normal;
                }
                walkWasGrounded = true;
                walkWasMoving = false;
            }

            float horizSpeed = horizVelocity.magnitude;
            bool moving = hasMoveInput || horizSpeed > 0.35f * scale;
            float stride = (sprint ? 1.24f : (crouching ? 0.52f : 0.78f)) * scale;
            float duty = sprint ? 0.45f : (crouching ? 0.66f : 0.60f);
            float stepHeight = (sprint ? 0.26f : (crouching ? 0.09f : 0.15f)) * scale;

            if (moving && horizSpeed > 0.1f)
            {
                Vector3 travel = horizVelocity.normalized;

                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    float lp = (walkPhase + limb.PhaseOffset) % 1f;
                    bool shouldSwing = lp >= duty;
                    limb.Travel = travel;

                    if (shouldSwing)
                    {
                        float st = (lp - duty) / Mathf.Max(0.01f, 1f - duty);
                        if (limb.Planted)
                        {
                            limb.Planted = false;
                            limb.LiftPoint = limb.PlantPoint;
                        }
                        limb.SwingT = Mathf.Clamp01(st);
                    }
                    else if (!limb.Planted)
                    {
                        var spot = RaycastFootFloor(GetDefaultFootAnchor(headRef, fwd, right, limb.Left, scale) + travel * (stride * 0.42f), limb, layers, scale);
                        limb.Planted = true;
                        limb.SwingT = 0f;
                        limb.PlantPoint = spot.point;
                        limb.PlantNormal = spot.normal;
                        if (FootstepSfxEnabled && now >= nextStepSfxAt)
                        {
                            nextStepSfxAt = now + (sprint ? 0.13f : (crouching ? 0.28f : 0.22f));
                            PlayLocalFootTap(limb.Left, sprint ? 0.22f : (crouching ? 0.09f : 0.13f));
                        }
                    }
                }
            }
            else
            {
                // Idle / Crouch Idle: re-center feet cleanly beneath hips (wide stance when crouching!)
                for (int i = 0; i < limbs.Length; i++)
                {
                    WalkLimb limb = limbs[i];
                    WalkLimb other = i == 0 ? rightFoot : leftFoot;
                    limb.Travel = Vector3.zero;
                    var idleSpot = RaycastFootFloor(GetDefaultFootAnchor(headRef, fwd, right, limb.Left, scale), limb, layers, scale);

                    if (!limb.Planted)
                    {
                        limb.SwingT += dt / 0.16f;
                        if (limb.SwingT >= 1f)
                        {
                            limb.Planted = true;
                            limb.SwingT = 0f;
                            limb.PlantPoint = idleSpot.point;
                            limb.PlantNormal = idleSpot.normal;
                        }
                    }
                    else if (other.Planted)
                    {
                        var otherSpot = RaycastFootFloor(GetDefaultFootAnchor(headRef, fwd, right, other.Left, scale), other, layers, scale);
                        float err = Vector3.Distance(limb.PlantPoint, idleSpot.point);
                        float otherErr = Vector3.Distance(other.PlantPoint, otherSpot.point);
                        if (err > 0.12f * scale && err >= otherErr)
                        {
                            limb.Planted = false;
                            limb.SwingT = 0f;
                            limb.LiftPoint = limb.PlantPoint;
                        }
                    }
                }
            }

            walkWasMoving = moving;

            for (int i = 0; i < limbs.Length; i++)
            {
                WalkLimb limb = limbs[i];
                Vector3 pos;
                Vector3 norm;
                float curl = 0f;
                float blend;

                if (limb.Planted)
                {
                    pos = limb.PlantPoint;
                    norm = limb.PlantNormal;
                    blend = 26f;
                }
                else
                {
                    Vector3 anchor = GetDefaultFootAnchor(headRef, fwd, right, limb.Left, scale);
                    Vector3 landOffset = limb.Travel == Vector3.zero
                        ? Vector3.zero
                        : limb.Travel * (stride * 0.42f);
                    var target = RaycastFootFloor(anchor + landOffset, limb, layers, scale);
                    float t = Mathf.SmoothStep(0f, 1f, limb.SwingT);
                    float arc = Mathf.Sin(limb.SwingT * Mathf.PI);
                    norm = Vector3.Slerp(limb.PlantNormal, target.normal, t);
                    pos = Vector3.Lerp(limb.LiftPoint, target.point, t) + norm * (stepHeight * arc);
                    curl = 24f * arc;
                    blend = 22f;
                }

                limb.Position = limb.Placed ? Vector3.Lerp(limb.Position, pos, 1f - Mathf.Exp(-blend * dt)) : pos;
                limb.Placed = true;

                Vector3 footFwd = Vector3.ProjectOnPlane(fwd, norm);
                if (footFwd.sqrMagnitude < 0.0001f) footFwd = fwd;
                footFwd.Normalize();
                Vector3 footRight = Vector3.Cross(norm, footFwd).normalized;
                footFwd = Quaternion.AngleAxis(curl, footRight) * footFwd;
                ApplyFootTransform(limb, limb.Position, footFwd, norm);
            }
        }

        private static void ApplyHandPose(WalkLimb limb, Vector3 pos, Vector3 fingerDir, Vector3 palmDir)
        {
            if (QuestFullBodyTracker.Enabled) return;
            Transform ctrl = GetHandControllerTransform(limb.Left);
            if (ctrl == null) return;
            ctrl.position = pos;
            if (fingerDir.sqrMagnitude < 0.0001f) return;
            Vector3 fNorm = fingerDir.normalized;
            Vector3 pOrtho = palmDir - fNorm * Vector3.Dot(palmDir, fNorm);
            if (pOrtho.sqrMagnitude < 0.0001f)
            {
                Vector3 fallback = Mathf.Abs(fNorm.y) < 0.9f ? Vector3.up : Vector3.forward;
                pOrtho = Vector3.Cross(fallback, fNorm);
            }
            pOrtho.Normalize();
            Vector3 ctrlRight = limb.Left ? pOrtho : -pOrtho;
            Vector3 ctrlUp = Vector3.Cross(fNorm, ctrlRight);
            if (ctrlUp.sqrMagnitude < 0.0001f) return;
            ctrl.rotation = Quaternion.LookRotation(fNorm, ctrlUp.normalized);
        }

        private static void ApplyFootTransform(WalkLimb limb, Vector3 pos, Vector3 forward, Vector3 up)
        {
            if (QuestFullBodyTracker.Enabled) return;
            Transform ctrl = GetHandControllerTransform(limb.Left);
            if (ctrl == null) return;
            ctrl.position = pos;
            if (forward.sqrMagnitude > 0.0001f)
                ctrl.rotation = Quaternion.LookRotation(forward, up);
        }

        private static void TickLocalPlayerEmote()
        {
            VRRig localRig = VRRig.LocalRig;
            if (localRig == null) return;

            Vector3 bodyOff;
            Quaternion bodyRot, headRot, lRot, rRot;
            Vector3 lPos, rPos;
            lock (localEmoteLock)
            {
                if (!localEmoteActive) return;
                bodyOff = leBodyOff;
                bodyRot = leBodyRot;
                headRot = leHeadRot;
                lPos = leLHandPos;
                lRot = leLHandRot;
                rPos = leRHandPos;
                rRot = leRHandRot;
            }

            float scale = localRig.scaleFactor > 0.01f ? localRig.scaleFactor : 1f;
            if (!localEmoteAnchorValid)
            {
                localEmoteAnchorPos = localRig.transform.position;
                Vector3 fwd = GetWalkSimForward(localRig);
                float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                localEmoteFacingRot = Quaternion.Euler(0f, yaw, 0f);
                var anchorPlayer = GTPlayer.Instance;
                if (anchorPlayer != null && anchorPlayer.playerRigidBody != null)
                {
                    localEmoteAnchorRbPos = anchorPlayer.playerRigidBody.transform.position;
                    localEmoteAnchorRbValid = true;
                }
                localEmoteAnchorValid = true;
            }

            Vector2 flatOff = new Vector2(bodyOff.x, bodyOff.z);
            if (flatOff.sqrMagnitude > 0.35f * 0.35f)
            {
                flatOff = flatOff.normalized * 0.35f;
                bodyOff.x = flatOff.x;
                bodyOff.z = flatOff.y;
            }

            // Pose VRRig.LocalRig directly in exact VRRig.SerializeWriteShared / VRMap.MapOther local space (matching KyleRobot & FortniteEmotes 1:1)
            Vector3 rigWorldPos = localEmoteAnchorPos + (localEmoteFacingRot * bodyOff) * scale;
            Quaternion worldBodyRot = Quaternion.Normalize(localEmoteFacingRot * bodyRot);
            Quaternion worldHeadRot = Quaternion.Normalize(worldBodyRot * headRot);

            try
            {
                var player = GTPlayer.Instance;
                if (player != null && player.playerRigidBody != null)
                {
                    player.playerRigidBody.linearVelocity = Vector3.zero;
                    if (WalkSimLegsEnabled && localEmoteAnchorRbValid)
                        player.playerRigidBody.transform.position = localEmoteAnchorRbPos;
                }

                if (localRig.enabled)
                {
                    localRig.enabled = false;
                    disabledLocalRigForStreamedEmote = true;
                }
                localRig.transform.SetPositionAndRotation(rigWorldPos, worldBodyRot);

                if (localRig.leftHand != null && localRig.leftHand.rigTarget != null)
                {
                    localRig.leftHand.rigTarget.SetLocalPositionAndRotation(lPos, Quaternion.Normalize(lRot));
                }
                if (localRig.rightHand != null && localRig.rightHand.rigTarget != null)
                {
                    localRig.rightHand.rigTarget.SetLocalPositionAndRotation(rPos, Quaternion.Normalize(rRot));
                }
                if (localRig.head != null && localRig.head.rigTarget != null)
                {
                    MarkLocalHeadDirtyByEmote();
                    localRig.head.rigTarget.localRotation = Quaternion.Normalize(headRot);
                }
            }
            catch { }

            LocalEmoteBodyRot = worldBodyRot;
            LocalEmoteHeadRot = worldHeadRot;
            HasLocalEmoteRigRot = true;
        }

        internal static Vector3 GetWalkSimForward(VRRig localRig)
        {
            Vector3 fwd = Vector3.forward;
            if (WalkSimLegsEnabled)
            {
                Transform lookParent = GetLookParent();
                if (lookParent != null)
                    fwd = lookParent.forward;
                else if (localRig != null)
                    fwd = localRig.transform.forward;
            }
            else if (localRig != null)
            {
                fwd = localRig.transform.forward;
            }
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) return Vector3.forward;
            return fwd.normalized;
        }

        internal static bool TryGetNativeHoldWeld(out int ownerViewId, out Vector3 holdLocalOffset)
        {
            ownerViewId = 0;
            holdLocalOffset = Vector3.zero;
            if (!WalkSimLegsEnabled || !PhotonNetwork.InRoom)
                return false;
            // Disable native right-hand hold weld whenever the right hand actively animates (emotes, Clap, HandsUp, Spider)
            // so remote clients never whip/detach the leg bot along with the swinging right hand.
            if (IsLocalEmotePlaying ||
                CurrentGesture == WalkSimGesture.Clap ||
                CurrentGesture == WalkSimGesture.HandsUp ||
                CurrentAnimState == WalkSimAnimState.Spider)
                return false;

            try
            {
                VRRig rig = VRRig.LocalRig;
                if (rig == null || rig.rightHandHoldsPlayer == null)
                    return false;

                int candidateViewId = 0;
                if (vrRigSerializerField != null && vrRigSerializerField.GetValue(rig) is VRRigSerializer rs && rs != null)
                {
                    if (rs.TryGetComponent<PhotonView>(out var rpv) && rpv != null && rpv.ViewID > 0)
                        candidateViewId = rpv.ViewID;
                }
                if (candidateViewId <= 0 && vrRigNetViewField != null && vrRigNetViewField.GetValue(rig) is NetworkView nv && nv != null && nv.ViewID > 0)
                {
                    candidateViewId = nv.ViewID;
                }
                if (candidateViewId <= 0 && cachedHoldOwnerViewId > 0)
                {
                    candidateViewId = cachedHoldOwnerViewId;
                }

                PhotonView pv = candidateViewId > 0 ? PhotonView.Find(candidateViewId) : null;
                VRRigSerializer ser = null;
                if (pv == null || !pv.TryGetComponent<VRRigSerializer>(out ser) || ser == null || ser.VRRig != rig || ser.VRRig.rightHandHoldsPlayer == null)
                {
                    if (Time.realtimeSinceStartup >= nextHoldOwnerScanAt)
                    {
                        nextHoldOwnerScanAt = Time.realtimeSinceStartup + 1.0f;
                        cachedHoldOwnerViewId = 0;
                        VRRigSerializer[] allSers = UnityEngine.Object.FindObjectsByType<VRRigSerializer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                        for (int i = 0; i < allSers.Length; i++)
                        {
                            VRRigSerializer s = allSers[i];
                            if (s != null && s.VRRig == rig && s.TryGetComponent<PhotonView>(out var spv) && spv != null && spv.ViewID > 0)
                            {
                                cachedHoldOwnerViewId = spv.ViewID;
                                pv = spv;
                                ser = s;
                                break;
                            }
                        }
                    }
                    else
                    {
                        return false;
                    }
                }
                if (pv == null || ser == null || ser.VRRig != rig || ser.VRRig.rightHandHoldsPlayer == null)
                    return false;
                cachedHoldOwnerViewId = pv.ViewID;

                Vector3 userPos = rig.transform.position;
                Vector3 fwd = GetWalkSimForward(rig);
                float userYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                float scale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;
                float topGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                float fwdBias = -0.02f * scale;
                Quaternion flipZ = Quaternion.Euler(0f, 0f, 180f);

                Vector3 desiredLegPos;
                Quaternion legBodyRot;
                if (IsLocalEmotePlaying && TryGetLocalEmoteLegPose(out Vector3 emPos, out Quaternion emRot, out _, out _, out _, out _, out _))
                {
                    desiredLegPos = emPos;
                    legBodyRot = emRot;
                }
                else
                {
                    switch (CurrentAnimState)
                    {
                        case WalkSimAnimState.Spider:
                            {
                                if (HasSpiderSurfaceData)
                                {
                                    desiredLegPos = userPos + SpiderUpperBodyRot * (new Vector3(0f, -topGap, -0.02f * scale));
                                    legBodyRot = SpiderLowerBodyRot;
                                    break;
                                }
                                float spPitch = CurrentBodyPitchDeg > 5f ? Mathf.Min(CurrentBodyPitchDeg, 78f) : 76f;
                                Quaternion upperSpRot = Quaternion.Euler(spPitch, userYaw, CurrentBodyRollDeg);
                                desiredLegPos = userPos + upperSpRot * (new Vector3(0f, -topGap, -0.02f * scale));
                                legBodyRot = upperSpRot * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Sit:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - (topGap - 0.02f * scale), userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(-4f, userYaw, 0f) * flipZ;
                                break;
                            }
                        case WalkSimAnimState.LieDown:
                            {
                                float liePitch = CurrentBodyPitchDeg < -5f ? CurrentBodyPitchDeg : -86f;
                                Quaternion upperLieRot = Quaternion.Euler(liePitch, userYaw, 0f);
                                desiredLegPos = userPos + upperLieRot * (new Vector3(0f, -topGap, -0.02f * scale));
                                legBodyRot = upperLieRot * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Flip:
                            {
                                Quaternion upperFlipRot = Quaternion.Euler(CurrentBodyPitchDeg + CurrentFlipPitchDeg, userYaw, CurrentBodyRollDeg + CurrentFlipRollDeg);
                                desiredLegPos = userPos + upperFlipRot * (new Vector3(0f, -topGap, -0.02f * scale));
                                legBodyRot = upperFlipRot * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Slide:
                            {
                                Vector3 sf = (slideDir.x * slideDir.x + slideDir.z * slideDir.z > 0.01f) ? new Vector3(slideDir.x, 0f, slideDir.z).normalized : fwd;
                                float slideYaw = Mathf.Atan2(sf.x, sf.z) * Mathf.Rad2Deg;
                                float slidePitch = CurrentBodyPitchDeg < -0.5f ? Mathf.Clamp(CurrentBodyPitchDeg, -55f, 0f) : -55f;
                                Quaternion upperSlideRot = Quaternion.Euler(slidePitch, slideYaw, 0f);
                                desiredLegPos = userPos + upperSlideRot * (new Vector3(0f, -(topGap + 0.02f * scale), -0.02f * scale));
                                legBodyRot = upperSlideRot * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Crouch:
                        case WalkSimAnimState.CrouchWalk:
                        case WalkSimAnimState.Land:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - topGap, userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(6f, userYaw, 0f) * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Sprint:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - (topGap + 0.02f * scale), userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(6f, userYaw, 0f) * flipZ;
                                break;
                            }
                        case WalkSimAnimState.Walk:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - (topGap + 0.015f * scale), userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(1.0f, userYaw, 0f) * flipZ;
                                break;
                            }
                        case WalkSimAnimState.JumpUp:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - topGap, userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(-6f, userYaw, 0f) * flipZ;
                                break;
                            }
                        case WalkSimAnimState.JumpFall:
                        case WalkSimAnimState.Fly:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - topGap, userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(4f, userYaw, 0f) * flipZ;
                                break;
                            }
                        default:
                            {
                                desiredLegPos = new Vector3(userPos.x + fwd.x * fwdBias, userPos.y - topGap, userPos.z + fwd.z * fwdBias);
                                legBodyRot = Quaternion.Euler(0f, userYaw, 0f) * flipZ;
                                break;
                            }
                    }
                }

                // Require live spawned leg-bot VRRig and compute analytical target botBodyDelta so Slide/Turn transitions never lag by 1 RTT
                VRRig botRig = ResolveLegBotRig();
                if (botRig == null || botRig.bodyTransform == null)
                    return false;
                Vector3 botLocalBodyOff = Quaternion.Inverse(botRig.transform.rotation) * (botRig.bodyTransform.position - botRig.transform.position);
                if (botLocalBodyOff.sqrMagnitude < 0.0001f || botLocalBodyOff.sqrMagnitude > 1.5f)
                    botLocalBodyOff = new Vector3(0f, -0.216f * (botRig.scaleFactor > 0.01f ? botRig.scaleFactor : 1f), 0f);
                Vector3 botBodyDelta = legBodyRot * botLocalBodyOff;
                Vector3 targetBodyWorld = desiredLegPos + botBodyDelta;
                Vector3 localOff = rig.rightHandHoldsPlayer.transform.InverseTransformPoint(targetBodyWorld);
                if (float.IsNaN(localOff.x) || float.IsNaN(localOff.y) || float.IsNaN(localOff.z) ||
                    float.IsInfinity(localOff.x) || float.IsInfinity(localOff.y) || float.IsInfinity(localOff.z) ||
                    localOff.sqrMagnitude > 64f)
                    return false;

                if (!loggedWeldOffsetDiag)
                {
                    if (firstWeldSentAt < 0f)
                        firstWeldSentAt = Time.realtimeSinceStartup;
                    if (Time.realtimeSinceStartup - firstWeldSentAt >= 1.5f)
                    {
                        loggedWeldOffsetDiag = true;
                        Vector3 localBodyOff = rig.bodyTransform != null ? (rig.bodyTransform.position - rig.transform.position) : Vector3.zero;
                        Transform hp = vrRigCurrentHoldParentField != null ? (vrRigCurrentHoldParentField.GetValue(botRig) as Transform) : null;
                        bool holdParentMatch = hp != null && hp == rig.rightHandHoldsPlayer.transform;
                        UnityEngine.Debug.Log($"[BananaLegsWalkSim] Weld diag: localBodyOff={localBodyOff:F3} botBodyDelta={botBodyDelta:F3} desiredDy={(desiredLegPos.y - userPos.y):F3} holdOff={localOff:F3} ownerViewId={pv.ViewID} hpName={(hp != null ? hp.name : "null")} holdParentMatch={holdParentMatch}");
                    }
                }

                ownerViewId = pv.ViewID;
                holdLocalOffset = localOff;
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static void InvalidateLegBotRigCache()
        {
            cachedLegBotRig = null;
            cachedLegBotRigActorNr = 0;
            nextLegBotRigScanAt = -10f;
            loggedWeldOffsetDiag = false;
            firstWeldSentAt = -1f;
        }

        internal static VRRig ResolveLegBotRig()
        {
            int actor = ActiveLegBotActorNr;
            if (actor <= 0)
            {
                cachedLegBotRig = null;
                cachedLegBotRigActorNr = 0;
                return null;
            }
            if (cachedLegBotRig != null && cachedLegBotRigActorNr == actor &&
                cachedLegBotRig.Creator != null && cachedLegBotRig.Creator.ActorNumber == actor &&
                !cachedLegBotRig.isOfflineVRRig && cachedLegBotRig != VRRig.LocalRig)
            {
                return cachedLegBotRig;
            }
            if (Time.realtimeSinceStartup < nextLegBotRigScanAt)
                return null;
            nextLegBotRigScanAt = Time.realtimeSinceStartup + 1.0f;
            cachedLegBotRig = null;
            cachedLegBotRigActorNr = actor;
            try
            {
                var activeRigs = VRRigCache.ActiveRigs;
                if (activeRigs != null)
                {
                    for (int i = 0; i < activeRigs.Count; i++)
                    {
                        VRRig r = activeRigs[i];
                        if (r == null || r.isOfflineVRRig || r == VRRig.LocalRig) continue;
                        if (r.Creator != null && r.Creator.ActorNumber == actor)
                        {
                            cachedLegBotRig = r;
                            return r;
                        }
                    }
                }
                VRRig[] rigs = UnityEngine.Object.FindObjectsByType<VRRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < rigs.Length; i++)
                {
                    VRRig r = rigs[i];
                    if (r == null || r.isOfflineVRRig || r == VRRig.LocalRig) continue;
                    if (r.Creator != null && r.Creator.ActorNumber == actor)
                    {
                        cachedLegBotRig = r;
                        return r;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void EvaluateUserBLegStrideLocal(
            float legPhase01, float strideFwd, float strideBack, float liftAmp,
            float baseY, float minY, out float footY, out float footZ, out float toePitchDeg)
        {
            float lp = legPhase01 - Mathf.Floor(legPhase01);
            if (lp < 0.55f)
            {
                float t = lp / 0.55f;
                float worldFwdZ = strideFwd + (-strideBack - strideFwd) * t;
                footY = baseY;
                footZ = 0.02f + worldFwdZ;
                toePitchDeg = t > 0.72f ? ((t - 0.72f) / 0.28f) * 14f : 0f;
            }
            else
            {
                float st = (lp - 0.55f) / 0.45f;
                float ease = 0.5f - 0.5f * Mathf.Cos(st * Mathf.PI);
                float worldFwdZ = -strideBack + (strideFwd + strideBack) * ease;
                float liftShape = Mathf.Sin(st * Mathf.PI) * (1.20f - 0.45f * st);
                footY = Mathf.Max(minY, baseY - liftShape * liftAmp);
                footZ = 0.02f + worldFwdZ;
                toePitchDeg = (1f - st) * 20f - st * 4f;
            }
        }

        private static void EvaluateClassicWalkLegLocal(
            float legPhase01, float dirX, float dirZ, float speedNorm,
            float strideFwd, float strideBack, float liftAmp,
            float baseY, float minY, bool isLeftLeg,
            out float footX, out float footY, out float footZ, out float toePitchDeg)
        {
            float spdScale = Mathf.Clamp(speedNorm, 0.12f, 1.35f);
            float liftScale = Mathf.Clamp(speedNorm, 0.18f, 1.25f);
            float sFwd = strideFwd * spdScale;
            float sBack = strideBack * spdScale;
            float lAmp = liftAmp * liftScale;

            float dMag = Mathf.Sqrt(dirX * dirX + dirZ * dirZ);
            float ux = dMag > 0.05f ? dirX / dMag : 0f;
            float uz = dMag > 0.05f ? dirZ / dMag : 1f;

            float latRaw = Mathf.Clamp01((Mathf.Abs(ux) - 0.15f) / 0.70f);
            float sagRaw = Mathf.Clamp01((Mathf.Abs(uz) - 0.15f) / 0.70f);
            float wSum = Mathf.Max(0.001f, latRaw + sagRaw);
            float wLat = latRaw / wSum;
            float wSag = sagRaw / wSum;

            float baseX = isLeftLeg ? 0.115f : -0.115f;
            float lp = legPhase01 - Mathf.Floor(legPhase01);
            bool rev = uz < -0.15f;

            float sagY, worldFwdZ, sagToe;
            float latX, latY, latToe;
            bool strafeRight = ux >= 0f;
            bool isLead = (strafeRight && !isLeftLeg) || (!strafeRight && isLeftLeg);
            float sideSign = isLeftLeg ? 1f : -1f;
            float latReach = 0.16f * spdScale;
            float latPull = 0.08f * spdScale;

            if (lp < 0.55f)
            {
                float t = lp / 0.55f;
                sagY = baseY;
                if (!rev)
                {
                    worldFwdZ = sFwd + (-sBack - sFwd) * t;
                    sagToe = t > 0.72f ? ((t - 0.72f) / 0.28f) * 14f : 0f;
                }
                else
                {
                    worldFwdZ = -sBack + (sFwd + sBack) * t;
                    sagToe = t > 0.72f ? -((t - 0.72f) / 0.28f) * 12f : 0f;
                }
                latX = isLead
                    ? (baseX - sideSign * 0.03f * spdScale)
                    : (baseX + sideSign * 0.05f * spdScale);
                latY = baseY;
                latToe = 0f;
            }
            else
            {
                float st = (lp - 0.55f) / 0.45f;
                float ease = 0.5f - 0.5f * Mathf.Cos(st * Mathf.PI);
                float liftShape = Mathf.Sin(st * Mathf.PI) * (1.20f - 0.45f * st);
                sagY = Mathf.Max(minY, baseY - liftShape * lAmp);
                if (!rev)
                {
                    worldFwdZ = -sBack + (sFwd + sBack) * ease;
                    sagToe = (1f - st) * 20f - st * 4f;
                }
                else
                {
                    worldFwdZ = sFwd + (-sBack - sFwd) * ease;
                    sagToe = -((1f - st) * 18f - st * 4f);
                }
                latX = isLead
                    ? (baseX + sideSign * latReach)
                    : (baseX - sideSign * latPull);
                latY = Mathf.Max(minY, baseY - liftShape * lAmp * 0.90f);
                latToe = 10f * Mathf.Sin(st * Mathf.PI);
            }
            latX = isLeftLeg ? Mathf.Max(0.075f, latX) : Mathf.Min(-0.075f, latX);
            float sagZ = 0.02f + worldFwdZ;
            float latZ = 0.02f + (isLead ? 0.025f : -0.025f) * Mathf.Sin(lp * Mathf.PI * 2f) * spdScale;

            footX = baseX * wSag + latX * wLat;
            footY = sagY * wSag + latY * wLat;
            footZ = sagZ * wSag + latZ * wLat;
            toePitchDeg = sagToe * wSag + latToe * wLat;
        }

        private static Quaternion ComputeHandLocalRotFromWorld(Quaternion bodyRot, Vector3 fwdFallback, Vector3 rightFallback, bool isLeftHandBone, Vector3 fingerDir, Vector3 palmDir)
        {
            Quaternion normBody = Quaternion.Normalize(bodyRot);
            Vector3 fNorm = fingerDir.sqrMagnitude > 1e-4f ? fingerDir.normalized : fwdFallback;
            Vector3 pOrtho = palmDir - fNorm * Vector3.Dot(palmDir, fNorm);
            if (pOrtho.sqrMagnitude < 1e-4f)
            {
                Vector3 fb = Mathf.Abs(fNorm.y) < 0.9f ? Vector3.up : Vector3.forward;
                pOrtho = Vector3.Cross(fb, fNorm);
            }
            pOrtho = pOrtho.sqrMagnitude > 1e-4f ? pOrtho.normalized : rightFallback;
            Vector3 ctrlRight = isLeftHandBone ? pOrtho : -pOrtho;
            Vector3 ctrlUp = Vector3.Cross(fNorm, ctrlRight);
            ctrlUp = ctrlUp.sqrMagnitude > 1e-4f ? ctrlUp.normalized : Vector3.up;
            Quaternion ctrlWorld = Quaternion.LookRotation(fNorm, ctrlUp);
            Quaternion rigWorld = ctrlWorld * (isLeftHandBone ? LeftHandTrackingOffset : RightHandTrackingOffset);
            return Quaternion.Normalize(Quaternion.Inverse(normBody) * rigWorld);
        }

        private static Quaternion ComputeBipedalFootRotLocal(Quaternion legBodyRot, Vector3 fwd, Vector3 right, bool isLeftHandBone, float toePitchDeg, bool pointAlongShin = false)
        {
            Quaternion normBody = Quaternion.Normalize(legBodyRot);
            Vector3 legDown = normBody * Vector3.up;
            Vector3 baseDir = pointAlongShin ? legDown : (legDown * 0.65f + fwd * 0.76f).normalized;
            Vector3 handFwd = Quaternion.AngleAxis(toePitchDeg, right) * baseDir;
            // Under Rz(180°), bot.leftHand (isLeftHandBone=true) is the user's RIGHT leg; bot.rightHand (false) is the user's LEFT leg.
            Vector3 handUp = isLeftHandBone ? -right : right;
            if (handFwd.sqrMagnitude < 1e-4f || handUp.sqrMagnitude < 1e-4f)
                return Quaternion.identity;
            Quaternion ctrlWorld = Quaternion.LookRotation(handFwd.normalized, handUp.normalized);
            Quaternion rigWorld = ctrlWorld * (isLeftHandBone ? LeftHandTrackingOffset : RightHandTrackingOffset);
            return Quaternion.Normalize(Quaternion.Inverse(normBody) * rigWorld);
        }

        internal static bool ComputeLocalMode120Pose(
            out Vector3 legPos, out Quaternion legBodyRot, out Quaternion legHeadRot,
            out Vector3 legBotLPos, out Quaternion legBotLRot,
            out Vector3 legBotRPos, out Quaternion legBotRRot,
            float leadTimeSec = 0f)
        {
            legPos = Vector3.zero;
            legBodyRot = Quaternion.identity;
            legHeadRot = Quaternion.identity;
            legBotLPos = new Vector3(-0.19f, 0.68f, -0.02f);
            legBotRPos = new Vector3(0.19f, 0.68f, -0.02f);
            legBotLRot = Quaternion.identity;
            legBotRRot = Quaternion.identity;

            VRRig localRig = VRRig.LocalRig;
            if (localRig == null) return false;

            int animState = WalkSimLegsEnabled ? CurrentAnimState : WalkSimAnimState.Off;
            Vector3 userPos = localRig.transform.position;
            Vector3 fwd = GetWalkSimForward(localRig);
            float userYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            if (leadTimeSec > 0.001f && WalkSimLegsEnabled && animState > 0 && animState != WalkSimAnimState.Slide)
            {
                float yawLead = Mathf.Clamp(CurrentYawRateDeg * leadTimeSec, -16f, 16f);
                userYaw += yawLead;
                float yRad = userYaw * Mathf.Deg2Rad;
                fwd = new Vector3(Mathf.Sin(yRad), 0f, Mathf.Cos(yRad));
            }
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            float rigSc = localRig.scaleFactor > 0.01f ? localRig.scaleFactor : 1f;
            float topGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * rigSc;
            float fwdBias = -0.02f * rigSc;
            float baseX = userPos.x + fwd.x * fwdBias;
            float baseZ = userPos.z + fwd.z * fwdBias;
            float legTorsoY = userPos.y - topGap;
            float groundY = hasWalkSimGroundY ? lastWalkSimGroundY : (userPos.y - (0.56f + topGap / rigSc) * rigSc);
            float heightAboveGround = legTorsoY - (groundY + 0.04f * rigSc);
            // Under Rz(180°): chest faces FORWARD, back faces BACKWARD.
            // Local +X = world LEFT (bot.rightHand = user's LEFT leg), Local -X = world RIGHT (bot.leftHand = user's RIGHT leg),
            // Local +Y = world DOWN, Local +Z = world FORWARD.
            Quaternion flipZ = Quaternion.Euler(0f, 0f, 180f);

            if (QuestFullBodyTracker.IsTrackingActive && animState != WalkSimAnimState.Spider)
            {
                // Keep lower body rigidly welded to upper body (matches BotFormations.ApplyFullBodyLegs bit-for-bit);
                // FBT height calibration only scales foot/knee tracking relative to legPos.
                legPos = userPos + localRig.transform.rotation * new Vector3(0f, -topGap, fwdBias);
                legBodyRot = Quaternion.Normalize(Quaternion.Normalize(localRig.transform.rotation) * flipZ);
                Quaternion invLegRotFbt = Quaternion.Inverse(legBodyRot);
                Vector3 lFootWorld = legPos + (QuestFullBodyTracker.WorldLeftFootPos - QuestFullBodyTracker.WorldHipPos);
                Vector3 rFootWorld = legPos + (QuestFullBodyTracker.WorldRightFootPos - QuestFullBodyTracker.WorldHipPos);
                // Under Rz(180°), bot.rightHand (legBotRPos) is world Left Foot; bot.leftHand (legBotLPos) is world Right Foot.
                legBotRPos = Vector3.ClampMagnitude(invLegRotFbt * (lFootWorld - legPos) / rigSc, 0.96f);
                legBotLPos = Vector3.ClampMagnitude(invLegRotFbt * (rFootWorld - legPos) / rigSc, 0.96f);
                Vector3 lUp = QuestFullBodyTracker.WorldLeftFootUp.sqrMagnitude > 1e-4f ? QuestFullBodyTracker.WorldLeftFootUp.normalized : Vector3.up;
                Vector3 rUp = QuestFullBodyTracker.WorldRightFootUp.sqrMagnitude > 1e-4f ? QuestFullBodyTracker.WorldRightFootUp.normalized : Vector3.up;
                Vector3 lFwdRaw = Vector3.ProjectOnPlane(QuestFullBodyTracker.WorldLeftFootFwd, lUp);
                Vector3 rFwdRaw = Vector3.ProjectOnPlane(QuestFullBodyTracker.WorldRightFootFwd, rUp);
                Vector3 lFwd = lFwdRaw.sqrMagnitude > 1e-4f ? lFwdRaw.normalized : fwd;
                Vector3 rFwd = rFwdRaw.sqrMagnitude > 1e-4f ? rFwdRaw.normalized : fwd;
                Vector3 lRightRaw = Vector3.Cross(lUp, lFwd);
                Vector3 rRightRaw = Vector3.Cross(rUp, rFwd);
                Vector3 lRight = lRightRaw.sqrMagnitude > 1e-4f ? lRightRaw.normalized : right;
                Vector3 rRight = rRightRaw.sqrMagnitude > 1e-4f ? rRightRaw.normalized : right;
                legBotRRot = ComputeHandLocalRotFromWorld(legBodyRot, lFwd, lRight, false, lFwd, -lUp);
                legBotLRot = ComputeHandLocalRotFromWorld(legBodyRot, rFwd, rRight, true, rFwd, -rUp);
                legHeadRot = Quaternion.Euler(LegHeadRotX, LegHeadRotY, LegHeadRotZ);
                return true;
            }

            if (animState > 0)
            {
                float predPhase = (leadTimeSec > 0.001f && CurrentWalkCycleSpeed > 0.001f)
                    ? ((CurrentWalkPhase + CurrentWalkCycleSpeed * leadTimeSec) % 1f)
                    : CurrentWalkPhase;
                float phaseRad = predPhase * Mathf.PI * 2f;
                float wsSin = Mathf.Sin(phaseRad);
                float wsCos = Mathf.Cos(phaseRad);
                float wsSpd = Mathf.Clamp(CurrentHorizSpeedNorm, 0f, 1.5f);

                switch (animState)
                {
                    case WalkSimAnimState.Spider:
                        {
                            if (HasSpiderSurfaceData)
                            {
                                Quaternion upperSpRotS = SpiderUpperBodyRot;
                                legBodyRot = SpiderLowerBodyRot;
                                legPos = userPos + upperSpRotS * new Vector3(0f, -topGap, fwdBias);
                                Quaternion invLegRotS = Quaternion.Inverse(legBodyRot);
                                // Under Rz(180°), bot.rightHand (legBotRPos) is world Back-Left; bot.leftHand (legBotLPos) is world Back-Right
                                legBotRPos = Vector3.ClampMagnitude(invLegRotS * (SpiderWorldBL - legPos) / rigSc, 0.94f);
                                legBotLPos = Vector3.ClampMagnitude(invLegRotS * (SpiderWorldBR - legPos) / rigSc, 0.94f);
                                Vector3 backFwdS = ProjectTangent(spiderBackForward, SpiderBackNormal, fwd);
                                Vector3 backRightS = Vector3.Cross(SpiderBackNormal, backFwdS).normalized;
                                Vector3 blTan = Vector3.ProjectOnPlane(-backFwdS * 0.55f - backRightS * 0.78f, SpiderNormBL);
                                Vector3 brTan = Vector3.ProjectOnPlane(-backFwdS * 0.55f + backRightS * 0.78f, SpiderNormBR);
                                Vector3 blFingerS = ((blTan.sqrMagnitude > 0.001f ? blTan.normalized : -backFwdS) - SpiderNormBL * 0.25f).normalized;
                                Vector3 brFingerS = ((brTan.sqrMagnitude > 0.001f ? brTan.normalized : -backFwdS) - SpiderNormBR * 0.25f).normalized;
                                legBotRRot = ComputeHandLocalRotFromWorld(legBodyRot, -backFwdS, backRightS, false, blFingerS, -SpiderNormBL);
                                legBotLRot = ComputeHandLocalRotFromWorld(legBodyRot, -backFwdS, backRightS, true, brFingerS, -SpiderNormBR);
                                break;
                            }
                            float spPitch = CurrentBodyPitchDeg > 5f ? Mathf.Min(CurrentBodyPitchDeg, 78f) : 76f;
                            float legYaw = hasSpiderLegYaw ? spiderLegYaw : userYaw;
                            Quaternion upperSpRot = Quaternion.Euler(spPitch, userYaw, CurrentBodyRollDeg);
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(spPitch, legYaw, -CurrentBodyRollDeg * 0.5f) * flipZ);
                            legPos = userPos + upperSpRot * new Vector3(0f, -topGap, fwdBias);
                            if (legPos.y < groundY + 0.36f * rigSc)
                                legPos.y = groundY + 0.36f * rigSc;
                            float lyRad = legYaw * Mathf.Deg2Rad;
                            Vector3 legFwd = new Vector3(Mathf.Sin(lyRad), 0f, Mathf.Cos(lyRad));
                            Vector3 legRight = new Vector3(legFwd.z, 0f, -legFwd.x);
                            float spBasePhase = predPhase + spiderTurnStepPhase;
                            float spAmp = Mathf.Clamp01(Mathf.Max(wsSpd > 0.05f ? Mathf.Clamp(wsSpd * 1.15f, 0.35f, 1.25f) : 0f, Mathf.Abs(Mathf.DeltaAngle(userYaw, legYaw)) / 24f));
                            // Metachronal delay: back-left (+0.75) & back-right (+0.25) lag 0.25 cycle after front arms
                            EvaluateSpiderStep(spBasePhase + 0.75f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float blFwd, out float blLift, out float blOut);
                            EvaluateSpiderStep(spBasePhase + 0.25f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float brFwd, out float brLift, out float brOut);
                            Vector3 worldBL = legPos - legRight * ((0.44f + blOut) * rigSc) - legFwd * ((0.44f - blFwd) * rigSc);
                            worldBL.y = groundY + (0.04f + blLift) * rigSc;
                            Vector3 worldBR = legPos + legRight * ((0.44f + brOut) * rigSc) - legFwd * ((0.44f - brFwd) * rigSc);
                            worldBR.y = groundY + (0.04f + brLift) * rigSc;
                            Quaternion invLegRot = Quaternion.Inverse(legBodyRot);
                            // Under Rz(180°), bot.rightHand (legBotRPos) is world LEFT leg, bot.leftHand (legBotLPos) is world RIGHT leg
                            legBotRPos = Vector3.ClampMagnitude(invLegRot * (worldBL - legPos) / rigSc, 0.94f);
                            legBotLPos = Vector3.ClampMagnitude(invLegRot * (worldBR - legPos) / rigSc, 0.94f);
                            Vector3 blFinger = (-legFwd * 0.55f - legRight * 0.78f + Vector3.down * 0.28f).normalized;
                            Vector3 brFinger = (-legFwd * 0.55f + legRight * 0.78f + Vector3.down * 0.28f).normalized;
                            legBotRRot = ComputeHandLocalRotFromWorld(legBodyRot, -legFwd, legRight, false, blFinger, Vector3.down);
                            legBotLRot = ComputeHandLocalRotFromWorld(legBodyRot, -legFwd, legRight, true, brFinger, Vector3.down);
                            break;
                        }
                    case WalkSimAnimState.Sit:
                        {
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(-4f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, Mathf.Max(groundY + 0.10f * rigSc, userPos.y - (topGap - 0.02f * rigSc)), baseZ);
                            float sitFootY = Mathf.Clamp((legPos.y - (groundY + 0.04f * rigSc)) / rigSc + 0.04f, 0.08f, 0.16f);
                            legBotRPos = new Vector3(0.12f, sitFootY, 0.80f);
                            legBotLPos = new Vector3(-0.12f, sitFootY, 0.80f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, -45f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, -45f);
                            break;
                        }
                    case WalkSimAnimState.LieDown:
                        {
                            float liePitch = CurrentBodyPitchDeg < -5f ? CurrentBodyPitchDeg : -86f;
                            Quaternion upperLieRot = Quaternion.Euler(liePitch, userYaw, 0f);
                            legBodyRot = Quaternion.Normalize(upperLieRot * flipZ);
                            legPos = userPos + upperLieRot * (new Vector3(0f, -topGap, fwdBias));
                            legBotRPos = new Vector3(0.12f, 0.82f, 0.04f);
                            legBotLPos = new Vector3(-0.12f, 0.82f, 0.04f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 0f, pointAlongShin: true);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 0f, pointAlongShin: true);
                            break;
                        }
                    case WalkSimAnimState.Flip:
                        {
                            Quaternion upperFlipRot = Quaternion.Euler(CurrentBodyPitchDeg + CurrentFlipPitchDeg, userYaw, CurrentBodyRollDeg + CurrentFlipRollDeg);
                            legBodyRot = Quaternion.Normalize(upperFlipRot * flipZ);
                            legPos = userPos + upperFlipRot * (new Vector3(0f, -topGap, fwdBias));
                            legBotRPos = new Vector3(0.13f, 0.44f, 0.22f);
                            legBotLPos = new Vector3(-0.13f, 0.44f, 0.22f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 0f, pointAlongShin: false);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 0f, pointAlongShin: false);
                            break;
                        }
                    case WalkSimAnimState.Slide:
                        {
                            Vector3 sf = (slideDir.x * slideDir.x + slideDir.z * slideDir.z > 0.01f)
                                ? new Vector3(slideDir.x, 0f, slideDir.z).normalized
                                : fwd;
                            Vector3 sr = new Vector3(sf.z, 0f, -sf.x);
                            float slideYaw = Mathf.Atan2(sf.x, sf.z) * Mathf.Rad2Deg;
                            float slidePitch = CurrentBodyPitchDeg < -0.5f ? Mathf.Clamp(CurrentBodyPitchDeg, -55f, 0f) : -55f;
                            Quaternion upperSlideRot = Quaternion.Euler(slidePitch, slideYaw, 0f);
                            legBodyRot = Quaternion.Normalize(upperSlideRot * flipZ);
                            legPos = userPos + upperSlideRot * (new Vector3(0f, -(topGap + 0.02f * rigSc), fwdBias));
                            if (legPos.y < groundY + 0.16f * rigSc)
                                legPos.y = groundY + 0.16f * rigSc;
                            legBotRPos = slideLeftLead ? new Vector3(0.12f, 0.78f, 0.39f) : new Vector3(0.13f, 0.75f, 0.37f);
                            legBotLPos = slideLeftLead ? new Vector3(-0.13f, 0.75f, 0.37f) : new Vector3(-0.12f, 0.78f, 0.39f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, sf, sr, false, 0f, pointAlongShin: true);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, sf, sr, true, 0f, pointAlongShin: true);
                            break;
                        }
                    case WalkSimAnimState.Crouch:
                    case WalkSimAnimState.CrouchWalk:
                        {
                            bool cwMoving = animState == WalkSimAnimState.CrouchWalk;
                            float baseY = Mathf.Clamp(heightAboveGround / rigSc, 0.44f, 0.54f);
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(6f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            if (cwMoving)
                            {
                                float cwNormSpd = Mathf.Clamp(wsSpd / 0.30f, 0.20f, 1.20f);
                                EvaluateClassicWalkLegLocal(predPhase, CurrentMoveDirX, CurrentMoveDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, baseY, 0.34f, true, out float lx, out float ly, out float lz, out float lp);
                                EvaluateClassicWalkLegLocal(predPhase + 0.5f, CurrentMoveDirX, CurrentMoveDirZ, cwNormSpd, 0.14f, 0.12f, 0.06f, baseY, 0.34f, false, out float rx, out float ry, out float rz, out float rp);
                                legBotRPos = new Vector3(lx + 0.01f, ly, lz + 0.06f);
                                legBotLPos = new Vector3(rx - 0.01f, ry, rz + 0.06f);
                                legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, lp * 0.6f);
                                legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, rp * 0.6f);
                            }
                            else
                            {
                                legBotRPos = new Vector3(0.145f, baseY, 0.08f);
                                legBotLPos = new Vector3(-0.145f, baseY, 0.08f);
                                legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, -4f);
                                legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, -4f);
                            }
                            break;
                        }
                    case WalkSimAnimState.Sprint:
                        {
                            float baseY = Mathf.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                            float spNorm = Mathf.Clamp(wsSpd, 0.35f, 1.35f);
                            EvaluateClassicWalkLegLocal(predPhase, CurrentMoveDirX, CurrentMoveDirZ, spNorm, 0.30f, 0.28f, 0.24f, baseY, 0.48f, true, out float lx, out float ly, out float lz, out float lp);
                            EvaluateClassicWalkLegLocal(predPhase + 0.5f, CurrentMoveDirX, CurrentMoveDirZ, spNorm, 0.30f, 0.28f, 0.24f, baseY, 0.48f, false, out float rx, out float ry, out float rz, out float rp);
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(6f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY - 0.02f * rigSc, baseZ);
                            legBotRPos = new Vector3(lx, ly, lz);
                            legBotLPos = new Vector3(rx, ry, rz);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, lp);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, rp);
                            break;
                        }
                    case WalkSimAnimState.Walk:
                        {
                            float baseY = Mathf.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                            float wkNorm = Mathf.Clamp(wsSpd / 0.55f, 0.15f, 1.35f);
                            EvaluateClassicWalkLegLocal(predPhase, CurrentMoveDirX, CurrentMoveDirZ, wkNorm, 0.26f, 0.24f, 0.16f, baseY, 0.56f, true, out float lx, out float ly, out float lz, out float lp);
                            EvaluateClassicWalkLegLocal(predPhase + 0.5f, CurrentMoveDirX, CurrentMoveDirZ, wkNorm, 0.26f, 0.24f, 0.16f, baseY, 0.56f, false, out float rx, out float ry, out float rz, out float rp);
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(1.0f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY - 0.02f * rigSc, baseZ);
                            legBotRPos = new Vector3(lx, ly, lz);
                            legBotLPos = new Vector3(rx, ry, rz);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, lp);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, rp);
                            break;
                        }
                    case WalkSimAnimState.JumpUp:
                        {
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(-6f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            legBotRPos = new Vector3(0.115f, 0.64f, 0.16f);
                            legBotLPos = new Vector3(-0.115f, 0.76f, -0.10f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 12f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 16f);
                            break;
                        }
                    case WalkSimAnimState.JumpFall:
                        {
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(4f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            legBotRPos = new Vector3(0.115f, 0.80f, 0.06f);
                            legBotLPos = new Vector3(-0.115f, 0.80f, 0.06f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, -8f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, -8f);
                            break;
                        }
                    case WalkSimAnimState.Land:
                        {
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(6f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            legBotRPos = new Vector3(0.14f, 0.66f, 0.06f);
                            legBotLPos = new Vector3(-0.14f, 0.66f, 0.06f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, -6f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, -6f);
                            break;
                        }
                    case WalkSimAnimState.Fly:
                        {
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(4f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            legBotRPos = new Vector3(0.115f, 0.82f, -0.12f);
                            legBotLPos = new Vector3(-0.115f, 0.82f, -0.12f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 22f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 22f);
                            break;
                        }
                    default:
                        {
                            float standY = Mathf.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                            legBodyRot = Quaternion.Normalize(Quaternion.Euler(0f, userYaw, 0f) * flipZ);
                            legPos = new Vector3(baseX, legTorsoY, baseZ);
                            legBotRPos = new Vector3(0.115f, standY, 0.02f);
                            legBotLPos = new Vector3(-0.115f, standY, 0.02f);
                            legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 0f);
                            legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 0f);
                            break;
                        }
                }
            }
            else
            {
                // VR mode: compute stride straight from LocalRig delta on the same frame
                float nowT = Time.realtimeSinceStartup;
                Vector3 vel = Vector3.zero;
                if (hasLocalVrLegsPrev)
                {
                    float dt = nowT - localVrLegsPrevTime;
                    if (dt > 0.001f && dt < 0.25f)
                    {
                        vel = (userPos - localVrLegsPrevPos) / dt;
                        localVrLegsPrevPos = userPos;
                        localVrLegsPrevTime = nowT;
                        float hSpd = Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
                        if (hSpd > 0.14f)
                        {
                            localVrLegsStepPhase += dt * Mathf.Clamp(hSpd * 2.5f, 2.2f, 13.5f);
                            localVrLegsAmp = Mathf.Lerp(localVrLegsAmp, Mathf.Clamp(hSpd / 2.0f, 0.18f, 1.0f), 1f - Mathf.Exp(-10f * dt));
                        }
                        else
                        {
                            localVrLegsAmp *= Mathf.Exp(-8f * dt);
                        }
                    }
                    else if (dt >= 0.25f)
                    {
                        localVrLegsPrevPos = userPos;
                        localVrLegsPrevTime = nowT;
                    }
                }
                else
                {
                    hasLocalVrLegsPrev = true;
                    localVrLegsPrevPos = userPos;
                    localVrLegsPrevTime = nowT;
                }

                float fwdVel = vel.x * fwd.x + vel.z * fwd.z;
                float walkLean = Mathf.Clamp(fwdVel * 1.4f, -6f, 8f);
                legBodyRot = Quaternion.Normalize(Quaternion.Euler(walkLean * 0.45f, userYaw, 0f) * flipZ);
                float vrBaseY = Mathf.Clamp(heightAboveGround / rigSc, 0.76f, 0.84f);
                if (localVrLegsAmp <= 0.02f)
                {
                    legBotRPos = new Vector3(0.115f, vrBaseY, 0.04f);
                    legBotLPos = new Vector3(-0.115f, vrBaseY, 0.04f);
                    legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, 0f);
                    legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, 0f);
                }
                else
                {
                    float rightVel = vel.x * right.x + vel.z * right.z;
                    float vrSpd = Mathf.Sqrt(fwdVel * fwdVel + rightVel * rightVel);
                    float vrDirX = vrSpd > 0.08f ? rightVel / vrSpd : 0f;
                    float vrDirZ = vrSpd > 0.08f ? fwdVel / vrSpd : 1f;
                    float vrPhase = localVrLegsStepPhase / (Mathf.PI * 2f);
                    EvaluateClassicWalkLegLocal(vrPhase, vrDirX, vrDirZ, localVrLegsAmp, 0.26f, 0.24f, 0.16f, vrBaseY, 0.56f, true, out float lx, out float ly, out float lz, out float lp);
                    EvaluateClassicWalkLegLocal(vrPhase + 0.5f, vrDirX, vrDirZ, localVrLegsAmp, 0.26f, 0.24f, 0.16f, vrBaseY, 0.56f, false, out float rx, out float ry, out float rz, out float rp);
                    legBotRPos = new Vector3(lx, Mathf.Max(0.56f, ly), lz);
                    legBotLPos = new Vector3(rx, Mathf.Max(0.56f, ry), rz);
                    legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, false, lp);
                    legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, fwd, right, true, rp);
                }
                legPos = new Vector3(baseX, legTorsoY, baseZ);
            }

            legHeadRot = Quaternion.Euler(LegHeadRotX, LegHeadRotY, LegHeadRotZ);
            return true;
        }

        internal static bool TryGetLocalEmoteLegPose(
            out Vector3 legPos, out Quaternion legBodyRot, out Quaternion legHeadRot,
            out Vector3 legBotLPos, out Quaternion legBotLRot,
            out Vector3 legBotRPos, out Quaternion legBotRRot)
        {
            legPos = Vector3.zero;
            legBodyRot = Quaternion.identity;
            legHeadRot = Quaternion.Euler(LegHeadRotX, LegHeadRotY, LegHeadRotZ);
            legBotLPos = new Vector3(-0.19f, 0.68f, -0.02f);
            legBotRPos = new Vector3(0.19f, 0.68f, -0.02f);
            legBotLRot = Quaternion.identity;
            legBotRRot = Quaternion.identity;

            VRRig localRig = VRRig.LocalRig;
            if (localRig == null) return false;

            bool useSoloLegs = false;
            bool hasData = false;
            Vector3 lLegZ = default, rLegZ = default;
            float lPitch = 0f, rPitch = 0f, hipRoll = 0f, hipYaw = 0f, hipsYOff = 0f;
            bool fullBodyRot = false;
            Quaternion emoteRot = Quaternion.identity;
            float nowT = Time.realtimeSinceStartup;
            lock (localEmoteLock)
            {
                if (soloEmoteLegsActive && (nowT - soloEmoteLegsLastAt) < 0.6f)
                {
                    useSoloLegs = true;
                    hasData = true;
                    lLegZ = soloLLegPos;
                    rLegZ = soloRLegPos;
                    lPitch = soloLFootPitch;
                    rPitch = soloRFootPitch;
                    hipRoll = soloHipRoll;
                    hipYaw = soloHipYaw;
                    fullBodyRot = soloFullBodyRot;
                    hipsYOff = soloLegHipsYOffset;
                    emoteRot = soloUpperRot;
                }
                else if (localEmoteActive && (nowT - localEmoteLastAt) < 0.6f)
                {
                    hasData = leHasLegPose;
                    lLegZ = leLLegPos;
                    rLegZ = leRLegPos;
                    lPitch = leLFootPitch;
                    rPitch = leRFootPitch;
                    hipRoll = leHipRoll;
                    hipYaw = leHipYaw;
                    fullBodyRot = leFullBodyRot;
                    emoteRot = HasLocalEmoteRigRot ? LocalEmoteBodyRot : localRig.transform.rotation;
                }
                else
                {
                    return false;
                }
            }
            _ = useSoloLegs;

            Vector3 userPos = localRig.transform.position;
            float rigSc = localRig.scaleFactor > 0.01f ? localRig.scaleFactor : 1f;
            float topGap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * rigSc;
            float fwdBias = -0.02f * rigSc;
            Quaternion flipZ = Quaternion.Euler(0f, 0f, 180f);

            Vector3 eFwd = emoteRot * Vector3.forward;
            eFwd.y = 0f;
            eFwd = eFwd.sqrMagnitude > 0.0001f ? eFwd.normalized : GetWalkSimForward(localRig);
            Vector3 eRight = new Vector3(eFwd.z, 0f, -eFwd.x);
            Quaternion worldUpperRot = Quaternion.Normalize(emoteRot);

            // Glue lower rig strictly to upper rig (zero double-counted hipsYOff separation or yaw/roll drift)
            _ = hipsYOff;
            legPos = userPos + worldUpperRot * new Vector3(0f, -topGap, fwdBias);
            float groundY = hasWalkSimGroundY ? lastWalkSimGroundY : (userPos.y - 1.06f * rigSc);
            if (legPos.y < groundY + 0.12f * rigSc)
                legPos.y = groundY + 0.12f * rigSc;

            if (hasData)
            {
                legBodyRot = Quaternion.Normalize(worldUpperRot * flipZ);
                // Rz(180°) leg coordinates (+X=left, +Y=down, +Z=fwd):
                // lLegZ (user's LEFT foot) -> bot.rightHand (legBotRPos); rLegZ (user's RIGHT foot) -> bot.leftHand (legBotLPos).
                float floorFootY = Mathf.Clamp((legPos.y - (groundY + 0.04f * rigSc)) / rigSc, 0.42f, 0.84f);
                float lY = lLegZ.y;
                float rY = rLegZ.y;
                if (!fullBodyRot)
                {
                    float maxRawY = Mathf.Max(lY, rY);
                    if (maxRawY > 0.15f)
                    {
                        float pinShift = Mathf.Clamp(floorFootY - maxRawY, -0.25f, 0.30f);
                        lY += pinShift;
                        rY += pinShift;
                    }
                }
                float minFootY = fullBodyRot ? 0.24f : 0.06f;
                float maxFootY = fullBodyRot ? 0.86f : floorFootY;
                legBotRPos = new Vector3(
                    Mathf.Clamp(lLegZ.x, -0.62f, 0.62f),
                    Mathf.Clamp(lY, minFootY, maxFootY),
                    Mathf.Clamp(lLegZ.z, -0.62f, 0.68f));
                legBotLPos = new Vector3(
                    Mathf.Clamp(rLegZ.x, -0.62f, 0.62f),
                    Mathf.Clamp(rY, minFootY, maxFootY),
                    Mathf.Clamp(rLegZ.z, -0.62f, 0.68f));
                legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, eFwd, eRight, false, lPitch, pointAlongShin: fullBodyRot);
                legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, eFwd, eRight, true, rPitch, pointAlongShin: fullBodyRot);
            }
            else
            {
                legBodyRot = Quaternion.Normalize(worldUpperRot * flipZ);
                float standY = Mathf.Clamp((userPos.y - topGap - (groundY + 0.04f * rigSc)) / rigSc - LegKneeBend, 0.42f, 0.58f);
                legBotRPos = new Vector3(0.16f, standY, 0.04f + LegKneeBend * 0.45f);
                legBotLPos = new Vector3(-0.16f, standY, 0.04f + LegKneeBend * 0.45f);
                legBotRRot = ComputeBipedalFootRotLocal(legBodyRot, eFwd, eRight, false, 0f);
                legBotLRot = ComputeBipedalFootRotLocal(legBodyRot, eFwd, eRight, true, 0f);
            }
            return true;
        }

        internal static bool TryApplyParkedGroundPose(VRRig rig)
        {
            if (rig == null || !hasPuppetParkedPose || !PhotonNetwork.InRoom || puppetParkedPos.sqrMagnitude < 1.0f) return false;
            try
            {
                rig.transform.SetPositionAndRotation(puppetParkedPos, puppetParkedRot);
                if (rig.leftHand != null && rig.leftHand.rigTarget != null)
                {
                    rig.leftHand.rigTarget.localPosition = new Vector3(-0.22f, -0.54f, 0.05f);
                    rig.leftHand.rigTarget.localRotation = Quaternion.Euler(20f, 0f, -15f);
                }
                if (rig.rightHand != null && rig.rightHand.rigTarget != null)
                {
                    rig.rightHand.rigTarget.localPosition = new Vector3(0.22f, -0.54f, 0.05f);
                    rig.rightHand.rigTarget.localRotation = Quaternion.Euler(20f, 0f, 15f);
                }
                if (rig.head != null && rig.head.rigTarget != null)
                {
                    rig.head.rigTarget.rotation = puppetParkedRot;
                }
                return true;
            }
            catch { return false; }
        }

        private static void ToggleGesture(int gesture)
        {
            if (CurrentGesture == gesture)
            {
                CurrentGesture = WalkSimGesture.None;
                gestureTimer = 0f;
            }
            else
            {
                CurrentGesture = gesture;
                gestureTimer = 0f;
                prevClapSin = 0f;
            }
        }

        internal static bool TryGetHeadGestureOffset(out Quaternion offset)
        {
            offset = Quaternion.identity;
            if (CurrentHeadGesture == WalkSimHeadGesture.NodYes)
            {
                offset = Quaternion.Euler(Mathf.Sin(headGestureTimer * 9.5f) * 20f, 0f, 0f);
                return true;
            }
            if (CurrentHeadGesture == WalkSimHeadGesture.ShakeNo)
            {
                offset = Quaternion.Euler(0f, Mathf.Sin(headGestureTimer * 11f) * 26f, 0f);
                return true;
            }
            return false;
        }

        private static void PlayLocalFootTap(bool isLeft, float volume)
        {
            try
            {
                var rig = VRRig.LocalRig;
                if (rig != null)
                    rig.PlayHandTapLocal(0, isLeft, Mathf.Clamp(volume, 0.02f, 0.5f));
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GorillaIKMgr), nameof(GorillaIKMgr.LateUpdate))]
    internal static class LegsNotArmsIkPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ref JobHandle ___jobXformHandle)
        {
            if (!BananaLegsWalkSim.IsAnyLegsActive || BananaLegsWalkSim.BotLegsModeRequested || InProcessPhotonBot.IsJoined || QuestFullBodyTracker.IsTrackingActive) return;
            try
            {
                ___jobXformHandle.Complete();
                BananaLegsWalkSim.AlignAllLeggyHands();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(VRRig), "PostTick")]
    internal static class LegsWalkSimSlideTiltPatch
    {
        [HarmonyPostfix]
        private static void Postfix(VRRig __instance)
        {
            if (__instance == null || __instance != VRRig.LocalRig)
                return;
            if (BananaLegsWalkSim.HasLocalEmoteRigRot)
            {
                try
                {
                    __instance.transform.rotation = BananaLegsWalkSim.LocalEmoteBodyRot;
                    if (__instance.head != null && __instance.head.rigTarget != null)
                    {
                        BananaLegsWalkSim.MarkLocalHeadDirtyByEmote();
                        __instance.head.rigTarget.rotation = BananaLegsWalkSim.LocalEmoteHeadRot;
                    }
                }
                catch { }
            }
            else
            {
                if (!BananaEmoteWheel.IsLocalSoloEmoteActive)
                {
                    BananaLegsWalkSim.CaptureDefaultLocalHeadRot();
                    if (!XRSettings.isDeviceActive && BananaLegsWalkSim.LocalHeadDirtyByEmote)
                        BananaLegsWalkSim.ResetLocalHeadRigRotation();
                }
                if (!BananaEmoteWheel.IsLocalSoloEmoteActive &&
                    QuestFullBodyTracker.IsTrackingActive &&
                    !BananaLegsWalkSim.IsPuppetWalkSimActive &&
                    BananaLegsWalkSim.CurrentAnimState != BananaLegsWalkSim.WalkSimAnimState.Spider)
                {
                    try { QuestFullBodyTracker.ApplyUpperBodyToLocalRig(__instance); } catch { }
                }
                else
                {
                    try { QuestFullBodyTracker.RestoreLocalRigIkIfNeeded(__instance); } catch { }
                }
                if (BananaLegsWalkSim.WalkSimLegsEnabled)
                {
                    if (BananaLegsWalkSim.HasSpiderSurfaceData && BananaLegsWalkSim.CurrentAnimState == BananaLegsWalkSim.WalkSimAnimState.Spider)
                    {
                        try
                        {
                            __instance.transform.rotation = BananaLegsWalkSim.SpiderUpperBodyRot;
                        }
                        catch { }
                    }
                    else
                    {
                        float pitch = BananaLegsWalkSim.CurrentBodyPitchDeg + BananaLegsWalkSim.CurrentFlipPitchDeg;
                        float roll = BananaLegsWalkSim.CurrentBodyRollDeg + BananaLegsWalkSim.CurrentFlipRollDeg;
                        if (Mathf.Abs(pitch) >= 0.25f || Mathf.Abs(roll) >= 0.25f)
                        {
                            try
                            {
                                __instance.transform.rotation = __instance.transform.rotation * Quaternion.Euler(pitch, 0f, roll);
                            }
                            catch { }
                        }
                    }
                    if (!BananaEmoteWheel.IsLocalSoloEmoteActive &&
                        BananaLegsWalkSim.TryGetHeadGestureOffset(out Quaternion headOff) &&
                        __instance.head != null && __instance.head.rigTarget != null)
                    {
                        try
                        {
                            BananaLegsWalkSim.MarkLocalHeadDirtyByEmote();
                            __instance.head.rigTarget.localRotation = headOff;
                        }
                        catch { }
                    }
                }
            }
            if (BananaLegsWalkSim.ShouldParkLocalRigForPuppet)
            {
                BananaLegsWalkSim.CaptureLivePuppetPoseFromRig(__instance);
                if (BananaLegsWalkSim.TryApplyParkedGroundPose(__instance))
                {
                    if (!InProcessPhotonBot.IsActive)
                    {
                        try { BananaLegsWalkSim.ActiveBridge?.PushLegStatePostTick(); } catch { }
                    }
                    return;
                }
            }
            if (!InProcessPhotonBot.IsActive)
            {
                try { BananaLegsWalkSim.ActiveBridge?.PushLegStatePostTick(); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(VRRig), "SerializeWriteShared")]
    internal static class LegsWriteSyncPatch
    {
        [HarmonyPrefix]
        private static void Prefix(VRRig __instance)
        {
            if (__instance == null || __instance != VRRig.LocalRig) return;
            if (BananaLegsWalkSim.ShouldParkLocalRigForPuppet)
            {
                try { BananaLegsWalkSim.TryApplyParkedGroundPose(__instance); } catch { }
            }
            else if (!BananaLegsWalkSim.HasLocalEmoteRigRot &&
                !BananaEmoteWheel.IsLocalSoloEmoteActive &&
                QuestFullBodyTracker.IsTrackingActive &&
                BananaLegsWalkSim.CurrentAnimState != BananaLegsWalkSim.WalkSimAnimState.Spider)
            {
                try { QuestFullBodyTracker.ApplyUpperBodyToLocalRig(__instance); } catch { }
            }
            else
            {
                try { QuestFullBodyTracker.RestoreLocalRigIkIfNeeded(__instance); } catch { }
            }
            if (!InProcessPhotonBot.IsActive)
            {
                try { BananaLegsWalkSim.ActiveBridge?.PushLegStatePostTick(networkSyncTick: true); } catch { }
            }
        }

        [HarmonyPostfix]
        private static void Postfix(VRRig __instance)
        {
            if (__instance == null || __instance != VRRig.LocalRig) return;
            if (InProcessPhotonBot.IsJoined)
            {
                try { InProcessPhotonBot.OnLocalRigSerialized(0.005f); } catch { }
            }
        }
    }
}
