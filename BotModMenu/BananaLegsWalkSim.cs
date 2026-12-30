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

        public static bool IsPuppetRideActive => ActiveBridge != null && ActiveBridge.Mode == 124 && ActiveBridge.NemesisPuppetRide;

        public static Vector3 GetPuppetPilotPosition()
        {
            var p = GTPlayer.Instance;
            if (p != null && p.bodyCollider != null)
                return p.bodyCollider.transform.position;
            return VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : Vector3.zero;
        }

        public static void CapturePuppetParkedGroundPose()
        {
            var p = GTPlayer.Instance;
            var rig = VRRig.LocalRig;
            float scale = p != null ? Mathf.Max(0.25f, p.scale) : 1f;
            Vector3 bodyPos = (p != null && p.bodyCollider != null)
                ? p.bodyCollider.transform.position
                : (rig != null ? rig.transform.position : Vector3.zero);
            float groundY = bodyPos.y - 0.56f * scale;
            if (p != null && Physics.Raycast(bodyPos + Vector3.up * (0.6f * scale), Vector3.down, out RaycastHit hit, 4.0f * scale, p.locomotionEnabledLayers, QueryTriggerInteraction.Ignore))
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
                }
            }
            catch { }
            hasPuppetParkedPose = false;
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
                if (!BotLegsWalkSimEnabled)
                {
                    SetBotLegsWalkSim(true);
                    puppetAutoEnabledWalkSim = true;
                }
                else
                {
                    puppetAutoEnabledWalkSim = false;
                }
                puppetRideWasActive = true;
                ActiveBridge.TargetMode = 0;
                ActiveBridge.FormationControlMode = 0;
                ActiveBridge.Mode = 124;
                ActiveBridge.NemesisPuppetRide = true;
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
        private static bool usingBotLegs;
        private static bool botLegsWalkSimRequested;
        private static bool hasPendingSavedLegs;
        private static bool pendingSavedLegsNotArms;
        private static bool pendingSavedWalkSim;
        private static bool pendingSavedBotLegsWalkSim;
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
            hasPendingSavedLegs = pendingSavedLegsNotArms || pendingSavedWalkSim || pendingSavedBotLegsWalkSim;
        }

        public static void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.WalkSimSpeedPresetIndex = Mathf.Clamp(SpeedPresetIndex, 0, SpeedMultipliers.Length - 1);
            cfg.WalkSimFootstepSfx = FootstepSfxEnabled;
            cfg.SpiderWallClimb = SpiderWallClimbEnabled;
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
        }

        public static bool LegsNotArmsEnabled => legsStandaloneEnabled;
        public static bool WalkSimLegsEnabled => walkSimEnabled;
        public static bool BotLegsWalkSimEnabled => walkSimEnabled && botLegsWalkSimRequested;
        public static bool NetworkedWalkSimEnabled => walkSimEnabled && !botLegsWalkSimRequested;
        public static bool BotLegsModeRequested => botLegsWalkSimRequested;
        public static bool IsAnyLegsActive => legsStandaloneEnabled || (walkSimEnabled && !usingBotLegs);
        public static int CurrentAnimState { get; private set; }
        public static bool IsSpiderModeActive => isSpiderMode;
        private static bool isSpiderMode;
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
        private static bool spiderFootSmoothInit;
        private static Vector3 smoothSpiderFL, smoothSpiderFR, smoothSpiderBL, smoothSpiderBR;
        private static Vector3 smoothSpiderNormFL = Vector3.up, smoothSpiderNormFR = Vector3.up, smoothSpiderNormBL = Vector3.up, smoothSpiderNormBR = Vector3.up;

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
            spiderFootSmoothInit = false;
            smoothSpiderNormFL = Vector3.up;
            smoothSpiderNormFR = Vector3.up;
            smoothSpiderNormBL = Vector3.up;
            smoothSpiderNormBR = Vector3.up;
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

            // Ray 1 (front-legs-first wall/slope reach): catch walls or steep slopes ahead before the body rotates
            if (isFront)
            {
                Vector3 reachOrigin = hipOrigin + surfNormal * (0.18f * scale);
                Vector3 reachVec = (surfPt - hipOrigin) + surfFwd * (0.30f * scale);
                if (reachVec.sqrMagnitude > 0.0001f &&
                    Physics.Raycast(reachOrigin, reachVec.normalized, out RaycastHit frontHit, 1.20f * scale, layers, QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(frontHit.normal, surfNormal) < 0.90f)
                {
                    contactNorm = frontHit.normal.normalized;
                    contactPos = frontHit.point + contactNorm * liftOff;
                    return;
                }
            }

            // Ray 2 (main uneven-ground / wall / ceiling contact probe)
            if (Physics.Raycast(surfPt + surfNormal * (0.65f * scale), -surfNormal, out RaycastHit mainHit, 1.70f * scale, layers, QueryTriggerInteraction.Ignore))
            {
                contactNorm = mainHit.normal.normalized;
                contactPos = mainHit.point + contactNorm * liftOff;
                return;
            }

            // Ray 3 (convex ledge / corner wrap fallback)
            Vector3 wrapOrigin = surfPt - surfNormal * (0.32f * scale);
            Vector3 backVec = hipOrigin - surfPt;
            if (backVec.sqrMagnitude > 0.0001f &&
                Physics.Raycast(wrapOrigin, backVec.normalized, out RaycastHit wrapHit, 1.05f * scale, layers, QueryTriggerInteraction.Ignore))
            {
                contactNorm = wrapHit.normal.normalized;
                contactPos = wrapHit.point + contactNorm * liftOff;
                return;
            }

            // Mid-air fallback
            contactNorm = surfNormal;
            contactPos = surfPt - surfNormal * ((0.46f - stepLift) * scale);
        }

        private static void UpdateSpiderSurfaceFrameAndFeet(
            Vector3 upperPos, Vector3 surfNormal, Vector3 surfFwd,
            float spPitch, float spRoll, float basePhase, float spAmp,
            float topGap, float scale, LayerMask layers, float dt)
        {
            float clampedDt = Mathf.Clamp(dt, 0.001f, 0.08f);
            Vector3 nFront = surfNormal.sqrMagnitude > 0.001f ? surfNormal.normalized : Vector3.up;
            Vector3 fFront = ProjectTangent(surfFwd, nFront, Vector3.forward);
            Vector3 rFront = Vector3.Cross(nFront, fFront).normalized;

            Quaternion frontSurfFrame = Quaternion.LookRotation(fFront, nFront);
            SpiderUpperBodyRot = Quaternion.Normalize(frontSurfFrame * Quaternion.Euler(spPitch, 0f, spRoll));

            if (!spiderFootSmoothInit)
            {
                SpiderBackNormal = nFront;
                spiderBackForward = fFront;
            }

            Vector3 legPos = upperPos + SpiderUpperBodyRot * new Vector3(0f, -topGap, 0f);
            Vector3 nBack = SpiderBackNormal.sqrMagnitude > 0.001f ? SpiderBackNormal.normalized : nFront;
            Vector3 fBack = ProjectTangent(spiderBackForward, nBack, fFront);
            Vector3 rBack = Vector3.Cross(nBack, fBack).normalized;

            // Metachronal 4-limb stepping wave: FL=0.00, BR=0.25, FR=0.50, BL=0.75
            EvaluateSpiderStep(basePhase + 0.00f, spAmp, 0.22f, 0.18f, 0.18f, 0.08f, out float flFwd, out float flLift, out float flOut);
            EvaluateSpiderStep(basePhase + 0.50f, spAmp, 0.22f, 0.18f, 0.18f, 0.08f, out float frFwd, out float frLift, out float frOut);
            EvaluateSpiderStep(basePhase + 0.75f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float blFwd, out float blLift, out float blOut);
            EvaluateSpiderStep(basePhase + 0.25f, spAmp, 0.22f, 0.18f, 0.19f, 0.09f, out float brFwd, out float brLift, out float brOut);

            RaycastSpiderLimbContact(upperPos, fFront, nFront, -rFront * ((0.44f + flOut) * scale) + fFront * ((0.44f + flFwd) * scale), flLift, scale, layers, true, out Vector3 rawFL, out Vector3 rawNormFL);
            RaycastSpiderLimbContact(upperPos, fFront, nFront,  rFront * ((0.44f + frOut) * scale) + fFront * ((0.44f + frFwd) * scale), frLift, scale, layers, true, out Vector3 rawFR, out Vector3 rawNormFR);
            RaycastSpiderLimbContact(legPos,   fBack,  nBack,  -rBack  * ((0.44f + blOut) * scale) - fBack  * ((0.44f - blFwd) * scale), blLift, scale, layers, false, out Vector3 rawBL, out Vector3 rawNormBL);
            RaycastSpiderLimbContact(legPos,   fBack,  nBack,   rBack  * ((0.44f + brOut) * scale) - fBack  * ((0.44f - brFwd) * scale), brLift, scale, layers, false, out Vector3 rawBR, out Vector3 rawNormBR);

            if (!spiderFootSmoothInit)
            {
                spiderFootSmoothInit = true;
                smoothSpiderFL = rawFL; smoothSpiderFR = rawFR; smoothSpiderBL = rawBL; smoothSpiderBR = rawBR;
                smoothSpiderNormFL = rawNormFL; smoothSpiderNormFR = rawNormFR; smoothSpiderNormBL = rawNormBL; smoothSpiderNormBR = rawNormBR;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-24f * clampedDt);
                smoothSpiderFL = Vector3.Lerp(smoothSpiderFL, rawFL, alpha);
                smoothSpiderFR = Vector3.Lerp(smoothSpiderFR, rawFR, alpha);
                smoothSpiderBL = Vector3.Lerp(smoothSpiderBL, rawBL, alpha);
                smoothSpiderBR = Vector3.Lerp(smoothSpiderBR, rawBR, alpha);
                smoothSpiderNormFL = Vector3.Slerp(smoothSpiderNormFL, rawNormFL, alpha).normalized;
                smoothSpiderNormFR = Vector3.Slerp(smoothSpiderNormFR, rawNormFR, alpha).normalized;
                smoothSpiderNormBL = Vector3.Slerp(smoothSpiderNormBL, rawNormBL, alpha).normalized;
                smoothSpiderNormBR = Vector3.Slerp(smoothSpiderNormBR, rawNormBR, alpha).normalized;
            }

            SpiderWorldFL = smoothSpiderFL;
            SpiderWorldFR = smoothSpiderFR;
            SpiderWorldBL = smoothSpiderBL;
            SpiderWorldBR = smoothSpiderBR;
            SpiderNormFL = smoothSpiderNormFL;
            SpiderNormFR = smoothSpiderNormFR;
            SpiderNormBL = smoothSpiderNormBL;
            SpiderNormBR = smoothSpiderNormBR;

            // Smoothly tilt rear normal toward front + rear contact average so rear legs stay on floor first, then follow onto walls/ceilings
            Vector3 oldBackN = nBack;
            Vector3 rearAvgN = (smoothSpiderNormBL + smoothSpiderNormBR);
            rearAvgN = rearAvgN.sqrMagnitude > 0.001f ? rearAvgN.normalized : nFront;
            Vector3 targetBackN = (nFront * 0.55f + rearAvgN * 0.45f);
            targetBackN = targetBackN.sqrMagnitude > 0.001f ? targetBackN.normalized : nFront;
            Vector3 newBackN = Vector3.Slerp(oldBackN, targetBackN, 1f - Mathf.Exp(-5.0f * clampedDt)).normalized;
            Quaternion backNormalDelta = Quaternion.FromToRotation(oldBackN, newBackN);
            Vector3 rotatedBackFwd = ProjectTangent(backNormalDelta * fBack, newBackN, fFront);
            Vector3 desiredBackFwd = ProjectTangent(fFront, newBackN, rotatedBackFwd);

            float backAlpha = 1f - Mathf.Exp(-6.5f * clampedDt);
            Vector3 laggedBackFwd = Vector3.Slerp(rotatedBackFwd, desiredBackFwd, backAlpha).normalized;
            float signedTurn = Vector3.SignedAngle(desiredBackFwd, laggedBackFwd, newBackN);
            if (Mathf.Abs(signedTurn) > 42f)
            {
                signedTurn = Mathf.Clamp(signedTurn, -42f, 42f);
                laggedBackFwd = (Quaternion.AngleAxis(signedTurn, newBackN) * desiredBackFwd).normalized;
            }
            float normalAngle = Vector3.Angle(nFront, newBackN);
            if (Mathf.Abs(signedTurn) > 4f || normalAngle > 4f)
            {
                float stepRate = Mathf.Clamp(Mathf.Max(Mathf.Abs(signedTurn), normalAngle) / 22f, 0.6f, 2.2f);
                spiderTurnStepPhase = (spiderTurnStepPhase + clampedDt * stepRate) % 1f;
            }

            SpiderBackNormal = newBackN;
            spiderBackForward = laggedBackFwd;
            Quaternion backSurfFrame = Quaternion.LookRotation(laggedBackFwd, newBackN);
            SpiderLowerBodyRot = Quaternion.Normalize(backSurfFrame * Quaternion.Euler(spPitch, 0f, -spRoll * 0.5f) * Quaternion.Euler(0f, 0f, 180f));
            SpiderSurfNormal = nFront;
            HasSpiderSurfaceData = true;
        }

        public static void ToggleSpiderMode(BananaConsole console = null)
        {
            isSpiderMode = !isSpiderMode;
            spiderTimer = 0f;
            hasSpiderLegYaw = false;
            spiderTurnStepPhase = 0f;
            ResetSpiderSurfaceState();
            if (isSpiderMode)
            {
                isSitting = false;
                isLyingDown = false;
                isSliding = false;
                isFlying = false;
                isFlipping = false;
                CurrentFlipPitchDeg = 0f;
                CurrentFlipRollDeg = 0f;
            }
            else
            {
                ResetLocalHeadRigRotation();
            }
            (console ?? ActiveConsole)?.ShowToast(isSpiderMode ? $"Spider Mode ON ({BananaKeybinds.GetDisplayLabel(BindAction.WalkSimSpider)})" : "Spider Mode OFF", 1.8f);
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
        public static Vector3 CurrentVelocity => walkSimEnabled ? (horizVelocity + Vector3.up * verticalVelocity) : Vector3.zero;
        public static bool TryGetWalkSimGroundY(out float groundY) { groundY = lastWalkSimGroundY; return hasWalkSimGroundY; }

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
        private static readonly List<KeyValuePair<Behaviour, bool>> fpDisabledBehaviours = new List<KeyValuePair<Behaviour, bool>>();
        private static int lastFirstPersonToggleFrame = -1;
        public static bool IsFirstPerson => walkSimFirstPerson;

        // Puppet Ride 3rd-person camera tracking state (separate from V 1st-person toggle)
        private static Camera puppetTpCamera;
        private static bool puppetCamSaved;
        private static readonly List<KeyValuePair<Behaviour, bool>> puppetDisabledBehaviours = new List<KeyValuePair<Behaviour, bool>>();
        private static VRRig cachedPuppetTopRig;
        private static int cachedPuppetTopActor;
        private static float nextPuppetRigScanAt = -10f;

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
        private static float jumpLockoutUntil = -10f;
        private static float jumpTakeoffAt = -10f;
        private static float landingSquashTimer;
        private static bool prevVrJumpBtn;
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

        private static void OnCameraPreCull(Camera cam)
        {
            if (walkSimFirstPerson)
                UpdateFirstPersonCameraTransform();
            else if (IsPuppetRideActive)
                UpdatePuppetThirdPersonCamera();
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

        public static void SetWalkSimLegs(bool enable)
        {
            hasPendingSavedLegs = false;
            if (walkSimEnabled == enable) return;
            if (enable)
            {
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
            }
            ResetWalkSimPose();
            ClearLocalEmoteFrame();
            ClearLocalSoloEmoteLegs();
            SetLocalRecorderMutedForPuppet(false);
            puppetRideWasActive = false;
            hasPuppetParkedPose = false;
            SyncNetworkProperty(false);
            RestoreAllRigs();
        }

        private static void InitializeWalkSimState()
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
            jumpLockoutUntil = -10f;
            jumpTakeoffAt = -10f;
            landingSquashTimer = 0f;
            prevVrJumpBtn = false;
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

        private static void ResetWalkSimPose()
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
            rmbDragging = false;
            horizVelocity = Vector3.zero;
            prevHorizVelocity = Vector3.zero;
            hasPrevLookYaw = false;
            verticalVelocity = 0f;
            jumpBufferUntil = -10f;
            lastGroundedAt = -10f;
            jumpLockoutUntil = -10f;
            jumpTakeoffAt = -10f;
            landingSquashTimer = 0f;
            prevVrJumpBtn = false;
            walkWasMoving = false;
            walkWasGrounded = false;
            leftFoot.Placed = false;
            rightFoot.Placed = false;
            hasWalkSimGroundY = false;
            ResetSpiderSurfaceState();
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
                        fpCameraSaved = true;

                        Behaviour[] behaviours = gt.thirdPersonCamera.GetComponentsInChildren<Behaviour>(true);
                        for (int i = 0; i < behaviours.Length; i++)
                        {
                            Behaviour b = behaviours[i];
                            if (b == null) continue;
                            string tName = b.GetType().Name;
                            if (tName.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                tName.IndexOf("GorillaCameraFollow", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                fpDisabledBehaviours.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                                b.enabled = false;
                            }
                        }
                    }

                    tpCam.enabled = true;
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
            }
            catch { }
        }

        private static void RestorePuppetThirdPersonCamera()
        {
            if (!puppetCamSaved) return;
            try
            {
                for (int i = 0; i < puppetDisabledBehaviours.Count; i++)
                {
                    var kv = puppetDisabledBehaviours[i];
                    if (kv.Key != null) kv.Key.enabled = kv.Value;
                }
            }
            catch { }
            puppetDisabledBehaviours.Clear();
            puppetCamSaved = false;
            puppetTpCamera = null;
        }

        private static VRRig ResolvePuppetTopBotRig()
        {
            int actor = ActiveBridge != null ? ActiveBridge.GetBotActorNumberForSlot(0) : 0;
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

        private static void UpdatePuppetThirdPersonCamera()
        {
            if (!IsPuppetRideActive || walkSimFirstPerson)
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

                if (!puppetCamSaved || puppetTpCamera != tpCam)
                {
                    RestorePuppetThirdPersonCamera();
                    puppetTpCamera = tpCam;
                    puppetCamSaved = true;
                    Behaviour[] behaviours = gt.thirdPersonCamera.GetComponentsInChildren<Behaviour>(true);
                    for (int i = 0; i < behaviours.Length; i++)
                    {
                        Behaviour b = behaviours[i];
                        if (b == null) continue;
                        string tName = b.GetType().Name;
                        if (tName.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            tName.IndexOf("GorillaCameraFollow", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            puppetDisabledBehaviours.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                            b.enabled = false;
                        }
                    }
                }
                for (int i = 0; i < puppetDisabledBehaviours.Count; i++)
                {
                    var b = puppetDisabledBehaviours[i].Key;
                    if (b != null && b.enabled) b.enabled = false;
                }

                var player = GTPlayer.Instance;
                float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
                VRRig puppetRig = ResolvePuppetTopBotRig();
                Vector3 anchor = puppetRig != null ? puppetRig.transform.position : GetPuppetPilotPosition();
                Vector3 target = anchor + Vector3.up * (0.28f * scale);
                if (hasWalkSimGroundY)
                    target.y = Mathf.Max(target.y, lastWalkSimGroundY + 0.62f * scale);

                Transform lookParent = GetLookParent();
                Vector3 lookFwd = lookParent != null
                    ? lookParent.forward
                    : GetWalkSimForward(VRRig.LocalRig);
                if (lookFwd.sqrMagnitude < 0.001f) lookFwd = Vector3.forward;
                lookFwd.Normalize();

                float dist = 2.15f * scale;
                Vector3 desiredCam = target - lookFwd * dist + Vector3.up * (0.42f * scale);
                Vector3 toCam = desiredCam - target;
                float toCamDist = toCam.magnitude;
                if (player != null && toCamDist > 0.1f)
                {
                    if (Physics.SphereCast(target, 0.12f * scale, toCam / toCamDist, out RaycastHit hit, toCamDist, player.locomotionEnabledLayers, QueryTriggerInteraction.Ignore))
                    {
                        desiredCam = target + (toCam / toCamDist) * Mathf.Max(0.95f * scale, hit.distance - 0.10f * scale);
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
                for (int i = 0; i < fpDisabledBehaviours.Count; i++)
                {
                    var b = fpDisabledBehaviours[i].Key;
                    if (b != null && b.enabled) b.enabled = false;
                }

                var gt = GorillaTagger.Instance;
                var player = GTPlayer.Instance;
                float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
                Transform lookParent = GetLookParent();
                Quaternion headRot = lookParent != null
                    ? lookParent.rotation
                    : ((gt != null && gt.headCollider != null) ? gt.headCollider.transform.rotation : fpCamera.transform.rotation);

                Vector3 headPos = fpCamera.transform.position;
                bool hasPos = false;
                if (IsPuppetRideActive)
                {
                    VRRig puppetRig = ResolvePuppetTopBotRig();
                    if (puppetRig != null)
                    {
                        Vector3 lookFwd = lookParent != null ? lookParent.forward : (headRot * Vector3.forward);
                        headPos = puppetRig.transform.position + Vector3.up * (0.24f * scale) + lookFwd.normalized * (0.14f * scale);
                        hasPos = true;
                    }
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
            if (!walkSimEnabled) return;
            if (!suppressInput)
            {
                try
                {
                    bool vPressed = BananaKeybinds.IsDown(BindAction.WalkSimFirstPerson);
                    if (vPressed && lastFirstPersonToggleFrame != Time.frameCount)
                    {
                        lastFirstPersonToggleFrame = Time.frameCount;
                        SetFirstPersonView(!walkSimFirstPerson);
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

        public static void Tick(bool suppressKeyboard, bool hasBotLegs = false, int legBotActorNr = 0, bool unlockMouse = false)
        {
            if (hasPendingSavedLegs && VRRig.LocalRig != null && GTPlayer.Instance != null)
            {
                bool wantStandalone = pendingSavedLegsNotArms;
                bool wantWalkSim = pendingSavedWalkSim;
                bool wantBotLegs = pendingSavedBotLegsWalkSim;
                hasPendingSavedLegs = false;
                if (wantStandalone)
                    SetLegsNotArms(true);
                if (wantBotLegs)
                    SetBotLegsWalkSim(true);
                else if (wantWalkSim)
                    SetNetworkedWalkSimLegs(true);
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

            if (IsPuppetRideActive)
            {
                if (!puppetRideWasActive)
                {
                    puppetRideWasActive = true;
                    if (!hasPuppetParkedPose)
                        CapturePuppetParkedGroundPose();
                }
                SetLocalRecorderMutedForPuppet(true);
                if (!walkSimFirstPerson)
                    UpdatePuppetThirdPersonCamera();
            }
            else if (puppetRideWasActive)
            {
                puppetRideWasActive = false;
                SetLocalRecorderMutedForPuppet(false);
                RestorePuppetThirdPersonCamera();
                ReturnPlayerToParkedPose();
            }

            if (!HasLocalEmoteRigRot && !BananaEmoteWheel.IsLocalSoloEmoteActive && !localHeadDirtyByEmote)
                CaptureDefaultLocalHeadRot();

            // Global Spider Mode hotkey (default I, rebindable in Keybinds) — works in ANY leg or walk-leg mode!
            bool spiderContext = walkSimEnabled || BotLegsModeRequested || IsAnyLegsActive
                || (ActiveBridge != null && (ActiveBridge.Mode == 120 || ActiveBridge.Mode == 124
                    || ActiveBridge.Mode == 78 || ActiveBridge.Mode == 79
                    || ActiveBridge.Mode == 92 || ActiveBridge.Mode == 93));
            if (spiderContext && !suppressKeyboard && !unlockMouse && Keyboard.current != null)
            {
                if (BananaKeybinds.IsDown(BindAction.WalkSimSpider))
                    ToggleSpiderMode();
            }
            else if (!spiderContext && isSpiderMode)
            {
                isSpiderMode = false;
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
                if (walkSimEnabled && !suppressKeyboard && Keyboard.current != null)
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
                TickWalkSim(suppressKeyboard, unlockMouse, now);
            }
            else if (isSpiderMode)
            {
                float sDt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                spiderTimer += sDt;
                float sPitch = Mathf.Lerp(0f, 76f, Mathf.Clamp01(spiderTimer / 0.16f));
                float yawDelta = 0f;
                VRRig lr = VRRig.LocalRig;
                Vector3 lf = Vector3.forward;
                if (lr != null)
                {
                    lf = GetWalkSimForward(lr);
                    UpdateSpiderLegYawLag(Mathf.Atan2(lf.x, lf.z) * Mathf.Rad2Deg, sDt, out yawDelta);
                }
                CurrentBodyPitchDeg = sPitch;
                CurrentBodyRollDeg = spiderTimer >= 0.16f
                    ? (Mathf.Sin(CurrentWalkPhase * Mathf.PI * 2f) * 5.5f + Mathf.Clamp(yawDelta * 0.14f, -6f, 6f))
                    : 0f;
                CurrentWalkPhase = (CurrentWalkPhase + sDt * 1.9f) % 1f;
                CurrentWalkCycleSpeed = 1.9f;
                CurrentHorizSpeedNorm = spiderTimer >= 0.16f ? 0.85f : 0.35f;
                CurrentAnimState = WalkSimAnimState.Spider;

                if (SpiderWallClimbEnabled && lr != null)
                {
                    var pl = GTPlayer.Instance;
                    float sc = pl != null ? Mathf.Max(0.25f, pl.scale) : 1f;
                    LayerMask lm = pl != null ? pl.locomotionEnabledLayers : (LayerMask)(~0);
                    float gap = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * sc;
                    UpdateSpiderSurfaceFrameAndFeet(lr.transform.position, Vector3.up, lf, sPitch, CurrentBodyRollDeg,
                        CurrentWalkPhase + spiderTurnStepPhase, 0.85f, gap, sc, lm, sDt);
                }
                else
                {
                    ResetSpiderSurfaceState();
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

        internal static void LateTick()
        {
            if (BananaEmoteWheel.IsLocalSoloEmoteActive)
            {
                if (walkSimEnabled)
                    FreezeWalkSimBodyForSoloEmote(false);
                return;
            }
            if (IsStreamedLocalEmoteActive)
            {
                TickLocalPlayerEmote();
            }
        }

        private static void TickWalkSim(bool suppressKeyboard, bool unlockMouse, float now)
        {
            var player = GTPlayer.Instance;
            if (player == null) return;
            Rigidbody rb = player.playerRigidBody;
            if (rb == null) return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            float scale = Mathf.Max(0.25f, player.scale);
            float speedMult = SpeedMultipliers[Mathf.Clamp(SpeedPresetIndex, 0, SpeedMultipliers.Length - 1)];
            LayerMask layers = player.locomotionEnabledLayers;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool allowInput = !suppressKeyboard && kb != null;

            // Camera look (locked FPS mouse, RMB drag fallback, or Arrow keys)
            Transform lookParent = GetLookParent();
            if (lookParent != null && !suppressKeyboard)
                UpdateLook(lookParent, kb, mouse, dt, !unlockMouse);
            if (walkSimFirstPerson)
                UpdateFirstPersonCameraTransform();

            // Compute horizontal forward/right from look parent or head
            Transform refTf = lookParent != null
                ? lookParent
                : (player.headCollider != null ? player.headCollider.transform : rb.transform);
            Vector3 fwd = Vector3.ProjectOnPlane(refTf.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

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
                try
                {
                    var poller = ControllerInputPoller.instance;
                    bool vrBtn = poller != null && poller.rightControllerPrimaryButton;
                    if (vrBtn && !prevVrJumpBtn) jumpPressed = true;
                    prevVrJumpBtn = vrBtn;
                }
                catch { prevVrJumpBtn = false; }
            }
            if (jumpPressed)
                jumpBufferUntil = now + 0.14f;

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
                    CaptureDefaultLocalHeadRot();
                }
                if (BananaKeybinds.IsDown(BindAction.WalkSimShakeNo))
                {
                    CurrentHeadGesture = WalkSimHeadGesture.ShakeNo;
                    headGestureTimer = 0f;
                    CaptureDefaultLocalHeadRot();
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
                    ResetLocalHeadRigRotation();
                }
            }

            Vector3 inputDir = Vector3.zero;
            if (keyW) inputDir += fwd;
            if (keyS) inputDir -= fwd;
            if (keyD) inputDir += right;
            if (keyA) inputDir -= right;
            bool hasMoveInput = inputDir.sqrMagnitude > 0.001f;
            if (!hasMoveInput && !suppressKeyboard)
            {
                try
                {
                    if (XRSettings.isDeviceActive)
                    {
                        Vector2 vrStick = Vector2.zero;
                        try
                        {
                            vrStick = SteamVR_Actions.gorillaTag_LeftJoystick2DAxis.GetAxis(SteamVR_Input_Sources.LeftHand);
                        }
                        catch { }
                        if (vrStick.sqrMagnitude < 0.01f && ControllerInputPoller.instance != null)
                        {
                            ControllerInputPoller.instance.leftControllerDevice.TryGetFeatureValue(
                                UnityEngine.XR.CommonUsages.primary2DAxis, out vrStick);
                        }
                        if (vrStick.sqrMagnitude >= 0.04f)
                        {
                            inputDir = fwd * vrStick.y + right * vrStick.x;
                            hasMoveInput = inputDir.sqrMagnitude > 0.001f;
                        }
                    }
                }
                catch { }
            }
            if (hasMoveInput) inputDir.Normalize();
            if ((hasMoveInput || jumpPressed || keyE || keyQ || (keyShift && keyCtrl)) &&
                (IsPuppetRideActive || usingBotLegs) &&
                ActiveBridge != null && ActiveBridge.ActiveEmote >= 0)
            {
                try { ActiveBridge.StopEmote(); } catch { }
            }

            // Probe ground underneath player body
            Vector3 bodyPos = player.bodyCollider != null ? player.bodyCollider.transform.position : rb.transform.position;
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

            float standHeight = (usingBotLegs ? (1.18f + (LegTorsoGap - 0.34f) - LegKneeBend * 0.6f) : 0.74f) * scale;
            float crouchHeight = (usingBotLegs ? (0.86f + (LegTorsoGap - 0.34f)) : 0.42f) * scale;
            float slideHeight = (usingBotLegs ? (0.38f + (LegTorsoGap - 0.34f) * 0.58f) : 0.32f) * scale;
            float sitHeight = (usingBotLegs ? (0.44f + (LegTorsoGap - 0.34f)) : 0.36f) * scale;
            float lieHeight = (usingBotLegs ? 0.13f : 0.18f) * scale;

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
            if (!isSliding && isGrounded && !isFlying && keyShift && keyCtrl && now >= slideCooldownUntil && (hasMoveInput || curHorizSpeed >= 2.2f * speedMult))
            {
                isSliding = true;
                slideTimer = 1.15f;
                slideLeftLead = !slideLeftLead;
                slideDir = hasMoveInput ? inputDir : (curHorizSpeed > 0.1f ? horizVelocity.normalized : fwd);
                float launch = Mathf.Max(curHorizSpeed, 12.2f * speedMult * scale);
                horizVelocity = slideDir * launch;
                if (FootstepSfxEnabled) PlayLocalFootTap(slideLeftLead, 0.25f);
            }

            // Buffered Jump with Coyote Time + Slide-Jump boost
            bool canCoyoteJump = (now - lastGroundedAt) <= 0.15f;
            if (now <= jumpBufferUntil && now >= nextJumpAt && (isGrounded || canCoyoteJump || isFlying || isSliding))
            {
                jumpBufferUntil = -10f;
                nextJumpAt = now + 0.28f;
                jumpLockoutUntil = now + 0.14f;
                jumpTakeoffAt = now;
                landingSquashTimer = 0f;
                verticalVelocity = (keyCtrl && !isSliding ? 8.3f : 7.8f) * scale;
                isGrounded = false;
                isFlying = false;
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
            if (!isFlipping && !isGrounded && !isFlying && (xFlipPressed || airDoubleSpace))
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
            bool crouching = keyCtrl && !isSpiderMode && !isSliding && !isFlying && !isSitting && !isLyingDown;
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
                targetBodyRollDeg = usingBotLegs ? 0f : (slideLeftLead ? -10f : 10f);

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
            else if (isSpiderMode)
            {
                float spPitch = Mathf.Lerp(0f, 76f, Mathf.Clamp01(spiderTimer / 0.16f));
                float curYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                UpdateSpiderLegYawLag(curYaw, dt, out float spYawDelta);
                if (hasMoveInput)
                {
                    float spSpd = (keyShift ? 11.2f : 7.4f) * speedMult * scale;
                    Vector3 desired = inputDir * spSpd;
                    float accel = isGrounded ? 18f : 9f;
                    horizVelocity = Vector3.Lerp(horizVelocity, desired, 1f - Mathf.Exp(-accel * dt));
                }
                else
                {
                    horizVelocity = Vector3.Lerp(horizVelocity, Vector3.zero, 1f - Mathf.Exp(-14f * dt));
                }
                float spMoveAmp = Mathf.Clamp01(Mathf.Max(hasMoveInput || horizVelocity.magnitude > 0.2f * scale ? 1f : 0f, Mathf.Abs(spYawDelta) / 24f));
                targetBodyPitchDeg = spPitch;
                targetBodyRollDeg = spiderTimer >= 0.16f
                    ? (Mathf.Sin(walkPhase * Mathf.PI * 2f) * 5.5f * spMoveAmp + Mathf.Clamp(spYawDelta * 0.14f, -6f, 6f))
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
                    targetBodyPitchDeg = usingBotLegs ? 8f : 11f;
                    targetBodyRollDeg = 0f;
                }
                else if (crouching)
                {
                    targetBodyPitchDeg = usingBotLegs ? 6f : 9f;
                    targetBodyRollDeg = usingBotLegs ? 0f : Mathf.Sin(walkPhase * Mathf.PI * 2f) * 3.5f;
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
                    targetBodyPitchDeg = usingBotLegs ? 6f : 9f;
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

            bool useSpiderWallClimb = isSpiderMode && SpiderWallClimbEnabled && !isFlying;
            if (!useSpiderWallClimb && HasSpiderSurfaceData)
                ResetSpiderSurfaceState();

            if (useSpiderWallClimb)
            {
                float spPitch = Mathf.Lerp(0f, 76f, Mathf.Clamp01(spiderTimer / 0.16f));
                float spHeight = Mathf.Lerp(standHeight, 0.54f * scale, Mathf.Clamp01(spiderTimer / 0.18f));
                Vector3 curPosW = rb.transform.position;
                Vector3 bodyOff = bodyPos - curPosW;

                // Jump detaches cleanly from walls, slopes, and ceilings
                if (now <= jumpBufferUntil && now >= nextJumpAt && (isGrounded || (now - lastGroundedAt) <= 0.15f))
                {
                    jumpBufferUntil = -10f;
                    nextJumpAt = now + 0.28f;
                    spiderDetachUntil = now + 0.30f;
                    isGrounded = false;
                    spiderSurfVelocity += SpiderSurfNormal * (6.2f * scale) + Vector3.up * (2.8f * scale);
                    verticalVelocity = spiderSurfVelocity.y;
                    if (FootstepSfxEnabled) PlayLocalFootTap(true, 0.24f);
                }

                float moveZ = Vector3.Dot(inputDir, fwd);
                float moveX = Vector3.Dot(inputDir, right);
                Vector3 curNorm = SpiderSurfNormal.sqrMagnitude > 0.001f ? SpiderSurfNormal.normalized : Vector3.up;

                // Project look direction onto current crawl surface; if staring straight at a wall, climb UP it when pressing W
                Vector3 surfFwdIn = Vector3.ProjectOnPlane(refTf.forward, curNorm);
                if (surfFwdIn.sqrMagnitude < 0.09f)
                    surfFwdIn = Vector3.ProjectOnPlane(Vector3.up, curNorm);
                surfFwdIn = ProjectTangent(surfFwdIn, curNorm, spiderSurfForward);
                Vector3 surfRightIn = Vector3.Cross(curNorm, surfFwdIn).normalized;

                Vector3 desiredCrawlDir = surfFwdIn * moveZ + surfRightIn * moveX;
                bool hasCrawlInput = desiredCrawlDir.sqrMagnitude > 0.002f;
                if (hasCrawlInput) desiredCrawlDir.Normalize();

                if (now >= spiderDetachUntil)
                {
                    Vector3 probeDir = hasCrawlInput ? desiredCrawlDir : ProjectTangent(spiderSurfForward, curNorm, surfFwdIn);
                    bool wallMatched = false;

                    // 1) Forward wall / steep slope / ceiling transition probe
                    if (hasCrawlInput)
                    {
                        bool fHit = Physics.SphereCast(bodyPos, 0.18f * scale, probeDir, out RaycastHit fwdHit, 0.95f * scale, layers, QueryTriggerInteraction.Ignore);
                        if (!fHit)
                            fHit = Physics.Raycast(bodyPos, probeDir, out fwdHit, 0.95f * scale, layers, QueryTriggerInteraction.Ignore);
                        if (fHit && fwdHit.distance <= 0.68f * scale)
                        {
                            Vector3 newN = Vector3.Slerp(curNorm, fwdHit.normal.normalized, 1f - Mathf.Exp(-11f * dt)).normalized;
                            Quaternion rotN = Quaternion.FromToRotation(curNorm, newN);
                            spiderSurfForward = ProjectTangent(rotN * spiderSurfForward, newN, rotN * surfFwdIn);
                            spiderSurfVelocity = rotN * spiderSurfVelocity;
                            curNorm = newN;
                            wallMatched = true;
                        }
                    }

                    // 2) Under-surface cling probe (works for floors, ramps, walls, and upside-down ceilings)
                    bool uHit = Physics.Raycast(bodyPos + curNorm * (0.35f * scale), -curNorm, out RaycastHit underHit, 1.60f * scale, layers, QueryTriggerInteraction.Ignore);
                    if (!uHit)
                        uHit = Physics.SphereCast(bodyPos + curNorm * (0.35f * scale), 0.16f * scale, -curNorm, out underHit, 1.50f * scale, layers, QueryTriggerInteraction.Ignore);

                    // 3) Convex edge-wrap probe when stepping over a ledge or corner
                    if (!uHit && hasCrawlInput)
                    {
                        Vector3 wrapOrigin = bodyPos + desiredCrawlDir * (0.38f * scale) - curNorm * (0.55f * scale);
                        uHit = Physics.Raycast(wrapOrigin, -desiredCrawlDir, out underHit, 1.15f * scale, layers, QueryTriggerInteraction.Ignore);
                    }

                    if (uHit || wallMatched)
                    {
                        isGrounded = true;
                        lastGroundedAt = now;
                        verticalVelocity = 0f;
                        if (uHit)
                        {
                            Vector3 newN = Vector3.Slerp(curNorm, underHit.normal.normalized, 1f - Mathf.Exp(-10f * dt)).normalized;
                            Quaternion rotN = Quaternion.FromToRotation(curNorm, newN);
                            spiderSurfForward = ProjectTangent(rotN * spiderSurfForward, newN, rotN * surfFwdIn);
                            spiderSurfVelocity = rotN * spiderSurfVelocity;
                            curNorm = newN;
                        }

                        surfFwdIn = ProjectTangent(refTf.forward.sqrMagnitude > 0.01f && Vector3.ProjectOnPlane(refTf.forward, curNorm).sqrMagnitude >= 0.09f ? refTf.forward : Vector3.up, curNorm, spiderSurfForward);
                        surfRightIn = Vector3.Cross(curNorm, surfFwdIn).normalized;
                        desiredCrawlDir = surfFwdIn * moveZ + surfRightIn * moveX;
                        if (desiredCrawlDir.sqrMagnitude > 0.002f)
                        {
                            desiredCrawlDir.Normalize();
                            float spSpd = (keyShift ? 10.6f : 7.0f) * speedMult * scale;
                            Vector3 targetVel = desiredCrawlDir * spSpd;
                            spiderSurfVelocity = Vector3.Lerp(spiderSurfVelocity, targetVel, 1f - Mathf.Exp(-16f * dt));
                            spiderSurfForward = Vector3.Slerp(ProjectTangent(spiderSurfForward, curNorm, surfFwdIn), desiredCrawlDir, 1f - Mathf.Exp(-9f * dt)).normalized;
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
                        if (uHit)
                        {
                            Vector3 snapBodyPos = underHit.point + curNorm * spHeight + moveDelta;
                            targetBodyPos = Vector3.Lerp(targetBodyPos, snapBodyPos, 1f - Mathf.Exp(-18f * dt));
                        }
                        rb.transform.position = targetBodyPos - bodyOff;
                        bodyPos = targetBodyPos;
                    }
                    else
                    {
                        // Mid-air fallback: gravity pulls down while smoothly uprighting
                        isGrounded = false;
                        spiderSurfVelocity.y = Mathf.Max(-26f * scale, spiderSurfVelocity.y - 18.5f * scale * dt);
                        verticalVelocity = spiderSurfVelocity.y;
                        curNorm = Vector3.Slerp(curNorm, Vector3.up, 1f - Mathf.Exp(-5f * dt)).normalized;
                        spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, fwd);
                        Vector3 nextAirBody = bodyPos + spiderSurfVelocity * dt;
                        rb.transform.position = nextAirBody - bodyOff;
                        bodyPos = nextAirBody;
                    }
                }
                else
                {
                    // Detached jump arc
                    isGrounded = false;
                    spiderSurfVelocity.y = Mathf.Max(-26f * scale, spiderSurfVelocity.y - 18.5f * scale * dt);
                    verticalVelocity = spiderSurfVelocity.y;
                    curNorm = Vector3.Slerp(curNorm, Vector3.up, 1f - Mathf.Exp(-6f * dt)).normalized;
                    spiderSurfForward = ProjectTangent(spiderSurfForward, curNorm, fwd);
                    Vector3 nextAirBody = bodyPos + spiderSurfVelocity * dt;
                    rb.transform.position = nextAirBody - bodyOff;
                    bodyPos = nextAirBody;
                }

                float crawlSpd = spiderSurfVelocity.magnitude;
                bool spMoving = hasCrawlInput || crawlSpd > 0.20f * scale;
                float spRatio = Mathf.Clamp(crawlSpd / Mathf.Max(0.2f, 4.8f * speedMult * scale), 0f, 2.2f);
                float spCycleSpd = spMoving && isGrounded ? Mathf.Clamp(1.6f + spRatio * 1.9f, 1.6f, 3.6f) : 0f;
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
                currentHeightOffset = spHeight;

                float backAng = Vector3.Angle(spiderSurfForward, spiderBackForward);
                float spAmp = Mathf.Clamp01(Mathf.Max(spMoving ? Mathf.Clamp(CurrentHorizSpeedNorm * 1.15f, 0.35f, 1.25f) : 0f, backAng / 24f));
                CurrentBodyPitchDeg = Mathf.Lerp(CurrentBodyPitchDeg, spPitch, 1f - Mathf.Exp(-12f * dt));
                CurrentBodyRollDeg = Mathf.Lerp(CurrentBodyRollDeg, Mathf.Sin(walkPhase * Mathf.PI * 2f) * 5.0f * spAmp, 1f - Mathf.Exp(-12f * dt));
                CurrentAnimState = WalkSimAnimState.Spider;

                rb.linearVelocity = Vector3.zero;
                Vector3 rigPosNow = VRRig.LocalRig != null ? VRRig.LocalRig.transform.position : bodyPos;
                float topGapNow = Mathf.Clamp(LegTorsoGap, 0.24f, 0.52f) * scale;
                UpdateSpiderSurfaceFrameAndFeet(rigPosNow, curNorm, spiderSurfForward, CurrentBodyPitchDeg, CurrentBodyRollDeg,
                    walkPhase + spiderTurnStepPhase, spAmp, topGapNow, scale, layers, dt);

                if (usingBotLegs)
                    AnimateUpperArmsForBotLegs(refTf, spiderSurfForward, Vector3.Cross(curNorm, spiderSurfForward).normalized, scale, spMoving, keyShift, false, dt, now);
                else
                    AnimateFeet(refTf, spiderSurfForward, Vector3.Cross(curNorm, spiderSurfForward).normalized, layers, scale, hasCrawlInput, keyShift, false, dt, now);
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

            bool moving = hasMoveInput || horizSpeed > 0.20f * scale;
            bool sprinting = keyShift && hasMoveInput && !crouching && !isSliding && !isFlying;
            idleBreathPhase = (idleBreathPhase + dt * 1.4f) % (Mathf.PI * 2f);
            float activeCycleSpeed = 0f;
            if (isGrounded && !isSliding && moving && horizSpeed > 0.08f * scale)
            {
                float strideRef = (sprinting ? 1.24f : (crouching ? 0.52f : 0.78f)) * scale;
                float speedRatio = Mathf.Clamp(horizSpeed / Mathf.Max(0.2f, 4.8f * speedMult * scale), 0f, 2.2f);
                activeCycleSpeed = isSpiderMode
                    ? Mathf.Clamp(1.6f + speedRatio * 1.9f, 1.6f, 3.6f)
                    : (usingBotLegs
                        ? Mathf.Clamp(0.65f + speedRatio * 1.05f, 0.65f, 2.55f)
                        : Mathf.Clamp(horizSpeed / Mathf.Max(0.4f, strideRef * 1.45f), 0.65f, 3.8f));
                // Always keep walkPhase advancing forward [0, 1) so stance/swing lift timing stays upright;
                // actual backup reversal & lateral strafing apply via CurrentMoveDirX/Z in the stride evaluator!
                walkPhase = (walkPhase + activeCycleSpeed * dt) % 1f;
            }
            CurrentWalkCycleSpeed = activeCycleSpeed;
            CurrentWalkPhase = walkPhase;
            CurrentHorizSpeedNorm = Mathf.Clamp(horizSpeed / Mathf.Max(0.1f, 8.8f * speedMult * scale), 0f, 1.5f);

            // Zero physics velocity so Gorilla Tag gravity/forces never fight us
            rb.linearVelocity = Vector3.zero;

            // Wall-aware horizontal move (SphereCast)
            Vector3 curPos = rb.transform.position;
            Vector3 horizDelta = horizVelocity * dt;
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

            float spiderHeight = Mathf.Lerp(standHeight, 0.54f * scale, Mathf.Clamp01(spiderTimer / 0.18f));
            float targetHeight = (isSpiderMode ? spiderHeight : (isLyingDown ? lieHeight : (isSitting ? sitHeight : (isSliding ? slideHeight : (crouching ? crouchHeight : standHeight))))) - squashDip + bobY;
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

            rb.transform.position = nextPos;

            // Update public animation state for both Mode 120 bot legs and solo leg mode
            if (isFlipping)
                CurrentAnimState = WalkSimAnimState.Flip;
            else if (isLyingDown)
                CurrentAnimState = WalkSimAnimState.LieDown;
            else if (isSpiderMode)
                CurrentAnimState = WalkSimAnimState.Spider;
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
                            float lift = Mathf.Abs(pump) * 0.08f + Mathf.Abs(Mathf.Sin(phaseRad)) * 0.03f * sLat;
                            desired = origin
                                + (right * (sideSign * (0.23f + 0.07f * sLat)) + fwd * (0.05f + pump * 0.30f) + Vector3.down * (0.68f - lift)) * scale;
                            fingerDir = (Vector3.down * 0.78f + fwd * (0.22f + pump * 0.55f)).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    case WalkSimAnimState.Walk:
                        {
                            float wLat = Mathf.Clamp01((Mathf.Abs(CurrentMoveDirX) - 0.15f) / 0.70f);
                            float swing = Mathf.Cos(phaseRad) * oppSign * Mathf.Clamp(CurrentHorizSpeedNorm * 1.25f, 0.10f, 1.30f) * dirRev * (1f - wLat * 0.75f);
                            float lift = Mathf.Abs(swing) * 0.06f + Mathf.Abs(Mathf.Sin(phaseRad)) * 0.025f * wLat;
                            desired = origin
                                + (right * (sideSign * (0.22f + 0.07f * wLat)) + fwd * (0.04f + swing * 0.24f) + Vector3.down * (0.72f - lift)) * scale;
                            fingerDir = (Vector3.down * 0.80f + fwd * (0.20f + swing * 0.45f)).normalized;
                            palmDir = inwardPalm;
                            break;
                        }
                    default: // Idle
                        {
                            desired = origin
                                + (right * (sideSign * 0.22f) + fwd * 0.04f + Vector3.down * 0.74f) * scale;
                            fingerDir = (Vector3.down * 0.90f + fwd * 0.10f).normalized;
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

                if (!limb.Left && usingBotLegs && !isTwoHandGesture && CurrentAnimState != WalkSimAnimState.Spider)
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
                                legBotRPos = Vector3.ClampMagnitude(invLegRotS * (SpiderWorldBL - legPos) / rigSc, 0.84f);
                                legBotLPos = Vector3.ClampMagnitude(invLegRotS * (SpiderWorldBR - legPos) / rigSc, 0.84f);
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
                            legBotRPos = Vector3.ClampMagnitude(invLegRot * (worldBL - legPos) / rigSc, 0.84f);
                            legBotLPos = Vector3.ClampMagnitude(invLegRot * (worldBR - legPos) / rigSc, 0.84f);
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
            if (rig == null || !hasPuppetParkedPose) return false;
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
                    Vector3 pilotPos = GetPuppetPilotPosition();
                    Vector3 lookDir = pilotPos - (puppetParkedPos + Vector3.up * 0.25f);
                    if (lookDir.sqrMagnitude > 0.04f)
                    {
                        Quaternion targetHeadRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                        rig.head.rigTarget.rotation = Quaternion.Slerp(rig.head.rigTarget.rotation, targetHeadRot, 0.25f);
                    }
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
            if (!BananaLegsWalkSim.IsAnyLegsActive || BananaLegsWalkSim.BotLegsModeRequested || InProcessPhotonBot.IsJoined) return;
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
            if (BananaLegsWalkSim.IsPuppetRideActive && BananaLegsWalkSim.TryApplyParkedGroundPose(__instance))
            {
                if (!InProcessPhotonBot.IsActive)
                {
                    try { BananaLegsWalkSim.ActiveBridge?.PushLegStatePostTick(); } catch { }
                }
                return;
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
