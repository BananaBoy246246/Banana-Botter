using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace YellowBotMenu
{
    /// <summary>
    /// Optional Quest 3 / 3S Full-Body Tracking (FBT) bridge for the leg rig.
    /// Automatically supports:
    ///   1) Native Quest Link / Air Link via OVRPlugin 84-joint FullBody (IOBT + Generative Legs)
    ///   2) Virtual Desktop / SteamVR / ALVR / SlimeVR via OpenVR GenericTrackers
    ///   3) Local OSC UDP (:9000) /tracking/trackers/{id}/{position|rotation}
    /// Uses cached reflection so zero new compile-time assembly references are required.
    /// </summary>
    public static class QuestFullBodyTracker
    {
        public static bool Enabled { get; set; }
        public static int SourceMode { get; set; } // 0=Auto, 1=OVR, 2=OpenVR, 3=OSC
        public static bool FloorAntiClip { get; set; } = true;
        public static bool VrChatMoveEnabled { get; set; } = true;
        public static float HipHeightOffset { get; set; } = 0f;

        public static readonly string[] SourceLabels =
        {
            "Auto (OVR / SteamVR / OSC)",
            "Quest Link (OVR FullBody)",
            "Virtual Desktop / SteamVR",
            "OSC UDP (:9000)"
        };

        public static bool IsTrackingActive { get; private set; }
        public static string ActiveSourceName { get; private set; } = "Off";
        public static string StatusSummary { get; private set; } = "Off";

        public static bool HasSavedCalibration { get; private set; }
        public static bool IsTPoseCalibrating { get; private set; }
        public static float SavedUserHeight { get; private set; } = 1.65f;
        public static float SavedArmSpan { get; private set; } = 1.65f;
        public static int SavedTrackerCount { get; private set; }
        public static string SavedSourceName { get; private set; } = "";
        public static string SavedCalibrationSummary { get; private set; } = "Not calibrated (auto-aligned)";
        public static string TPoseStatusText { get; private set; } = "T-pose (controllers straight out) & hold both triggers to save";

        public static Vector3 WorldHipPos { get; private set; }
        public static Quaternion WorldHipRot { get; private set; } = Quaternion.identity;
        public static Vector3 WorldLeftFootPos { get; private set; }
        public static Vector3 WorldLeftFootFwd { get; private set; } = Vector3.forward;
        public static Vector3 WorldLeftFootUp { get; private set; } = Vector3.up;
        public static Vector3 WorldRightFootPos { get; private set; }
        public static Vector3 WorldRightFootFwd { get; private set; } = Vector3.forward;
        public static Vector3 WorldRightFootUp { get; private set; } = Vector3.up;
        public static bool HasKnees { get; private set; }
        public static Vector3 WorldLeftKneePos { get; private set; }
        public static Vector3 WorldRightKneePos { get; private set; }

        public static bool HasChest { get; private set; }
        public static Quaternion WorldChestRot { get; private set; } = Quaternion.identity;
        public static bool HasElbows { get; private set; }
        public static Vector3 WorldLeftElbowPos { get; private set; }
        public static Vector3 WorldRightElbowPos { get; private set; }

        public static bool HasShKneePoles { get; private set; }
        public static Vector3 ShKneePoleBotL { get; private set; } // exact shL-local pole for bot.leftHand (world RIGHT leg)
        public static Vector3 ShKneePoleBotR { get; private set; } // exact shR-local pole for bot.rightHand (world LEFT leg)

        private static bool weEnabledLocalUpdatedIk;

        // VRChat-style joystick locomotion state (left stick walk/strafe, right stick smooth turn)
        private sealed class FbtSnapTurnOverride : ISnapTurnOverride
        {
            public bool TurnOverrideActive() => IsVrChatTurnOverrideActive;
        }
        private static readonly FbtSnapTurnOverride snapTurnOverride = new FbtSnapTurnOverride();
        private static bool snapTurnReflectTried;
        private static PropertyInfo snapTurnCachedRefProp;
        private static MethodInfo snapTurnSetOverrideMethod;
        private static MethodInfo snapTurnUnsetOverrideMethod;
        private static bool vrChatTurnOverrideRegistered;
        private static Vector3 vrChatHorizVel;
        private static float vrChatVertVel;
        private static float vrChatLastGroundY;
        private static bool vrChatHasGroundY;
        public static bool IsVrChatLocomotionActive => IsVrChatTurnOverrideActive;
        public static Vector3 VrChatHorizVelocity => vrChatHorizVel;
        public static bool TryGetVrChatGroundY(out float groundY) { groundY = vrChatLastGroundY; return vrChatHasGroundY; }
        private static bool steamVrStickUnavailable;
        private static bool IsVrChatTurnOverrideActive =>
            (Enabled || (BananaLegsWalkSim.IsPuppetRideActive && XRSettings.isDeviceActive)) &&
            VrChatMoveEnabled &&
            !BananaLegsWalkSim.WalkSimLegsEnabled &&
            !BananaLegsWalkSim.IsPuppetWalkSimActive &&
            !BananaEmoteWheel.IsLocalSoloEmoteActive &&
            !BananaLegsWalkSim.IsLocalEmotePlaying;

        // Calibration offsets (applied in raw tracking space relative to neutral HMD yaw)
        private static Quaternion calChestRotOffset = Quaternion.identity;
        private static Quaternion calHipRotOffset = Quaternion.identity;
        private static Quaternion calLFootRotOffset = Quaternion.identity;
        private static Quaternion calRFootRotOffset = Quaternion.identity;
        private static float calRawFloorY = 0.08f;
        private static float dynamicRawFloorY = float.NaN;
        private static float calRawHipAboveFloor = 0.85f;
        private static float calRawHeadToHipY = 0.72f;
        private static bool pendingCalibrate;
        private static bool autoCalibrated;

        // Saved tracker ID bindings (persisted in MenuConfig across launches)
        private static string savedHipId = "";
        private static string savedLFootId = "";
        private static string savedRFootId = "";
        private static string savedLKneeId = "";
        private static string savedRKneeId = "";
        private static string savedChestId = "";
        private static string savedLElbowId = "";
        private static string savedRElbowId = "";

        // T-Pose scan state (interactive: hold BOTH triggers while in T-pose with controllers pointing straight out)
        private const float TPoseGraceSec = 0.45f;
        private const float TPoseScanSec = 0.60f;
        private const float TPoseIdleTimeoutSec = 60.0f;
        private static int tposePhase; // 0=idle, 1=armed waiting for T-pose + triggers, 2=scanning
        private static float tposeArmedAt = -100f;
        private static float tposeScanStartAt = -100f;
        private static float tposeNextHintAt = -100f;
        private static BananaConsole tposeConsole;
        private static Action tposeOnSaved;
        private static int tposeFrameSamples;
        private static Vector3 tposeHeadPosSum;
        private static Vector3 tposeHeadFwdSum;
        private static Vector3 tposeHeadUpSum;
        private static float tposeArmSpanSum;
        private static int tposeArmSpanCount;
        private static readonly Dictionary<string, TrackerAccum> tposeAccum = new Dictionary<string, TrackerAccum>(StringComparer.OrdinalIgnoreCase);

        // Latest raw tracker snapshot (from OpenVR / UnityXR / OSC / OVR)
        private static readonly List<NamedTracker> lastScannedTrackers = new List<NamedTracker>(12);
        private static Vector3 lastScannedHeadPos;
        private static Quaternion lastScannedHeadRot = Quaternion.identity;
        private static string lastScannedSource = "";
        private static int lastScanSeq;
        private static int lastAccumulatedScanSeq = -1;

        // Reusable buffer for UnityEngine.XR.InputDevices fallback
        private static readonly List<InputDevice> xrDevices = new List<InputDevice>(16);

        private sealed class TrackerAccum
        {
            public string Id;
            public string Key;
            public Vector3 PosSum;
            public Quaternion RefRot = Quaternion.identity;
            public Vector4 RotSum;
            public bool HasRefRot;
            public int Count;
        }

        // Raw pose snapshot from last valid backend read (for Recalibrate)
        private static bool hasLastRaw;
        private static Vector3 lastRawHeadPos;
        private static Quaternion lastRawHeadRot = Quaternion.identity;
        private static bool lastRawHasChest;
        private static Quaternion lastRawChestRot = Quaternion.identity;
        private static Vector3 lastRawHipPos;
        private static Quaternion lastRawHipRot = Quaternion.identity;
        private static Vector3 lastRawLFootPos;
        private static Quaternion lastRawLFootRot = Quaternion.identity;
        private static Vector3 lastRawRFootPos;
        private static Quaternion lastRawRFootRot = Quaternion.identity;

        private static float lastDiagLogAt = -100f;
        private static string lastLoggedActiveSummary = "";

        private static bool hasSmoothed;
        private static bool wasHasKnees;
        private static bool wasHasChest;
        private static bool wasHasElbows;
        private static bool wasEnabled;
        private static string lastCalibratedFamily = "";

        private static string GetBackendFamily(string source)
        {
            if (string.IsNullOrEmpty(source)) return "";
            string low = source.ToLowerInvariant();
            if (low.Contains("ovr")) return "ovr";
            if (low.Contains("osc")) return "osc";
            if (low.Contains("virtual desktop") || low.Contains("steamvr") || low.Contains("unityxr") || low.Contains("openvr"))
                return "openvr";
            return low;
        }

        // ---- Backend 1: OVRPlugin FullBody (reflection cache) ----
        private static bool ovrReflectTried;
        private static bool ovrReflectOk;
        private static bool ovrStarted;
        private static bool ovrOwnedByUs;
        private static float ovrNextRetryAt = -10f;
        private static MethodInfo ovrStartBody2;
        private static MethodInfo ovrRequestFidelity;
        private static MethodInfo ovrStopBody;
        private static MethodInfo ovrGetEnabled;
        private static MethodInfo ovrGetBodyState4;
        private static object ovrJointSetFullBody;
        private static object ovrJointSetUpperBody;
        private static FieldInfo ovrBodyInstanceCountField;
        private static object ovrFidelityHigh;
        private static object ovrStepRender;
        private static Type ovrBodyStateType;
        private static FieldInfo ovrStateJointLocations;
        private static FieldInfo ovrStateConfidence;
        private static FieldInfo ovrLocFlags;
        private static FieldInfo ovrLocPose;
        private static FieldInfo ovrPosePos;
        private static FieldInfo ovrPoseOri;
        private static FieldInfo ovrVecX, ovrVecY, ovrVecZ;
        private static FieldInfo ovrQuatX, ovrQuatY, ovrQuatZ, ovrQuatW;

        private const int OVR_BONE_HIPS = 1;
        private const int OVR_BONE_CHEST = 5;
        private const int OVR_BONE_HEAD = 7;
        private const int OVR_BONE_L_ARM_UPPER = 10;
        private const int OVR_BONE_L_ARM_LOWER = 11;
        private const int OVR_BONE_R_ARM_UPPER = 15;
        private const int OVR_BONE_R_ARM_LOWER = 16;
        private const int OVR_BONE_L_HAND_WRIST = 19;
        private const int OVR_BONE_R_HAND_WRIST = 45;
        private const int OVR_BONE_L_LOWER_LEG = 71;
        private const int OVR_BONE_L_FOOT_ANKLE = 73;
        private const int OVR_BONE_L_FOOT_BALL = 76;
        private const int OVR_BONE_R_LOWER_LEG = 78;
        private const int OVR_BONE_R_FOOT_ANKLE = 80;
        private const int OVR_BONE_R_FOOT_BALL = 83;

        // ---- Backend 2: OpenVR GenericTrackers (reflection cache) ----
        private static bool svrReflectTried;
        private static bool svrReflectOk;
        private static PropertyInfo svrSystemProp;
        private static MethodInfo svrGetPoses;
        private static MethodInfo svrGetDeviceClass;
        private static MethodInfo svrIsConnected;
        private static MethodInfo svrGetStringProp;
        private static object svrOriginStanding;
        private static int svrClassGenericTracker = 3;
        private static object svrPropControllerType;
        private static object svrPropSerial;
        private static object svrPropModel;
        private static object svrPropRegisteredDeviceType;
        private static object svrPropRenderModel;
        private static object svrPropTrackingSystemName;
        private static object svrPropExpectedControllerType;
        private static object svrPropErrDefault;
        private static PropertyInfo svrInputProp;
        private static MethodInfo svrGetInputSourceHandle;
        private static MethodInfo svrGetOriginTrackedDeviceInfo;
        private static Type svrOriginInfoType;
        private static FieldInfo svrOriginTrackedDeviceIndex;
        private static uint svrOriginInfoSize;
        private static readonly Dictionary<int, string> svrRoleByIndex = new Dictionary<int, string>(16);
        private static readonly string[] svrInputRolePaths =
        {
            "/user/waist",
            "/user/chest",
            "/user/foot/left",
            "/user/foot/right",
            "/user/knee/left",
            "/user/knee/right",
            "/user/elbow/left",
            "/user/elbow/right",
            "/user/shoulder/left",
            "/user/shoulder/right"
        };
        private static string lastLoggedTrackerSig = "";
        private static Type svrPoseStructType;
        private static FieldInfo svrPoseIsValid;
        private static FieldInfo svrPoseDeviceConnected;
        private static FieldInfo svrPoseMatrix;
        private static FieldInfo[] svrMatFields; // m0..m11
        private static Array svrPoseArray;
        private static readonly StringBuilder svrSb = new StringBuilder(128);

        // ---- Backend 3: OSC UDP (:9000) ----
        private static readonly object oscLock = new object();
        private static UdpClient oscClient;
        private static Thread oscThread;
        private static volatile bool oscRunning;
        private static string oscBindError;
        private static readonly Dictionary<string, OscTrackerEntry> oscTrackers = new Dictionary<string, OscTrackerEntry>(StringComparer.OrdinalIgnoreCase);

        private sealed class OscTrackerEntry
        {
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            public bool HasPos;
            public bool HasRot;
            public float LastPosAt = -100f;
            public float LastRotAt = -100f;
        }

        private struct RawBodySample
        {
            public string Source;
            public Vector3 HeadPos;
            public Quaternion HeadRot;
            public Vector3 HipPos;
            public Quaternion HipRot;
            public Vector3 LFootPos;
            public Quaternion LFootRot;
            public Vector3 LFootFwdHint;
            public bool HasLFootFwdHint;
            public Vector3 RFootPos;
            public Quaternion RFootRot;
            public Vector3 RFootFwdHint;
            public bool HasRFootFwdHint;
            public bool HasKnees;
            public Vector3 LKneePos;
            public Vector3 RKneePos;
            public bool HasChest;
            public Quaternion ChestRot;
            public bool HasElbows;
            public Vector3 LElbowPos;
            public Vector3 RElbowPos;
        }

        private struct NamedTracker
        {
            public int Index;
            public string Id;
            public string Key;
            public Vector3 Pos;
            public Quaternion Rot;
        }

        public static void LoadFromConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            Enabled = cfg.QuestFullBodyLegs;
            SourceMode = Mathf.Clamp(cfg.QuestFullBodySource, 0, 3);
            FloorAntiClip = cfg.QuestFullBodyFloorClamp;
            VrChatMoveEnabled = cfg.QuestFullBodyVrChatMove;
            HipHeightOffset = Mathf.Clamp(cfg.QuestFullBodyHipOffset, -0.25f, 0.25f);

            if (cfg.QuestFbtCalSaved)
            {
                HasSavedCalibration = true;
                autoCalibrated = true;
                SavedSourceName = cfg.QuestFbtCalSource ?? "";
                SavedTrackerCount = Mathf.Max(0, cfg.QuestFbtCalTrackerCount);
                SavedUserHeight = Mathf.Clamp(cfg.QuestFbtCalUserHeight, 0.9f, 2.3f);
                SavedArmSpan = Mathf.Clamp(cfg.QuestFbtCalArmSpan, 0.8f, 2.4f);
                calRawFloorY = cfg.QuestFbtCalRawFloorY;
                dynamicRawFloorY = calRawFloorY;
                calRawHipAboveFloor = Mathf.Clamp(cfg.QuestFbtCalRawHipAboveFloor, 0.45f, 1.35f);
                calRawHeadToHipY = Mathf.Clamp(cfg.QuestFbtCalRawHeadToHipY, 0.35f, 1.05f);
                calChestRotOffset = SanitizeQuat(cfg.QuestFbtCalChestRot);
                calHipRotOffset = SanitizeQuat(cfg.QuestFbtCalHipRot);
                calLFootRotOffset = SanitizeQuat(cfg.QuestFbtCalLFootRot);
                calRFootRotOffset = SanitizeQuat(cfg.QuestFbtCalRFootRot);
                savedHipId = cfg.QuestFbtCalHipId ?? "";
                savedLFootId = cfg.QuestFbtCalLFootId ?? "";
                savedRFootId = cfg.QuestFbtCalRFootId ?? "";
                savedLKneeId = cfg.QuestFbtCalLKneeId ?? "";
                savedRKneeId = cfg.QuestFbtCalRKneeId ?? "";
                savedChestId = cfg.QuestFbtCalChestId ?? "";
                savedLElbowId = cfg.QuestFbtCalLElbowId ?? "";
                savedRElbowId = cfg.QuestFbtCalRElbowId ?? "";
                UpdateSavedSummaryText();
            }
            else
            {
                HasSavedCalibration = false;
                SavedSourceName = "";
                SavedTrackerCount = 0;
                SavedCalibrationSummary = "Not calibrated (auto-aligned)";
                if (!IsTPoseCalibrating)
                    TPoseStatusText = "T-pose straight with arms out to scan body & save all trackers";
            }
        }

        public static void WriteToConfig(MenuConfig cfg)
        {
            if (cfg == null) return;
            cfg.QuestFullBodyLegs = Enabled;
            cfg.QuestFullBodySource = Mathf.Clamp(SourceMode, 0, 3);
            cfg.QuestFullBodyFloorClamp = FloorAntiClip;
            cfg.QuestFullBodyVrChatMove = VrChatMoveEnabled;
            cfg.QuestFullBodyHipOffset = Mathf.Clamp(HipHeightOffset, -0.25f, 0.25f);

            cfg.QuestFbtCalSaved = HasSavedCalibration;
            cfg.QuestFbtCalSource = SavedSourceName ?? "";
            cfg.QuestFbtCalTrackerCount = Mathf.Max(0, SavedTrackerCount);
            cfg.QuestFbtCalUserHeight = Mathf.Clamp(SavedUserHeight, 0.9f, 2.3f);
            cfg.QuestFbtCalArmSpan = Mathf.Clamp(SavedArmSpan, 0.8f, 2.4f);
            cfg.QuestFbtCalRawFloorY = calRawFloorY;
            cfg.QuestFbtCalRawHipAboveFloor = Mathf.Clamp(calRawHipAboveFloor, 0.45f, 1.35f);
            cfg.QuestFbtCalRawHeadToHipY = Mathf.Clamp(calRawHeadToHipY, 0.35f, 1.05f);
            cfg.QuestFbtCalChestRot = SanitizeQuat(calChestRotOffset);
            cfg.QuestFbtCalHipRot = SanitizeQuat(calHipRotOffset);
            cfg.QuestFbtCalLFootRot = SanitizeQuat(calLFootRotOffset);
            cfg.QuestFbtCalRFootRot = SanitizeQuat(calRFootRotOffset);
            cfg.QuestFbtCalHipId = savedHipId ?? "";
            cfg.QuestFbtCalLFootId = savedLFootId ?? "";
            cfg.QuestFbtCalRFootId = savedRFootId ?? "";
            cfg.QuestFbtCalLKneeId = savedLKneeId ?? "";
            cfg.QuestFbtCalRKneeId = savedRKneeId ?? "";
            cfg.QuestFbtCalChestId = savedChestId ?? "";
            cfg.QuestFbtCalLElbowId = savedLElbowId ?? "";
            cfg.QuestFbtCalRElbowId = savedRElbowId ?? "";
        }

        private static Quaternion SanitizeQuat(Quaternion q)
        {
            return Quaternion.Dot(q, q) < 0.0001f ? Quaternion.identity : Quaternion.Normalize(q);
        }

        private static void UpdateSavedSummaryText()
        {
            if (!HasSavedCalibration)
            {
                SavedCalibrationSummary = "Not calibrated (auto-aligned)";
                if (!IsTPoseCalibrating)
                    TPoseStatusText = "T-pose (controllers straight out) & hold both triggers to save";
                return;
            }
            string src = string.IsNullOrEmpty(SavedSourceName) ? "FBT" : SavedSourceName;
            SavedCalibrationSummary = $"Saved ({src}) | {SavedUserHeight:F2}m | span {SavedArmSpan:F2}m | {SavedTrackerCount} trk";
            if (!IsTPoseCalibrating)
                TPoseStatusText = SavedCalibrationSummary;
        }

        public static void StartTPoseCalibration(BananaConsole console = null, Action onSaved = null)
        {
            tposeConsole = console ?? BananaLegsWalkSim.ActiveConsole;
            tposeOnSaved = onSaved;
            tposePhase = 1;
            tposeArmedAt = Time.realtimeSinceStartup;
            tposeScanStartAt = -100f;
            tposeNextHintAt = tposeArmedAt + 0.8f;
            ResetTPoseAccum();
            IsTPoseCalibrating = true;
            TPoseStatusText = "Stand in T-Pose (controllers straight out) + HOLD BOTH TRIGGERS";
            tposeConsole?.ShowToast("T-Pose with controllers pointing straight out & HOLD BOTH TRIGGERS", 2.8f);
        }

        public static void CancelTPoseCalibration(BananaConsole console = null)
        {
            if (!IsTPoseCalibrating) return;
            CancelTPoseScan();
            (console ?? BananaLegsWalkSim.ActiveConsole)?.ShowToast("FBT T-Pose calibration cancelled", 1.5f);
        }

        private static void ResetTPoseAccum()
        {
            tposeFrameSamples = 0;
            tposeHeadPosSum = Vector3.zero;
            tposeHeadFwdSum = Vector3.zero;
            tposeHeadUpSum = Vector3.zero;
            tposeArmSpanSum = 0f;
            tposeArmSpanCount = 0;
            tposeAccum.Clear();
            lastAccumulatedScanSeq = -1;
        }

        public static void ClearSavedCalibration(BananaConsole console = null, Action onSaved = null)
        {
            HasSavedCalibration = false;
            SavedSourceName = "";
            SavedTrackerCount = 0;
            SavedUserHeight = 1.65f;
            SavedArmSpan = 1.65f;
            savedHipId = "";
            savedLFootId = "";
            savedRFootId = "";
            savedLKneeId = "";
            savedRKneeId = "";
            savedChestId = "";
            savedLElbowId = "";
            savedRElbowId = "";
            ResetCalibration();
            UpdateSavedSummaryText();
            onSaved?.Invoke();
            (console ?? BananaLegsWalkSim.ActiveConsole)?.ShowToast("Saved FBT calibration cleared", 1.8f);
        }

        private static void CancelTPoseScan()
        {
            tposePhase = 0;
            IsTPoseCalibrating = false;
            ResetTPoseAccum();
            tposeOnSaved = null;
            tposeConsole = null;
            UpdateSavedSummaryText();
        }

        private static bool AreBothTriggersHeld()
        {
            try
            {
                var p = ControllerInputPoller.instance;
                if (p != null && p.leftControllerIndexFloat >= 0.70f && p.rightControllerIndexFloat >= 0.70f)
                    return true;
            }
            catch { }
            try
            {
                var lDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                var rDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if (lDev.isValid && rDev.isValid &&
                    lDev.TryGetFeatureValue(CommonUsages.trigger, out float lt) &&
                    rDev.TryGetFeatureValue(CommonUsages.trigger, out float rt) &&
                    lt >= 0.70f && rt >= 0.70f)
                    return true;
            }
            catch { }
            try
            {
                if (!XRSettings.isDeviceActive && UnityEngine.InputSystem.Keyboard.current != null)
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb.spaceKey.isPressed || kb.enterKey.isPressed) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool ValidateTPoseControllers(out string feedback)
        {
            feedback = "";
            if (!XRSettings.isDeviceActive)
                return true;

            Transform headTf = ResolveGameHeadTransform();
            if (headTf == null)
            {
                feedback = "Waiting for VR headset transform...";
                return false;
            }

            Vector3 lPos = Vector3.zero, rPos = Vector3.zero;
            Quaternion lRot = Quaternion.identity, rRot = Quaternion.identity;
            bool gotL = false, gotR = false;

            try
            {
                var pl = GTPlayer.Instance;
                if (pl != null)
                {
                    Transform lt = pl.GetControllerTransform(true);
                    Transform rt = pl.GetControllerTransform(false);
                    if (lt != null) { lPos = lt.position; lRot = lt.rotation; gotL = true; }
                    if (rt != null) { rPos = rt.position; rRot = rt.rotation; gotR = true; }
                }
            }
            catch { }

            if (!gotL || !gotR)
            {
                try
                {
                    var lDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                    var rDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                    if (!gotL && lDev.isValid &&
                        lDev.TryGetFeatureValue(CommonUsages.devicePosition, out lPos) &&
                        lDev.TryGetFeatureValue(CommonUsages.deviceRotation, out lRot))
                        gotL = true;
                    if (!gotR && rDev.isValid &&
                        rDev.TryGetFeatureValue(CommonUsages.devicePosition, out rPos) &&
                        rDev.TryGetFeatureValue(CommonUsages.deviceRotation, out rRot))
                        gotR = true;
                }
                catch { }
            }

            if (!gotL || !gotR)
            {
                feedback = "Hold BOTH VR controllers so tracking can see your arms!";
                return false;
            }

            float scale = GTPlayer.Instance != null ? Mathf.Max(0.25f, GTPlayer.Instance.scale) : 1f;
            Vector3 headPos = headTf.position;
            Vector3 headRight = Vector3.ProjectOnPlane(headTf.right, Vector3.up);
            Vector3 headFwd = Vector3.ProjectOnPlane(headTf.forward, Vector3.up);
            if (headRight.sqrMagnitude < 0.001f) headRight = Vector3.right;
            if (headFwd.sqrMagnitude < 0.001f) headFwd = Vector3.forward;
            headRight.Normalize();
            headFwd.Normalize();

            Vector3 lVec = lPos - headPos;
            Vector3 rVec = rPos - headPos;

            float lOutSide = -Vector3.Dot(lVec, headRight);
            float rOutSide = Vector3.Dot(rVec, headRight);
            float span = Vector3.Distance(lPos, rPos);
            bool wideEnough = lOutSide >= 0.42f * scale && rOutSide >= 0.42f * scale && span >= 0.95f * scale;
            bool shoulderHeight = lVec.y >= -0.50f * scale && lVec.y <= 0.25f * scale &&
                                  rVec.y >= -0.50f * scale && rVec.y <= 0.25f * scale;
            bool sideAligned = Mathf.Abs(Vector3.Dot(lVec, headFwd)) <= 0.42f * scale &&
                               Mathf.Abs(Vector3.Dot(rVec, headFwd)) <= 0.42f * scale;

            if (!wideEnough || !shoulderHeight || !sideAligned)
            {
                feedback = "Stretch BOTH arms straight out to your sides in a T-pose!";
                return false;
            }

            Vector3 lOutDir = Vector3.ProjectOnPlane(lVec, Vector3.up);
            Vector3 rOutDir = Vector3.ProjectOnPlane(rVec, Vector3.up);
            if (lOutDir.sqrMagnitude < 0.001f || rOutDir.sqrMagnitude < 0.001f)
            {
                feedback = "Stretch BOTH arms straight out to your sides in a T-pose!";
                return false;
            }
            lOutDir.Normalize();
            rOutDir.Normalize();

            Vector3 lFwd = (SanitizeQuat(lRot) * Vector3.forward).normalized;
            Vector3 rFwd = (SanitizeQuat(rRot) * Vector3.forward).normalized;
            bool frontOut = Vector3.Dot(lFwd, lOutDir) >= 0.60f && Vector3.Dot(rFwd, rOutDir) >= 0.60f;
            bool levelOut = Mathf.Abs(lFwd.y) <= 0.55f && Mathf.Abs(rFwd.y) <= 0.55f;

            if (!frontOut || !levelOut)
            {
                feedback = "Point the front/top of BOTH controllers straight out along your arms!";
                return false;
            }

            return true;
        }

        private static void TickTPoseScan()
        {
            if (!IsTPoseCalibrating || tposePhase == 0) return;
            float rt = Time.realtimeSinceStartup;

            if (tposePhase == 1)
            {
                if (rt - tposeArmedAt > TPoseIdleTimeoutSec)
                {
                    var con = tposeConsole ?? BananaLegsWalkSim.ActiveConsole;
                    CancelTPoseScan();
                    con?.ShowToast("FBT T-Pose timed out", 1.8f);
                    return;
                }
                if (rt - tposeArmedAt < TPoseGraceSec)
                {
                    TPoseStatusText = "Stand in T-Pose (controllers straight out) + HOLD BOTH TRIGGERS";
                    return;
                }

                bool triggersHeld = AreBothTriggersHeld();
                if (!triggersHeld)
                {
                    TPoseStatusText = "Stand in T-Pose (controllers straight out) + HOLD BOTH TRIGGERS";
                    return;
                }

                if (!ValidateTPoseControllers(out string feedback))
                {
                    TPoseStatusText = feedback;
                    if (rt >= tposeNextHintAt)
                    {
                        tposeNextHintAt = rt + 2.0f;
                        tposeConsole?.ShowToast(feedback, 1.8f);
                    }
                    return;
                }

                // T-Pose verified & both triggers held -> begin averaging scan window
                ResetTPoseAccum();
                tposePhase = 2;
                tposeScanStartAt = rt;
                TPoseStatusText = "Scanning trackers... 0%";
                tposeConsole?.ShowToast("T-Pose locked! Hold triggers still while scanning trackers...", 1.2f);
                return;
            }

            if (tposePhase == 2)
            {
                if (!AreBothTriggersHeld())
                {
                    ResetTPoseAccum();
                    tposePhase = 1;
                    tposeNextHintAt = rt + 1.5f;
                    TPoseStatusText = "Hold both triggers until scan finishes!";
                    tposeConsole?.ShowToast("Hold both triggers until scan finishes!", 1.8f);
                    return;
                }

                float scanElapsed = rt - tposeScanStartAt;
                int pct = Mathf.Clamp(Mathf.RoundToInt((scanElapsed / TPoseScanSec) * 100f), 0, 100);
                TPoseStatusText = $"Scanning trackers... {pct}%";

                if (lastScanSeq != lastAccumulatedScanSeq && lastScannedTrackers.Count >= 2)
                {
                    lastAccumulatedScanSeq = lastScanSeq;
                    tposeFrameSamples++;
                    tposeHeadPosSum += lastScannedHeadPos;
                    Vector3 hf = lastScannedHeadRot * Vector3.forward;
                    Vector3 hu = lastScannedHeadRot * Vector3.up;
                    tposeHeadFwdSum += hf;
                    tposeHeadUpSum += hu;

                    if (TrySampleArmSpan(out float span))
                    {
                        tposeArmSpanSum += span;
                        tposeArmSpanCount++;
                    }

                    for (int i = 0; i < lastScannedTrackers.Count; i++)
                    {
                        var t = lastScannedTrackers[i];
                        string keyId = string.IsNullOrEmpty(t.Id) ? ("trk_" + t.Index) : t.Id;
                        if (!tposeAccum.TryGetValue(keyId, out var acc))
                        {
                            acc = new TrackerAccum { Id = keyId, Key = t.Key ?? "" };
                            tposeAccum[keyId] = acc;
                        }
                        acc.PosSum += t.Pos;
                        Quaternion q = SanitizeQuat(t.Rot);
                        if (!acc.HasRefRot)
                        {
                            acc.RefRot = q;
                            acc.HasRefRot = true;
                        }
                        float sign = Quaternion.Dot(acc.RefRot, q) < 0f ? -1f : 1f;
                        acc.RotSum.x += q.x * sign;
                        acc.RotSum.y += q.y * sign;
                        acc.RotSum.z += q.z * sign;
                        acc.RotSum.w += q.w * sign;
                        acc.Count++;
                    }
                }

                if (scanElapsed >= TPoseScanSec)
                    FinalizeTPoseScan();
            }
        }

        private static bool TrySampleArmSpan(out float span)
        {
            span = 0f;
            try
            {
                var lDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                var rDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if (lDev.isValid && rDev.isValid &&
                    lDev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 lp) &&
                    rDev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 rp))
                {
                    float d = Vector3.Distance(lp, rp);
                    if (d >= 0.6f && d <= 2.5f) { span = d; return true; }
                }
            }
            catch { }
            try
            {
                var pl = GTPlayer.Instance;
                if (pl != null)
                {
                    Transform lt = pl.GetControllerTransform(true);
                    Transform rt = pl.GetControllerTransform(false);
                    if (lt != null && rt != null)
                    {
                        float d = Vector3.Distance(lt.position, rt.position);
                        if (d >= 0.6f && d <= 2.5f) { span = d; return true; }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void FinalizeTPoseScan()
        {
            var con = tposeConsole ?? BananaLegsWalkSim.ActiveConsole;
            var onSaved = tposeOnSaved;
            IsTPoseCalibrating = false;
            tposeConsole = null;
            tposeOnSaved = null;

            if (tposeFrameSamples <= 0 || tposeAccum.Count < 2)
            {
                tposeAccum.Clear();
                UpdateSavedSummaryText();
                con?.ShowToast("T-Pose scan failed: < 2 trackers detected (saved cal unchanged)", 2.8f);
                try { UnityEngine.Debug.LogWarning($"[QuestFullBodyTracker] T-Pose scan aborted: samples={tposeFrameSamples}, trackers={tposeAccum.Count}"); } catch { }
                return;
            }

            Vector3 headPos = tposeHeadPosSum / tposeFrameSamples;
            Vector3 hf = tposeHeadFwdSum.sqrMagnitude > 0.0001f ? tposeHeadFwdSum.normalized : Vector3.forward;
            Vector3 hu = tposeHeadUpSum.sqrMagnitude > 0.0001f ? tposeHeadUpSum.normalized : Vector3.up;
            Quaternion headRot = Quaternion.LookRotation(hf, hu);
            Vector3 headRight = Vector3.ProjectOnPlane(headRot * Vector3.right, Vector3.up);
            if (headRight.sqrMagnitude < 0.001f) headRight = Vector3.right;
            headRight.Normalize();

            var avgList = new List<NamedTracker>(tposeAccum.Count);
            int idx = 0;
            foreach (var kv in tposeAccum)
            {
                var acc = kv.Value;
                if (acc.Count <= 0) continue;
                Quaternion qAvg = new Quaternion(acc.RotSum.x, acc.RotSum.y, acc.RotSum.z, acc.RotSum.w);
                avgList.Add(new NamedTracker
                {
                    Index = idx++,
                    Id = acc.Id,
                    Key = acc.Key,
                    Pos = acc.PosSum / acc.Count,
                    Rot = SanitizeQuat(qAvg)
                });
            }
            tposeAccum.Clear();

            if (avgList.Count < 2)
            {
                UpdateSavedSummaryText();
                con?.ShowToast("T-Pose scan failed: < 2 valid trackers", 2.5f);
                return;
            }

            // 1) Assign explicit role names first
            bool hasHip = false, hasLF = false, hasRF = false, hasLK = false, hasRK = false;
            bool hasChest = false, hasLEl = false, hasREl = false;
            NamedTracker hip = default, lf = default, rf = default, lk = default, rk = default;
            NamedTracker chest = default, lel = default, rel = default;
            var remaining = new List<NamedTracker>(avgList.Count);

            for (int i = 0; i < avgList.Count; i++)
            {
                var t = avgList[i];
                string k = (t.Key ?? "").ToLowerInvariant();
                if (k.Contains("shoulder")) continue;
                if (!hasChest && MatchRole(k, "chest", "torso", "spine", "/user/chest")) { chest = t; hasChest = true; }
                else if (!hasLEl && MatchRole(k, "left_elbow", "leftelbow", "lelbow", "elbow_l", "elbow_left", "/user/elbow/left")) { lel = t; hasLEl = true; }
                else if (!hasREl && MatchRole(k, "right_elbow", "rightelbow", "relbow", "elbow_r", "elbow_right", "/user/elbow/right")) { rel = t; hasREl = true; }
                else if (!hasHip && MatchRole(k, "waist", "hip", "pelvis", "/user/waist")) { hip = t; hasHip = true; }
                else if (!hasLF && MatchRole(k, "left_foot", "leftfoot", "lfoot", "foot_l", "foot_left", "left_ankle", "/user/foot/left")) { lf = t; hasLF = true; }
                else if (!hasRF && MatchRole(k, "right_foot", "rightfoot", "rfoot", "foot_r", "foot_right", "right_ankle", "/user/foot/right")) { rf = t; hasRF = true; }
                else if (!hasLK && MatchRole(k, "left_knee", "leftknee", "lknee", "knee_l", "knee_left", "/user/knee/left")) { lk = t; hasLK = true; }
                else if (!hasRK && MatchRole(k, "right_knee", "rightknee", "rknee", "knee_r", "knee_right", "/user/knee/right")) { rk = t; hasRK = true; }
                else remaining.Add(t);
            }

            // 2) T-Pose spatial fallback for unnamed trackers
            if ((!hasLF || !hasRF) && remaining.Count > 0)
            {
                remaining.Sort((a, b) => a.Pos.y.CompareTo(b.Pos.y));
                if (!hasLF && !hasRF && remaining.Count >= 2)
                {
                    NamedTracker a = remaining[0];
                    NamedTracker b = remaining[1];
                    remaining.RemoveRange(0, 2);
                    if (Vector3.Dot(a.Pos - headPos, headRight) <= Vector3.Dot(b.Pos - headPos, headRight))
                    { lf = a; rf = b; }
                    else
                    { lf = b; rf = a; }
                    hasLF = hasRF = true;
                }
                else if (!hasLF && remaining.Count >= 1)
                {
                    lf = remaining[0]; remaining.RemoveAt(0); hasLF = true;
                }
                else if (!hasRF && remaining.Count >= 1)
                {
                    rf = remaining[0]; remaining.RemoveAt(0); hasRF = true;
                }
            }

            if (!hasLF || !hasRF)
            {
                UpdateSavedSummaryText();
                con?.ShowToast("T-Pose scan failed: could not locate both feet", 2.6f);
                return;
            }

            float rawFloorY = Mathf.Min(lf.Pos.y, rf.Pos.y);
            float userHeight = Mathf.Clamp(headPos.y - rawFloorY, 0.9f, 2.3f);

            var kneeCands = new List<NamedTracker>(4);
            var elbowCands = new List<NamedTracker>(4);
            var hipCands = new List<NamedTracker>(4);
            var chestCands = new List<NamedTracker>(4);

            for (int i = 0; i < remaining.Count; i++)
            {
                var t = remaining[i];
                float hFrac = (t.Pos.y - rawFloorY) / userHeight;
                float lat = Vector3.Dot(t.Pos - headPos, headRight);
                if (Mathf.Abs(lat) > 0.20f && hFrac >= 0.62f && hFrac <= 0.88f)
                    elbowCands.Add(t);
                else if (hFrac >= 0.64f && hFrac <= 0.88f && Mathf.Abs(lat) <= 0.28f)
                    chestCands.Add(t);
                else if (hFrac >= 0.44f && hFrac < 0.64f && Mathf.Abs(lat) <= 0.28f)
                    hipCands.Add(t);
                else if (hFrac >= 0.20f && hFrac < 0.46f)
                    kneeCands.Add(t);
            }

            if (!hasHip && hipCands.Count > 0)
            {
                hipCands.Sort((a, b) => Mathf.Abs(a.Pos.y - (rawFloorY + userHeight * 0.54f)).CompareTo(Mathf.Abs(b.Pos.y - (rawFloorY + userHeight * 0.54f))));
                hip = hipCands[0]; hasHip = true;
            }
            if (!hasChest && chestCands.Count > 0)
            {
                chestCands.Sort((a, b) => Mathf.Abs(a.Pos.y - (rawFloorY + userHeight * 0.76f)).CompareTo(Mathf.Abs(b.Pos.y - (rawFloorY + userHeight * 0.76f))));
                chest = chestCands[0]; hasChest = true;
            }
            if ((!hasLK || !hasRK) && kneeCands.Count > 0)
            {
                kneeCands.Sort((a, b) => Vector3.Dot(a.Pos - headPos, headRight).CompareTo(Vector3.Dot(b.Pos - headPos, headRight)));
                if (!hasLK && !hasRK && kneeCands.Count >= 2) { lk = kneeCands[0]; rk = kneeCands[kneeCands.Count - 1]; hasLK = hasRK = true; }
                else if (!hasLK) { lk = kneeCands[0]; hasLK = true; }
                else if (!hasRK) { rk = kneeCands[kneeCands.Count - 1]; hasRK = true; }
            }
            if ((!hasLEl || !hasREl) && elbowCands.Count > 0)
            {
                elbowCands.Sort((a, b) => Vector3.Dot(a.Pos - headPos, headRight).CompareTo(Vector3.Dot(b.Pos - headPos, headRight)));
                if (!hasLEl && !hasREl && elbowCands.Count >= 2) { lel = elbowCands[0]; rel = elbowCands[elbowCands.Count - 1]; hasLEl = hasREl = true; }
                else if (!hasLEl) { lel = elbowCands[0]; hasLEl = true; }
                else if (!hasREl) { rel = elbowCands[elbowCands.Count - 1]; hasREl = true; }
            }

            if (!hasHip)
            {
                Vector3 feetMid = (lf.Pos + rf.Pos) * 0.5f;
                Vector3 headFwd = Vector3.ProjectOnPlane(headRot * Vector3.forward, Vector3.up);
                if (headFwd.sqrMagnitude < 0.001f) headFwd = Vector3.forward;
                hip = new NamedTracker
                {
                    Id = "",
                    Pos = new Vector3(Mathf.Lerp(headPos.x, feetMid.x, 0.35f), Mathf.Lerp(headPos.y, feetMid.y, 0.48f), Mathf.Lerp(headPos.z, feetMid.z, 0.35f)),
                    Rot = Quaternion.LookRotation(headFwd.normalized, Vector3.up)
                };
            }

            float armSpan = tposeArmSpanCount > 0
                ? Mathf.Clamp(tposeArmSpanSum / tposeArmSpanCount, 0.8f, 2.4f)
                : Mathf.Clamp(userHeight, 0.8f, 2.4f);

            ApplyCalibrationFrom(headPos, headRot, hasChest ? chest.Rot : hip.Rot, hip.Pos, hip.Rot, lf.Pos, lf.Rot, rf.Pos, rf.Rot);
            SavedUserHeight = userHeight;
            SavedArmSpan = armSpan;
            SavedTrackerCount = avgList.Count;
            SavedSourceName = string.IsNullOrEmpty(lastScannedSource) ? ActiveSourceName : lastScannedSource;

            savedHipId = hasHip ? (hip.Id ?? "") : "";
            savedLFootId = lf.Id ?? "";
            savedRFootId = rf.Id ?? "";
            savedLKneeId = hasLK ? (lk.Id ?? "") : "";
            savedRKneeId = hasRK ? (rk.Id ?? "") : "";
            savedChestId = hasChest ? (chest.Id ?? "") : "";
            savedLElbowId = hasLEl ? (lel.Id ?? "") : "";
            savedRElbowId = hasREl ? (rel.Id ?? "") : "";

            HasSavedCalibration = true;
            autoCalibrated = true;
            pendingCalibrate = false;
            UpdateSavedSummaryText();

            try
            {
                UnityEngine.Debug.Log(
                    $"[QuestFullBodyTracker] T-Pose SAVED ({SavedSourceName}): height={userHeight:F2}m, span={armSpan:F2}m, " +
                    $"floorY={calRawFloorY:F2}, hipAboveFloor={calRawHipAboveFloor:F2}, headToHip={calRawHeadToHipY:F2}, trackers={avgList.Count} | " +
                    $"hip='{savedHipId}', lfoot='{savedLFootId}', rfoot='{savedRFootId}', lknee='{savedLKneeId}', rknee='{savedRKneeId}', " +
                    $"chest='{savedChestId}', lelbow='{savedLElbowId}', relbow='{savedRElbowId}'");
            }
            catch { }

            con?.ShowToast($"FBT T-Pose Saved! Height {userHeight:F2}m | {avgList.Count} trackers", 2.8f);
            onSaved?.Invoke();
        }

        private static bool MatchRole(string k, params string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
                if (k.Contains(tokens[i])) return true;
            return false;
        }

        public static void Recalibrate(BananaConsole console = null, Action onSaved = null)
        {
            if (!Enabled)
            {
                (console ?? BananaLegsWalkSim.ActiveConsole)?.ShowToast("Enable Quest 3S FBT Legs first", 1.8f);
                return;
            }
            if (hasLastRaw)
            {
                ApplyCalibrationFrom(lastRawHeadPos, lastRawHeadRot, lastRawHasChest ? lastRawChestRot : lastRawHipRot, lastRawHipPos, lastRawHipRot, lastRawLFootPos, lastRawLFootRot, lastRawRFootPos, lastRawRFootRot);
                autoCalibrated = true;
                pendingCalibrate = false;
                onSaved?.Invoke();
                (console ?? BananaLegsWalkSim.ActiveConsole)?.ShowToast($"FBT quick-aligned ({ActiveSourceName})", 1.6f);
            }
            else
            {
                pendingCalibrate = true;
                (console ?? BananaLegsWalkSim.ActiveConsole)?.ShowToast("Waiting for FBT trackers to align...", 1.8f);
            }
        }

        public static void ResetCalibration()
        {
            calChestRotOffset = Quaternion.identity;
            calHipRotOffset = Quaternion.identity;
            calLFootRotOffset = Quaternion.identity;
            calRFootRotOffset = Quaternion.identity;
            calRawFloorY = 0.08f;
            dynamicRawFloorY = float.NaN;
            calRawHipAboveFloor = 0.85f;
            calRawHeadToHipY = 0.72f;
            pendingCalibrate = false;
            autoCalibrated = false;
        }

        private static void ApplyCalibrationFrom(
            Vector3 headPos, Quaternion headRot,
            Quaternion chestRot,
            Vector3 hipPos, Quaternion hipRot,
            Vector3 lFootPos, Quaternion lFootRot,
            Vector3 rFootPos, Quaternion rFootRot)
        {
            Vector3 headFwd = Vector3.ProjectOnPlane(headRot * Vector3.forward, Vector3.up);
            if (headFwd.sqrMagnitude < 0.0001f) headFwd = Vector3.forward;
            Quaternion neutralYaw = Quaternion.LookRotation(headFwd.normalized, Vector3.up);
            calChestRotOffset = Quaternion.Inverse(Quaternion.Normalize(chestRot)) * neutralYaw;
            calHipRotOffset = Quaternion.Inverse(Quaternion.Normalize(hipRot)) * neutralYaw;
            calLFootRotOffset = Quaternion.Inverse(Quaternion.Normalize(lFootRot)) * neutralYaw;
            calRFootRotOffset = Quaternion.Inverse(Quaternion.Normalize(rFootRot)) * neutralYaw;
            calRawFloorY = Mathf.Min(lFootPos.y, rFootPos.y);
            dynamicRawFloorY = calRawFloorY;
            calRawHipAboveFloor = Mathf.Clamp(hipPos.y - calRawFloorY, 0.45f, 1.35f);
            calRawHeadToHipY = Mathf.Clamp(headPos.y - hipPos.y, 0.35f, 1.05f);
        }

        private static void LogDiagThrottled(string msg)
        {
            float rt = Time.realtimeSinceStartup;
            if (rt - lastDiagLogAt < 5.0f) return;
            lastDiagLogAt = rt;
            try { UnityEngine.Debug.Log($"[QuestFullBodyTracker] {msg}"); } catch { }
        }

        public static void Tick()
        {
            if (!Enabled)
            {
                if (wasEnabled)
                {
                    wasEnabled = false;
                    StopAllBackends();
                }
                IsTrackingActive = false;
                HasKnees = false;
                HasChest = false;
                HasElbows = false;
                HasShKneePoles = false;
                hasSmoothed = false;
                hasLastRaw = false;
                autoCalibrated = HasSavedCalibration;
                lastLoggedActiveSummary = "";
                if (IsTPoseCalibrating) CancelTPoseScan();
                ActiveSourceName = "Off";
                StatusSummary = "Off";
                return;
            }
            wasEnabled = true;

            int mode = Mathf.Clamp(SourceMode, 0, 3);
            bool wantOsc = mode == 0 || mode == 3;
            if (wantOsc) EnsureOscRunning();
            else StopOsc();

            if (mode != 0 && mode != 1 && ovrStarted)
                StopOvr();

            RawBodySample sample = default;
            bool got = false;

            if (mode == 0 || mode == 1)
                got = TryReadOvr(out sample);
            if (!got && (mode == 0 || mode == 2))
                got = TryReadOpenVr(out sample);
            if (!got && (mode == 0 || mode == 3))
                got = TryReadOsc(out sample);

            TickTPoseScan();

            if (!got)
            {
                IsTrackingActive = false;
                HasKnees = false;
                HasChest = false;
                HasElbows = false;
                HasShKneePoles = false;
                hasSmoothed = false;
                wasHasKnees = false;
                wasHasChest = false;
                wasHasElbows = false;
                ActiveSourceName = "Waiting";
                StatusSummary = BuildWaitingStatus(mode);
                lastLoggedActiveSummary = "";
                LogDiagThrottled($"Waiting (mode={mode}): {StatusSummary}");
                return;
            }

            hasLastRaw = true;
            lastRawHeadPos = sample.HeadPos;
            lastRawHeadRot = sample.HeadRot;
            lastRawHasChest = sample.HasChest;
            lastRawChestRot = sample.ChestRot;
            lastRawHipPos = sample.HipPos;
            lastRawHipRot = sample.HipRot;
            lastRawLFootPos = sample.LFootPos;
            lastRawLFootRot = sample.LFootRot;
            lastRawRFootPos = sample.RFootPos;
            lastRawRFootRot = sample.RFootRot;

            string curFamily = GetBackendFamily(sample.Source);
            string savedFamily = GetBackendFamily(SavedSourceName);
            bool familyMismatch = HasSavedCalibration && !string.IsNullOrEmpty(savedFamily) && !string.IsNullOrEmpty(curFamily) &&
                                  !string.Equals(savedFamily, curFamily, StringComparison.Ordinal);
            if (!autoCalibrated || pendingCalibrate || (familyMismatch && !string.Equals(lastCalibratedFamily, curFamily, StringComparison.Ordinal)))
            {
                autoCalibrated = true;
                pendingCalibrate = false;
                lastCalibratedFamily = curFamily;
                ApplyCalibrationFrom(sample.HeadPos, sample.HeadRot, sample.HasChest ? sample.ChestRot : sample.HipRot, sample.HipPos, sample.HipRot, sample.LFootPos, sample.LFootRot, sample.RFootPos, sample.RFootRot);
            }

            Transform gameHeadTf = ResolveGameHeadTransform();
            if (gameHeadTf == null)
            {
                IsTrackingActive = false;
                HasKnees = false;
                StatusSummary = $"{sample.Source} ready (waiting for player rig)";
                return;
            }

            var player = GTPlayer.Instance;
            float scale = player != null ? Mathf.Max(0.25f, player.scale) : 1f;
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            Vector3 gameHeadPos = gameHeadTf.position;
            bool okGameYaw = TryComputeHorizontalYawDeg(gameHeadTf.rotation, out float gameYaw);
            Quaternion roomToWorldYaw = ComputePlayspaceYaw(gameHeadTf.rotation, sample.HeadRot);
            Vector3 gameHeadFwd = Vector3.ProjectOnPlane(gameHeadTf.forward, Vector3.up);
            Vector3 safeGameFwd = gameHeadFwd.sqrMagnitude > 0.001f
                ? gameHeadFwd.normalized
                : (okGameYaw ? (Quaternion.Euler(0f, gameYaw, 0f) * Vector3.forward) : Vector3.forward);

            Vector3 rigAnchorPos;
            Quaternion rigAnchorRot;
            if (BananaLegsWalkSim.IsPuppetRideActive && BananaLegsWalkSim.HasLivePuppetPose)
            {
                rigAnchorPos = BananaLegsWalkSim.LivePuppetBodyPos;
                rigAnchorRot = BananaLegsWalkSim.LivePuppetBodyRot;
            }
            else if (BananaLegsWalkSim.IsPuppetRideActive)
            {
                rigAnchorPos = BananaLegsWalkSim.GetPuppetPilotPosition();
                rigAnchorRot = Quaternion.Euler(0f, gameYaw, 0f);
            }
            else
            {
                rigAnchorPos = (VRRig.LocalRig != null)
                    ? VRRig.LocalRig.transform.position
                    : (gameHeadPos - Vector3.up * (0.15f * scale));
                rigAnchorRot = (VRRig.LocalRig != null)
                    ? VRRig.LocalRig.transform.rotation
                    : Quaternion.Euler(0f, gameYaw, 0f);
            }
            float topGap = Mathf.Clamp(BananaLegsWalkSim.LegTorsoGap, 0.24f, 0.52f) * scale;
            float standBodyH = (1.18f + (BananaLegsWalkSim.LegTorsoGap - 0.34f) - BananaLegsWalkSim.LegKneeBend * 0.6f) * scale;
            float targetLegSpan = Mathf.Max(0.55f * scale, standBodyH - topGap - 0.09f * scale);
            float legScale = Mathf.Clamp(targetLegSpan / Mathf.Max(0.45f, calRawHipAboveFloor), 0.55f, 1.35f);
            // Height calibration only scales limb tracking — never shifts how the two bodies are connected
            Vector3 tgtHipPos = rigAnchorPos + rigAnchorRot * new Vector3(0f, -topGap, 0f);
            Quaternion tgtHipRot = Quaternion.Normalize(roomToWorldYaw * (sample.HipRot * calHipRotOffset));

            Vector3 footVertBias = Vector3.up * (HipHeightOffset * scale);
            Vector3 tgtLPos = tgtHipPos + roomToWorldYaw * ((sample.LFootPos - sample.HipPos) * legScale) + footVertBias;
            Vector3 tgtRPos = tgtHipPos + roomToWorldYaw * ((sample.RFootPos - sample.HipPos) * legScale) + footVertBias;

            Quaternion tgtLRot = Quaternion.Normalize(roomToWorldYaw * (sample.LFootRot * calLFootRotOffset));
            Quaternion tgtRRot = Quaternion.Normalize(roomToWorldYaw * (sample.RFootRot * calRFootRotOffset));

            Vector3 tgtLFwd = sample.HasLFootFwdHint
                ? (roomToWorldYaw * sample.LFootFwdHint)
                : (tgtLRot * Vector3.forward);
            Vector3 tgtRFwd = sample.HasRFootFwdHint
                ? (roomToWorldYaw * sample.RFootFwdHint)
                : (tgtRRot * Vector3.forward);
            Vector3 tgtLUp = tgtLRot * Vector3.up;
            Vector3 tgtRUp = tgtRRot * Vector3.up;
            if (tgtLFwd.sqrMagnitude < 0.0001f) tgtLFwd = safeGameFwd;
            if (tgtRFwd.sqrMagnitude < 0.0001f) tgtRFwd = safeGameFwd;
            if (tgtLUp.sqrMagnitude < 0.0001f) tgtLUp = Vector3.up;
            if (tgtRUp.sqrMagnitude < 0.0001f) tgtRUp = Vector3.up;
            tgtLFwd.Normalize();
            tgtRFwd.Normalize();
            tgtLUp.Normalize();
            tgtRUp.Normalize();

            Vector3 tgtLKnee = sample.HasKnees ? (tgtHipPos + roomToWorldYaw * ((sample.LKneePos - sample.HipPos) * legScale) + footVertBias) : Vector3.zero;
            Vector3 tgtRKnee = sample.HasKnees ? (tgtHipPos + roomToWorldYaw * ((sample.RKneePos - sample.HipPos) * legScale) + footVertBias) : Vector3.zero;

            // Keep saved T-pose calibrated floor fixed; only adapt dynamically when uncalibrated
            if (HasSavedCalibration)
            {
                dynamicRawFloorY = calRawFloorY;
            }
            else
            {
                if (float.IsNaN(dynamicRawFloorY))
                    dynamicRawFloorY = calRawFloorY;
                float lowestFootRawY = Mathf.Min(sample.LFootPos.y, sample.RFootPos.y);
                if (lowestFootRawY < dynamicRawFloorY)
                {
                    dynamicRawFloorY = lowestFootRawY;
                }
                else if (Mathf.Abs(sample.LFootPos.y - sample.RFootPos.y) <= 0.03f &&
                         lowestFootRawY > dynamicRawFloorY + 0.01f &&
                         lowestFootRawY < dynamicRawFloorY + 0.20f)
                {
                    dynamicRawFloorY = Mathf.MoveTowards(dynamicRawFloorY, lowestFootRawY, 0.08f * dt);
                }
            }

            if (FloorAntiClip && player != null)
            {
                float origTgtLY = tgtLPos.y;
                float origTgtRY = tgtRPos.y;
                // Keep raycast origin below low ceilings/overhangs so branches above head never clamp feet upward
                float probeTopY = Mathf.Min(rigAnchorPos.y + 0.05f * scale, tgtHipPos.y + 0.15f * scale);
                float maxProbeDist = 3.2f * scale;
                LayerMask layers = player.locomotionEnabledLayers;
                bool hasCenter = Physics.Raycast(new Vector3(rigAnchorPos.x, probeTopY, rigAnchorPos.z), Vector3.down, out RaycastHit centerHit, maxProbeDist, layers, QueryTriggerInteraction.Ignore);
                bool hasLeft = Physics.Raycast(new Vector3(tgtLPos.x, probeTopY, tgtLPos.z), Vector3.down, out RaycastHit lHit, maxProbeDist, layers, QueryTriggerInteraction.Ignore);
                bool hasRight = Physics.Raycast(new Vector3(tgtRPos.x, probeTopY, tgtRPos.z), Vector3.down, out RaycastHit rHit, maxProbeDist, layers, QueryTriggerInteraction.Ignore);
                if (hasCenter && centerHit.point.y > tgtHipPos.y + 0.10f * scale) hasCenter = false;
                if (hasLeft && lHit.point.y > tgtHipPos.y + 0.10f * scale && tgtLPos.y > lHit.point.y + 0.05f * scale) hasLeft = false;
                if (hasRight && rHit.point.y > tgtHipPos.y + 0.10f * scale && tgtRPos.y > rHit.point.y + 0.05f * scale) hasRight = false;
                if (hasCenter || hasLeft || hasRight)
                {
                    float fallbackY = hasCenter ? centerHit.point.y : (hasLeft ? lHit.point.y : rHit.point.y);
                    float lFloorY = hasLeft ? lHit.point.y : fallbackY;
                    float rFloorY = hasRight ? rHit.point.y : fallbackY;
                    float lMinY = lFloorY + 0.09f * scale;
                    float rMinY = rFloorY + 0.09f * scale;
                    float maxFootY = tgtHipPos.y + 0.25f * scale;
                    float minReachY = tgtHipPos.y - 0.92f * scale;
                    tgtLPos.y = Mathf.Clamp(Mathf.Max(tgtLPos.y, lMinY), minReachY, maxFootY);
                    tgtRPos.y = Mathf.Clamp(Mathf.Max(tgtRPos.y, rMinY), minReachY, maxFootY);
                    if (sample.HasKnees)
                    {
                        float lDeltaY = tgtLPos.y - origTgtLY;
                        float rDeltaY = tgtRPos.y - origTgtRY;
                        if (Mathf.Abs(lDeltaY) > 0.0001f) tgtLKnee.y += lDeltaY;
                        if (Mathf.Abs(rDeltaY) > 0.0001f) tgtRKnee.y += rDeltaY;
                    }
                }
            }

            float alpha = hasSmoothed ? (1f - Mathf.Exp(-55f * dt)) : 1f;
            float kneeAlpha = wasHasKnees ? alpha : 1f;
            float chestAlpha = wasHasChest ? alpha : 1f;
            float elbowAlpha = wasHasElbows ? alpha : 1f;
            hasSmoothed = true;

            WorldHipPos = Vector3.Lerp(WorldHipPos, tgtHipPos, alpha);
            WorldHipRot = Quaternion.Normalize(Quaternion.Slerp(WorldHipRot, tgtHipRot, alpha));
            WorldLeftFootPos = Vector3.Lerp(WorldLeftFootPos, tgtLPos, alpha);
            WorldRightFootPos = Vector3.Lerp(WorldRightFootPos, tgtRPos, alpha);
            WorldLeftFootFwd = Vector3.Slerp(WorldLeftFootFwd, tgtLFwd, alpha).normalized;
            WorldRightFootFwd = Vector3.Slerp(WorldRightFootFwd, tgtRFwd, alpha).normalized;
            WorldLeftFootUp = Vector3.Slerp(WorldLeftFootUp, tgtLUp, alpha).normalized;
            WorldRightFootUp = Vector3.Slerp(WorldRightFootUp, tgtRUp, alpha).normalized;
            HasKnees = sample.HasKnees;
            wasHasKnees = sample.HasKnees;
            if (sample.HasKnees)
            {
                WorldLeftKneePos = Vector3.Lerp(WorldLeftKneePos, tgtLKnee, kneeAlpha);
                WorldRightKneePos = Vector3.Lerp(WorldRightKneePos, tgtRKnee, kneeAlpha);
            }

            HasChest = sample.HasChest;
            wasHasChest = sample.HasChest;
            if (sample.HasChest)
            {
                Quaternion rawChest = Quaternion.Normalize(roomToWorldYaw * (sample.ChestRot * calChestRotOffset));
                Vector3 cEu = rawChest.eulerAngles;
                float cPitch = cEu.x > 180f ? cEu.x - 360f : cEu.x;
                float cRoll = cEu.z > 180f ? cEu.z - 360f : cEu.z;
                Quaternion clampedChest = Quaternion.Euler(Mathf.Clamp(cPitch, -55f, 55f), cEu.y, Mathf.Clamp(cRoll, -55f, 55f));
                WorldChestRot = Quaternion.Normalize(Quaternion.Slerp(WorldChestRot, clampedChest, chestAlpha));
            }
            HasElbows = sample.HasElbows;
            wasHasElbows = sample.HasElbows;
            if (sample.HasElbows)
            {
                Vector3 tgtLElbow = gameHeadPos + roomToWorldYaw * ((sample.LElbowPos - sample.HeadPos) * scale);
                Vector3 tgtRElbow = gameHeadPos + roomToWorldYaw * ((sample.RElbowPos - sample.HeadPos) * scale);
                WorldLeftElbowPos = Vector3.Lerp(WorldLeftElbowPos, tgtLElbow, elbowAlpha);
                WorldRightElbowPos = Vector3.Lerp(WorldRightElbowPos, tgtRElbow, elbowAlpha);
            }

            // Pre-transform anatomical hip-socket knee pole vectors into exact GorillaIK shoulder-local space (shL/shR)
            // Under Rz(180°), bot.leftHand = world RIGHT leg; bot.rightHand = world LEFT leg.
            HasShKneePoles = false;
            if (HasKnees)
            {
                Vector3 rigFwd = Vector3.ProjectOnPlane(rigAnchorRot * Vector3.forward, Vector3.up);
                rigFwd = rigFwd.sqrMagnitude > 0.0001f ? rigFwd.normalized : safeGameFwd;
                Vector3 rigRight = Vector3.Cross(Vector3.up, rigFwd).normalized;
                Vector3 hipSocketL = WorldHipPos - rigRight * (0.115f * scale);
                Vector3 hipSocketR = WorldHipPos + rigRight * (0.115f * scale);
                Vector3 worldLeftKneePole = ComputeAnatomicalKneePoleWorld(hipSocketL, WorldLeftKneePos, WorldLeftFootPos, rigFwd, rigRight, isLeftLeg: true, scale);
                Vector3 worldRightKneePole = ComputeAnatomicalKneePoleWorld(hipSocketR, WorldRightKneePos, WorldRightFootPos, rigFwd, rigRight, isLeftLeg: false, scale);
                Quaternion legBotWorldRot = Quaternion.Normalize(rigAnchorRot * Quaternion.Euler(0f, 0f, 180f));
                if (BananaLegsWalkSim.TryTransformWorldDirToShoulderLocal(legBotWorldRot, worldRightKneePole, worldLeftKneePole, out Vector3 shL, out Vector3 shR))
                {
                    HasShKneePoles = true;
                    ShKneePoleBotL = shL;
                    ShKneePoleBotR = shR;
                }
            }

            IsTrackingActive = true;
            ActiveSourceName = sample.Source;
            var parts = new List<string>(5);
            if (HasChest) parts.Add("Chest");
            if (HasElbows) parts.Add("Elbows");
            parts.Add("Hips");
            if (HasKnees) parts.Add("Knees");
            parts.Add("Feet");
            StatusSummary = $"ACTIVE ({sample.Source}) | {string.Join("+", parts)}";
            if (!string.Equals(lastLoggedActiveSummary, StatusSummary, StringComparison.Ordinal))
            {
                lastLoggedActiveSummary = StatusSummary;
                try { UnityEngine.Debug.Log($"[QuestFullBodyTracker] {StatusSummary} (legScale={legScale:F2}, rawHipAboveFloor={calRawHipAboveFloor:F2})"); } catch { }
            }
        }

        internal static Quaternion ComputePlayspaceYaw(Quaternion gameHeadRot, Quaternion rawHeadRot)
        {
            Quaternion playspaceRot = SanitizeQuat(gameHeadRot) * Quaternion.Inverse(SanitizeQuat(rawHeadRot));
            Vector3 psFwd = playspaceRot * Vector3.forward;
            psFwd.y = 0f;
            if (psFwd.sqrMagnitude > 0.0001f)
            {
                float psYaw = Mathf.Atan2(psFwd.x, psFwd.z) * Mathf.Rad2Deg;
                return Quaternion.Euler(0f, psYaw, 0f);
            }
            Vector3 psRight = playspaceRot * Vector3.right;
            psRight.y = 0f;
            if (psRight.sqrMagnitude > 0.0001f)
            {
                float psYaw = Mathf.Atan2(-psRight.z, psRight.x) * Mathf.Rad2Deg;
                return Quaternion.Euler(0f, psYaw, 0f);
            }
            return Quaternion.identity;
        }

        internal static bool TryComputeHorizontalYawDeg(Quaternion q, out float yawDeg)
        {
            Vector3 fwd = q * Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude >= 0.15f)
            {
                yawDeg = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                return true;
            }
            // Fall back to horizontal right vector so looking straight down/up at feet never gimbal-locks yaw.
            // In Unity LH coords, R_y(yaw) * right = (cos yaw, 0, -sin yaw), so atan2(-right.z, right.x) == yaw.
            Vector3 right = q * Vector3.right;
            right.y = 0f;
            if (right.sqrMagnitude >= 0.01f)
            {
                yawDeg = Mathf.Atan2(-right.z, right.x) * Mathf.Rad2Deg;
                return true;
            }
            yawDeg = 0f;
            return false;
        }

        private static void EnsureSnapTurnReflected()
        {
            if (snapTurnReflectTried) return;
            snapTurnReflectTried = true;
            try
            {
                Type snapType = FindLoadedType("UnityEngine.XR.Interaction.Toolkit.GorillaSnapTurn");
                if (snapType == null) return;
                snapTurnCachedRefProp = snapType.GetProperty("CachedSnapTurnRef", BindingFlags.Public | BindingFlags.Static);
                snapTurnSetOverrideMethod = snapType.GetMethod("SetTurningOverride", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(ISnapTurnOverride) }, null);
                snapTurnUnsetOverrideMethod = snapType.GetMethod("UnsetTurningOverride", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(ISnapTurnOverride) }, null);
            }
            catch { }
        }

        public static void ReleaseVrChatTurnOverride()
        {
            vrChatHorizVel = Vector3.zero;
            vrChatVertVel = 0f;
            vrChatHasGroundY = false;
            if (!vrChatTurnOverrideRegistered) return;
            vrChatTurnOverrideRegistered = false;
            try
            {
                EnsureSnapTurnReflected();
                object snap = snapTurnCachedRefProp?.GetValue(null, null);
                if (snap != null && snapTurnUnsetOverrideMethod != null)
                    snapTurnUnsetOverrideMethod.Invoke(snap, new object[] { snapTurnOverride });
            }
            catch { }
        }

        internal static Vector2 ReadVrStick(bool isLeft)
        {
            Vector2 best = Vector2.zero;
            float bestSq = 0f;
            try
            {
                var poller = ControllerInputPoller.instance;
                if (poller != null)
                {
                    Vector2 p = isLeft ? poller.leftControllerPrimary2DAxis : poller.rightControllerPrimary2DAxis;
                    float sq = p.sqrMagnitude;
                    if (sq > bestSq && !float.IsNaN(p.x) && !float.IsNaN(p.y))
                    {
                        best = p;
                        bestSq = sq;
                    }
                    var dev = isLeft ? poller.leftControllerDevice : poller.rightControllerDevice;
                    if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 d))
                    {
                        float dSq = d.sqrMagnitude;
                        if (dSq > bestSq && !float.IsNaN(d.x) && !float.IsNaN(d.y))
                        {
                            best = d;
                            bestSq = dSq;
                        }
                    }
                }
            }
            catch { }
            try
            {
                var nodeDev = InputDevices.GetDeviceAtXRNode(isLeft ? XRNode.LeftHand : XRNode.RightHand);
                if (nodeDev.isValid && nodeDev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 nd))
                {
                    float nSq = nd.sqrMagnitude;
                    if (nSq > bestSq && !float.IsNaN(nd.x) && !float.IsNaN(nd.y))
                    {
                        best = nd;
                        bestSq = nSq;
                    }
                }
            }
            catch { }
            if (!steamVrStickUnavailable)
            {
                try
                {
                    if (XRSettings.isDeviceActive)
                    {
                        Vector2 sv = isLeft
                            ? SteamVR_Actions.gorillaTag_LeftJoystick2DAxis.GetAxis(SteamVR_Input_Sources.LeftHand)
                            : SteamVR_Actions.gorillaTag_RightJoystick2DAxis.GetAxis(SteamVR_Input_Sources.RightHand);
                        float sSq = sv.sqrMagnitude;
                        if (sSq > bestSq && !float.IsNaN(sv.x) && !float.IsNaN(sv.y))
                        {
                            best = sv;
                        }
                    }
                }
                catch { steamVrStickUnavailable = true; }
            }
            return best;
        }

        private static bool ReadLeftStickClick()
        {
            try
            {
                var poller = ControllerInputPoller.instance;
                if (poller != null && poller.leftControllerDevice.isValid &&
                    poller.leftControllerDevice.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool clicked) && clicked)
                    return true;
            }
            catch { }
            try
            {
                if (XRSettings.isDeviceActive &&
                    SteamVR_Actions.gorillaTag_LeftJoystickClick.GetState(SteamVR_Input_Sources.LeftHand))
                    return true;
            }
            catch { }
            return false;
        }

        internal static void ComputeHorizontalMoveBasis(Transform lookTf, Transform fallbackTf, out Vector3 fwd, out Vector3 right)
        {
            Transform tf = lookTf != null ? lookTf : fallbackTf;
            if (tf == null)
            {
                fwd = Vector3.forward;
                right = Vector3.right;
                return;
            }
            Vector3 f = tf.forward;
            f.y = 0f;
            if (f.sqrMagnitude >= 0.04f)
            {
                fwd = f.normalized;
                right = Vector3.Cross(Vector3.up, fwd).normalized;
                return;
            }
            // Pitch-safe fallback when looking straight down at feet or straight up
            Vector3 r = tf.right;
            r.y = 0f;
            if (r.sqrMagnitude >= 0.01f)
            {
                right = r.normalized;
                fwd = Vector3.Cross(right, Vector3.up).normalized;
                return;
            }
            fwd = Vector3.forward;
            right = Vector3.right;
        }

        internal static Vector3 ComputeVrChatMoveVelocity(Vector2 leftStick, Vector3 fwd, Vector3 right, float speed)
        {
            float mag = leftStick.magnitude;
            if (mag <= 0.15f) return Vector3.zero;
            Vector2 dirStick = leftStick / mag;
            float rescaled = Mathf.Clamp01((mag - 0.15f) / 0.85f);
            return (fwd * dirStick.y + right * dirStick.x) * (speed * rescaled);
        }

        public static void TickVrChatLocomotion(bool suppressVrMenu)
        {
            if (!IsVrChatTurnOverrideActive)
            {
                ReleaseVrChatTurnOverride();
                return;
            }

            try
            {
                EnsureSnapTurnReflected();
                object snap = snapTurnCachedRefProp?.GetValue(null, null);
                if (snap != null && snapTurnSetOverrideMethod != null)
                {
                    snapTurnSetOverrideMethod.Invoke(snap, new object[] { snapTurnOverride });
                    vrChatTurnOverrideRegistered = true;
                }
            }
            catch { }

            var player = GTPlayer.Instance;
            if (player == null) return;
            Rigidbody rb = player.playerRigidBody;
            if (rb == null) return;

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            float scale = Mathf.Max(0.25f, player.scale);

            Vector2 leftStick = ReadVrStick(isLeft: true);
            Vector2 rightStick = ReadVrStick(isLeft: false);

            // Right joystick X -> smooth VRChat-style turning (paused while VR floating menu / wheel is open)
            if (!suppressVrMenu)
            {
                float absX = Mathf.Abs(rightStick.x);
                if (absX > 0.18f)
                {
                    float norm = Mathf.Clamp01((absX - 0.18f) / 0.82f);
                    float curved = Mathf.Sign(rightStick.x) * Mathf.Pow(norm, 1.15f);
                    try { player.Turn(curved * 145f * dt); } catch { }
                }
            }

            // Left joystick X/Y -> forward/backward + strafe movement relative to actual VR camera look (NEVER touches hand transforms)
            Vector3 targetVel = Vector3.zero;
            bool allowWalk = !BananaEmoteWheel.IsOpen;
            if (allowWalk)
            {
                Transform lookTf = ResolveVrLookTransform();
                ComputeHorizontalMoveBasis(lookTf, rb.transform, out Vector3 fwd, out Vector3 right);
                bool sprinting = ReadLeftStickClick();
                float maxSpeed = (sprinting ? 7.2f : 4.4f) * scale;
                targetVel = ComputeVrChatMoveVelocity(leftStick, fwd, right, maxSpeed);
            }

            float blend = 1f - Mathf.Exp(-(targetVel.sqrMagnitude > 0.0001f ? 18f : 20f) * dt);
            vrChatHorizVel = Vector3.Lerp(vrChatHorizVel, targetVel, blend);

            Vector3 bodyPos = player.bodyCollider != null ? player.bodyCollider.transform.position : rb.transform.position;
            Vector3 anchorNow = BananaLegsWalkSim.HasLivePuppetPose
                ? BananaLegsWalkSim.LivePuppetBodyPos
                : (player.headCollider != null ? (player.headCollider.transform.position - Vector3.up * (0.14f * scale)) : bodyPos);
            LayerMask layers = player.locomotionEnabledLayers;

            if (vrChatHorizVel.sqrMagnitude > 0.0004f)
            {
                Vector3 delta = vrChatHorizVel * dt;
                delta.y = 0f;
                float dist = delta.magnitude;
                if (dist > 0.0005f)
                {
                    Vector3 moveDir = delta / dist;
                    float probeRadius = 0.24f * scale;
                    Vector3 wallProbePos = anchorNow - Vector3.up * (0.30f * scale);
                    if (Physics.SphereCast(wallProbePos, probeRadius, moveDir, out RaycastHit wallHit, dist + 0.04f * scale, layers, QueryTriggerInteraction.Ignore) &&
                        wallHit.normal.y < 0.55f)
                    {
                        Vector3 stepOrigin = wallProbePos + Vector3.up * (0.38f * scale);
                        if (!Physics.SphereCast(stepOrigin, probeRadius * 0.9f, moveDir, out _, dist + 0.06f * scale, layers, QueryTriggerInteraction.Ignore))
                        {
                            delta.y = Mathf.Min(0.38f * scale, 2.2f * scale * dt);
                        }
                        else
                        {
                            delta = Vector3.ProjectOnPlane(delta, wallHit.normal);
                            delta.y = 0f;
                        }
                    }
                }
                rb.transform.position += delta;
            }
            else
            {
                vrChatHorizVel = Vector3.zero;
            }

            // Bipedal standing height hold driven by HIP tracker height (never head pitch/looking down!)
            float topGapLocal = Mathf.Clamp(BananaLegsWalkSim.LegTorsoGap, 0.24f, 0.52f);
            float fullLegLen = Mathf.Max(0.55f, (1.18f + (topGapLocal - 0.34f) - BananaLegsWalkSim.LegKneeBend * 0.6f) - topGapLocal - 0.09f);
            float hipCrouchRatio = 1.0f;
            if (IsTrackingActive && hasLastRaw && calRawHipAboveFloor > 0.35f)
            {
                float floorRef = float.IsNaN(dynamicRawFloorY) ? calRawFloorY : dynamicRawFloorY;
                float rawHipAboveFloor = Mathf.Max(0.10f, lastRawHipPos.y - floorRef);
                float rawRatio = Mathf.Clamp(rawHipAboveFloor / Mathf.Max(0.45f, calRawHipAboveFloor), 0.16f, 1.0f);
                if (rawRatio < 0.93f)
                    hipCrouchRatio = Mathf.Clamp(rawRatio / 0.93f, 0.18f, 1.0f);
            }
            float standHeight = (0.09f + topGapLocal + fullLegLen * hipCrouchRatio) * scale;

            float rayUp = 0.45f * scale;
            bool hitGround = Physics.Raycast(anchorNow + Vector3.up * rayUp, Vector3.down, out RaycastHit groundHit, rayUp + 3.5f * scale, layers, QueryTriggerInteraction.Ignore);
            if (hitGround)
            {
                vrChatLastGroundY = groundHit.point.y;
                vrChatHasGroundY = true;
            }
            if (hitGround && groundHit.distance <= (rayUp + standHeight + 0.45f * scale))
            {
                vrChatVertVel = 0f;
                float desiredRbY = rb.transform.position.y + ((groundHit.point.y + standHeight) - anchorNow.y);
                Vector3 p = rb.transform.position;
                // When FBT isn't active (VR Puppet Ride without trackers), don't force the player up if they physically crouch
                if (!IsTrackingActive && desiredRbY > p.y)
                {
                    float minHeadFloorY = groundHit.point.y + 0.45f * scale;
                    if (anchorNow.y < minHeadFloorY)
                        p.y = Mathf.Lerp(p.y, rb.transform.position.y + (minHeadFloorY - anchorNow.y), 1f - Mathf.Exp(-22f * dt));
                }
                else
                {
                    p.y = Mathf.Lerp(p.y, desiredRbY, 1f - Mathf.Exp(-22f * dt));
                }
                rb.transform.position = p;
            }
            else
            {
                vrChatVertVel = Mathf.Max(-24f * scale, vrChatVertVel - 18.5f * scale * dt);
                Vector3 p = rb.transform.position;
                p.y += vrChatVertVel * dt;
                if (hitGround && vrChatVertVel < 0f)
                {
                    float floorRbY = rb.transform.position.y + ((groundHit.point.y + standHeight) - anchorNow.y);
                    if (p.y < floorRbY)
                    {
                        p.y = floorRbY;
                        vrChatVertVel = 0f;
                    }
                }
                rb.transform.position = p;
            }

            // Suppress Gorilla Tag arm-pushing velocity so moving real arms never flings/walks you.
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        private static Vector3 ComputeAnatomicalKneePoleWorld(
            Vector3 hipSocket, Vector3 kneePos, Vector3 footPos,
            Vector3 bodyFwd, Vector3 bodyRight, bool isLeftLeg, float scale)
        {
            Vector3 rawRefFwd = (bodyFwd + (isLeftLeg ? bodyRight : -bodyRight) * 0.14f).normalized;
            Vector3 axis = footPos - hipSocket;
            if (axis.sqrMagnitude < 0.005f) return rawRefFwd;
            Vector3 axisDir = axis.normalized;

            Vector3 refProj = rawRefFwd - axisDir * Vector3.Dot(rawRefFwd, axisDir);
            Vector3 refFwd = refProj.sqrMagnitude > 0.0004f ? refProj.normalized : bodyFwd;

            Vector3 mid = (hipSocket + footPos) * 0.5f;
            Vector3 toKnee = kneePos - mid;
            Vector3 ortho = toKnee - axisDir * Vector3.Dot(toKnee, axisDir);
            float orthoLen = ortho.magnitude;

            float w = Mathf.Clamp01((orthoLen - 0.03f * scale) / (0.09f * scale));
            if (w <= 0.001f) return refFwd;

            Vector3 orthoDir = ortho / orthoLen;
            Vector3 sideCross = Vector3.Cross(axisDir, refFwd);
            Vector3 sideDir = sideCross.sqrMagnitude > 0.0004f ? sideCross.normalized : bodyRight;

            float dotFwd = Mathf.Max(Vector3.Dot(orthoDir, refFwd), 0.78f);
            float dotSide = Mathf.Clamp(Vector3.Dot(orthoDir, sideDir), -0.45f, 0.45f);
            Vector3 clamped = (refFwd * dotFwd + sideDir * dotSide).normalized;
            return Vector3.Slerp(refFwd, clamped, w).normalized;
        }

        public static void ApplyUpperBodyToLocalRig(VRRig localRig)
        {
            if (localRig == null || !IsTrackingActive) return;
            if (BananaLegsWalkSim.IsPuppetRideActive || BananaLegsWalkSim.IsPuppetWalkSimActive) return;
            if (!HasChest) return;

            Transform headT = localRig.head != null ? localRig.head.rigTarget : null;
            Transform leftT = localRig.leftHand != null ? localRig.leftHand.rigTarget : null;
            Transform rightT = localRig.rightHand != null ? localRig.rightHand.rigTarget : null;

            Vector3 headPos = Vector3.zero, leftPos = Vector3.zero, rightPos = Vector3.zero;
            Quaternion headRot = Quaternion.identity, leftRot = Quaternion.identity, rightRot = Quaternion.identity;

            if (headT != null) headT.GetPositionAndRotation(out headPos, out headRot);
            if (leftT != null) leftT.GetPositionAndRotation(out leftPos, out leftRot);
            if (rightT != null) rightT.GetPositionAndRotation(out rightPos, out rightRot);

            localRig.transform.rotation = WorldChestRot;

            if (headT != null) headT.SetPositionAndRotation(headPos, headRot);
            if (leftT != null) leftT.SetPositionAndRotation(leftPos, leftRot);
            if (rightT != null) rightT.SetPositionAndRotation(rightPos, rightRot);
        }

        public static void RestoreLocalRigIkIfNeeded(VRRig localRig)
        {
            if (!weEnabledLocalUpdatedIk) return;
            weEnabledLocalUpdatedIk = false;
            try
            {
                if (localRig != null && localRig.myIk != null)
                    localRig.myIk.usingUpdatedIK = false;
            }
            catch { }
        }

        private static string BuildWaitingStatus(int mode)
        {
            if (mode == 1) return "Waiting for Quest Link / Air Link OVR FullBody...";
            if (mode == 2) return "Waiting for SteamVR / Virtual Desktop trackers...";
            if (mode == 3) return string.IsNullOrEmpty(oscBindError) ? "Listening OSC UDP :9000 (/tracking/trackers/...)" : $"OSC error: {oscBindError}";
            return string.IsNullOrEmpty(oscBindError)
                ? "Waiting (OVR FullBody / SteamVR FBT / OSC :9000)"
                : "Waiting (OVR FullBody / SteamVR FBT)";
        }

        internal static Transform ResolveVrLookTransform()
        {
            try
            {
                var p = GTPlayer.Instance;
                if (p != null && p.mainCamera != null)
                    return p.mainCamera.transform;
            }
            catch { }
            try
            {
                var cam = Camera.main;
                if (cam != null) return cam.transform;
            }
            catch { }
            try
            {
                var p = GTPlayer.Instance;
                if (p != null && p.headCollider != null)
                    return p.headCollider.transform;
            }
            catch { }
            return null;
        }

        private static Transform ResolveGameHeadTransform() => ResolveVrLookTransform();

        public static void OnDisabledCleanup()
        {
            wasEnabled = false;
            IsTrackingActive = false;
            HasKnees = false;
            HasChest = false;
            HasElbows = false;
            HasShKneePoles = false;
            hasSmoothed = false;
            wasHasKnees = false;
            wasHasChest = false;
            wasHasElbows = false;
            hasLastRaw = false;
            dynamicRawFloorY = calRawFloorY;
            autoCalibrated = HasSavedCalibration;
            lastLoggedActiveSummary = "";
            if (IsTPoseCalibrating) CancelTPoseScan();
            ActiveSourceName = "Off";
            StatusSummary = "Off";
            try { RestoreLocalRigIkIfNeeded(VRRig.LocalRig); } catch { }
            ReleaseVrChatTurnOverride();
            try
            {
                if (VRRig.LocalRig != null &&
                    !BananaEmoteWheel.IsLocalSoloEmoteActive &&
                    !BananaLegsWalkSim.IsLocalEmotePlaying &&
                    !BananaLegsWalkSim.IsPuppetRideActive &&
                    !VRRig.LocalRig.enabled)
                {
                    VRRig.LocalRig.enabled = true;
                }
            }
            catch { }
            StopAllBackends();
        }

        public static void Dispose()
        {
            wasEnabled = false;
            IsTrackingActive = false;
            HasKnees = false;
            HasChest = false;
            HasElbows = false;
            HasShKneePoles = false;
            hasSmoothed = false;
            wasHasKnees = false;
            wasHasChest = false;
            wasHasElbows = false;
            hasLastRaw = false;
            dynamicRawFloorY = calRawFloorY;
            autoCalibrated = HasSavedCalibration;
            lastLoggedActiveSummary = "";
            if (IsTPoseCalibrating) CancelTPoseScan();
            ActiveSourceName = "Off";
            StatusSummary = "Off";
            try { RestoreLocalRigIkIfNeeded(VRRig.LocalRig); } catch { }
            ReleaseVrChatTurnOverride();
            StopAllBackends();
        }

        private static void StopAllBackends()
        {
            StopOvr();
            StopOsc();
        }

        // =====================================================================
        // Backend 1: Native Quest Link / Air Link (OVRPlugin 84-joint FullBody)
        // =====================================================================
        private static void EnsureOvrReflected()
        {
            if (ovrReflectTried) return;
            ovrReflectTried = true;
            try
            {
                Type ovrType = FindLoadedType("OVRPlugin");
                if (ovrType == null) return;

                Type jointSetEnum = ovrType.GetNestedType("BodyJointSet", BindingFlags.Public | BindingFlags.NonPublic);
                Type fidelityEnum = ovrType.GetNestedType("BodyTrackingFidelity2", BindingFlags.Public | BindingFlags.NonPublic);
                Type stepEnum = ovrType.GetNestedType("Step", BindingFlags.Public | BindingFlags.NonPublic);
                ovrBodyStateType = ovrType.GetNestedType("BodyState", BindingFlags.Public | BindingFlags.NonPublic);
                Type locType = ovrType.GetNestedType("BodyJointLocation", BindingFlags.Public | BindingFlags.NonPublic);
                Type poseType = ovrType.GetNestedType("Posef", BindingFlags.Public | BindingFlags.NonPublic);
                Type vecType = ovrType.GetNestedType("Vector3f", BindingFlags.Public | BindingFlags.NonPublic);
                Type quatType = ovrType.GetNestedType("Quatf", BindingFlags.Public | BindingFlags.NonPublic);
                if (jointSetEnum == null || stepEnum == null || ovrBodyStateType == null || locType == null || poseType == null || vecType == null || quatType == null)
                    return;

                ovrJointSetFullBody = Enum.Parse(jointSetEnum, "FullBody");
                try { ovrJointSetUpperBody = Enum.Parse(jointSetEnum, "UpperBody"); } catch { ovrJointSetUpperBody = null; }
                try
                {
                    Type ovrBodyType = FindLoadedType("OVRBody");
                    ovrBodyInstanceCountField = ovrBodyType?.GetField("_trackingInstanceCount", BindingFlags.NonPublic | BindingFlags.Static);
                }
                catch { ovrBodyInstanceCountField = null; }
                if (fidelityEnum != null) ovrFidelityHigh = Enum.Parse(fidelityEnum, "High");
                ovrStepRender = Enum.Parse(stepEnum, "Render");

                const BindingFlags SF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                const BindingFlags IF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

                ovrStartBody2 = ovrType.GetMethod("StartBodyTracking2", SF, null, new[] { jointSetEnum }, null);
                if (fidelityEnum != null)
                    ovrRequestFidelity = ovrType.GetMethod("RequestBodyTrackingFidelity", SF, null, new[] { fidelityEnum }, null);
                ovrStopBody = ovrType.GetMethod("StopBodyTracking", SF, null, Type.EmptyTypes, null);
                ovrGetEnabled = ovrType.GetMethod("get_bodyTrackingEnabled", SF, null, Type.EmptyTypes, null);
                ovrGetBodyState4 = ovrType.GetMethod("GetBodyState4", SF, null, new[] { stepEnum, jointSetEnum, ovrBodyStateType.MakeByRefType() }, null);

                ovrStateJointLocations = ovrBodyStateType.GetField("JointLocations", IF);
                ovrStateConfidence = ovrBodyStateType.GetField("Confidence", IF);
                ovrLocFlags = locType.GetField("LocationFlags", IF);
                ovrLocPose = locType.GetField("Pose", IF);
                ovrPosePos = poseType.GetField("Position", IF);
                ovrPoseOri = poseType.GetField("Orientation", IF);
                ovrVecX = vecType.GetField("x", IF);
                ovrVecY = vecType.GetField("y", IF);
                ovrVecZ = vecType.GetField("z", IF);
                ovrQuatX = quatType.GetField("x", IF);
                ovrQuatY = quatType.GetField("y", IF);
                ovrQuatZ = quatType.GetField("z", IF);
                ovrQuatW = quatType.GetField("w", IF);

                ovrReflectOk = ovrStartBody2 != null && ovrGetBodyState4 != null &&
                               ovrStateJointLocations != null && ovrLocFlags != null && ovrLocPose != null &&
                               ovrPosePos != null && ovrPoseOri != null &&
                               ovrVecX != null && ovrVecY != null && ovrVecZ != null &&
                               ovrQuatX != null && ovrQuatY != null && ovrQuatZ != null && ovrQuatW != null;
            }
            catch
            {
                ovrReflectOk = false;
            }
        }

        private static bool TryReadOvr(out RawBodySample sample)
        {
            sample = default;
            EnsureOvrReflected();
            if (!ovrReflectOk) return false;

            float rtNow = Time.realtimeSinceStartup;
            try
            {
                bool enabled = ovrGetEnabled != null && (bool)ovrGetEnabled.Invoke(null, null);
                if (!enabled)
                {
                    ovrStarted = false;
                    ovrOwnedByUs = false;
                    if (rtNow < ovrNextRetryAt) return false;
                    ovrNextRetryAt = rtNow + 3.0f;
                    try
                    {
                        if (ovrRequestFidelity != null && ovrFidelityHigh != null)
                            ovrRequestFidelity.Invoke(null, new[] { ovrFidelityHigh });
                    }
                    catch { }
                    bool ok = (bool)ovrStartBody2.Invoke(null, new[] { ovrJointSetFullBody });
                    if (!ok) return false;
                    ovrStarted = true;
                    ovrOwnedByUs = true;
                }
                else
                {
                    ovrStarted = true;
                }

                object stateBox = Activator.CreateInstance(ovrBodyStateType);
                object[] callArgs = { ovrStepRender, ovrJointSetFullBody, stateBox };
                bool got = (bool)ovrGetBodyState4.Invoke(null, callArgs);
                if (got && callArgs[2] != null)
                {
                    stateBox = callArgs[2];
                    float confidence = ovrStateConfidence != null ? Convert.ToSingle(ovrStateConfidence.GetValue(stateBox)) : 1f;
                    Array joints = ovrStateJointLocations.GetValue(stateBox) as Array;
                    if (confidence > 0.05f && joints != null && joints.Length >= 84 && ParseOvrJointArray(joints, out sample))
                        return true;
                }

                // If Gorilla Tag already started UpperBody-only (70-joint), upgrade to FullBody (84-joint Generative Legs)
                if (enabled && rtNow >= ovrNextRetryAt)
                {
                    ovrNextRetryAt = rtNow + 5.0f;
                    try { ovrStopBody?.Invoke(null, null); } catch { }
                    try
                    {
                        if (ovrRequestFidelity != null && ovrFidelityHigh != null)
                            ovrRequestFidelity.Invoke(null, new[] { ovrFidelityHigh });
                    }
                    catch { }
                    if ((bool)ovrStartBody2.Invoke(null, new[] { ovrJointSetFullBody }))
                    {
                        ovrStarted = true;
                        // Keep ovrOwnedByUs as-is (false when upgrading Gorilla Tag's own session)
                        try { UnityEngine.Debug.Log("[QuestFullBodyTracker] Upgraded OVR body tracking from UpperBody to FullBody (84-joint Generative Legs)"); } catch { }
                        object retryBox = Activator.CreateInstance(ovrBodyStateType);
                        object[] retryArgs = { ovrStepRender, ovrJointSetFullBody, retryBox };
                        if ((bool)ovrGetBodyState4.Invoke(null, retryArgs) && retryArgs[2] != null)
                        {
                            float retryConf = ovrStateConfidence != null ? Convert.ToSingle(ovrStateConfidence.GetValue(retryArgs[2])) : 1f;
                            Array retryJoints = ovrStateJointLocations.GetValue(retryArgs[2]) as Array;
                            if (retryConf > 0.05f && retryJoints != null && retryJoints.Length >= 84 && ParseOvrJointArray(retryJoints, out sample))
                                return true;
                        }
                    }
                    else if (ovrJointSetUpperBody != null)
                    {
                        // Roll back so Gorilla Tag's native UpperBody tracking is never left stopped
                        try
                        {
                            if ((bool)ovrStartBody2.Invoke(null, new[] { ovrJointSetUpperBody }))
                            {
                                ovrStarted = true;
                                try { UnityEngine.Debug.LogWarning("[QuestFullBodyTracker] FullBody upgrade unavailable; restored Gorilla Tag native UpperBody tracking"); } catch { }
                            }
                        }
                        catch { }
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool ParseOvrJointArray(Array joints, out RawBodySample sample)
        {
            sample = default;
            if (joints == null || joints.Length < 84) return false;

            if (!ReadOvrJoint(joints, OVR_BONE_HIPS, out Vector3 hipPos, out Quaternion hipRot)) return false;

            // Left foot fallbacks: LeftFootAnkle (73) -> LeftFootAnkleTwist (72) -> LeftFootBall (76)
            Vector3 lAnklePos; Quaternion lAnkleRot;
            if (!ReadOvrJoint(joints, OVR_BONE_L_FOOT_ANKLE, out lAnklePos, out lAnkleRot) &&
                !ReadOvrJoint(joints, 72, out lAnklePos, out lAnkleRot) &&
                !ReadOvrJoint(joints, OVR_BONE_L_FOOT_BALL, out lAnklePos, out lAnkleRot))
                return false;

            // Right foot fallbacks: RightFootAnkle (80) -> RightFootAnkleTwist (79) -> RightFootBall (83)
            Vector3 rAnklePos; Quaternion rAnkleRot;
            if (!ReadOvrJoint(joints, OVR_BONE_R_FOOT_ANKLE, out rAnklePos, out rAnkleRot) &&
                !ReadOvrJoint(joints, 79, out rAnklePos, out rAnkleRot) &&
                !ReadOvrJoint(joints, OVR_BONE_R_FOOT_BALL, out rAnklePos, out rAnkleRot))
                return false;

            if (!ReadOvrJoint(joints, OVR_BONE_HEAD, out Vector3 headPos, out Quaternion headRot))
            {
                headPos = hipPos + Vector3.up * 0.65f;
                headRot = Quaternion.identity;
            }

            bool hasLKnee = ReadOvrJoint(joints, OVR_BONE_L_LOWER_LEG, out Vector3 lKneePos, out _);
            bool hasRKnee = ReadOvrJoint(joints, OVR_BONE_R_LOWER_LEG, out Vector3 rKneePos, out _);
            bool hasLBall = ReadOvrJoint(joints, OVR_BONE_L_FOOT_BALL, out Vector3 lBallPos, out _);
            bool hasRBall = ReadOvrJoint(joints, OVR_BONE_R_FOOT_BALL, out Vector3 rBallPos, out _);
            bool hasChest = ReadOvrJoint(joints, OVR_BONE_CHEST, out _, out Quaternion chestRot);
            bool hasLElbow = ReadOvrJoint(joints, OVR_BONE_L_ARM_LOWER, out Vector3 lElbowPos, out _);
            bool hasRElbow = ReadOvrJoint(joints, OVR_BONE_R_ARM_LOWER, out Vector3 rElbowPos, out _);

            Vector3 lHint = hasLBall ? (lBallPos - lAnklePos) : Vector3.zero;
            Vector3 rHint = hasRBall ? (rBallPos - rAnklePos) : Vector3.zero;

            // Snapshot OVR joints for T-Pose body height calibration
            lastScannedTrackers.Clear();
            lastScannedHeadPos = headPos;
            lastScannedHeadRot = headRot;
            lastScannedSource = "OVR FullBody";
            lastScannedTrackers.Add(new NamedTracker { Index = 1, Id = "ovr_hip", Key = "waist hip", Pos = hipPos, Rot = hipRot });
            lastScannedTrackers.Add(new NamedTracker { Index = 2, Id = "ovr_lfoot", Key = "left_foot", Pos = lAnklePos, Rot = lAnkleRot });
            lastScannedTrackers.Add(new NamedTracker { Index = 3, Id = "ovr_rfoot", Key = "right_foot", Pos = rAnklePos, Rot = rAnkleRot });
            if (hasLKnee) lastScannedTrackers.Add(new NamedTracker { Index = 4, Id = "ovr_lknee", Key = "left_knee", Pos = lKneePos, Rot = Quaternion.identity });
            if (hasRKnee) lastScannedTrackers.Add(new NamedTracker { Index = 5, Id = "ovr_rknee", Key = "right_knee", Pos = rKneePos, Rot = Quaternion.identity });
            if (hasChest) lastScannedTrackers.Add(new NamedTracker { Index = 6, Id = "ovr_chest", Key = "chest", Pos = Vector3.Lerp(hipPos, headPos, 0.55f), Rot = chestRot });
            if (hasLElbow) lastScannedTrackers.Add(new NamedTracker { Index = 7, Id = "ovr_lelbow", Key = "left_elbow", Pos = lElbowPos, Rot = Quaternion.identity });
            if (hasRElbow) lastScannedTrackers.Add(new NamedTracker { Index = 8, Id = "ovr_relbow", Key = "right_elbow", Pos = rElbowPos, Rot = Quaternion.identity });
            lastScanSeq++;

            sample = new RawBodySample
            {
                Source = "OVR FullBody",
                HeadPos = headPos,
                HeadRot = headRot,
                HipPos = hipPos,
                HipRot = hipRot,
                LFootPos = lAnklePos,
                LFootRot = lAnkleRot,
                LFootFwdHint = lHint,
                HasLFootFwdHint = lHint.sqrMagnitude > 0.0004f,
                RFootPos = rAnklePos,
                RFootRot = rAnkleRot,
                RFootFwdHint = rHint,
                HasRFootFwdHint = rHint.sqrMagnitude > 0.0004f,
                HasKnees = hasLKnee && hasRKnee,
                LKneePos = lKneePos,
                RKneePos = rKneePos,
                HasChest = hasChest,
                ChestRot = chestRot,
                HasElbows = hasLElbow && hasRElbow,
                LElbowPos = lElbowPos,
                RElbowPos = rElbowPos
            };
            return true;
        }

        private static bool ReadOvrJoint(Array joints, int index, out Vector3 unityPos, out Quaternion unityRot)
        {
            unityPos = Vector3.zero;
            unityRot = Quaternion.identity;
            if (index < 0 || index >= joints.Length) return false;
            object loc = joints.GetValue(index);
            if (loc == null) return false;
            ulong flags = Convert.ToUInt64(ovrLocFlags.GetValue(loc));
            // OVRPlugin.SpaceLocationFlags: OrientationValid=1, PositionValid=2, OrientationTracked=4, PositionTracked=8
            // Meta AI Generative Legs (joints 70..83) are AI-inferred so tracked bits (4/8) are 0; require PositionValid (2).
            if ((flags & 2UL) == 0UL) return false;

            object pose = ovrLocPose.GetValue(loc);
            object pos = ovrPosePos.GetValue(pose);

            float px = Convert.ToSingle(ovrVecX.GetValue(pos));
            float py = Convert.ToSingle(ovrVecY.GetValue(pos));
            float pz = Convert.ToSingle(ovrVecZ.GetValue(pos));

            // Right-handed OVR -> Left-handed Unity
            unityPos = new Vector3(px, py, -pz);
            if ((flags & 1UL) != 0UL)
            {
                object ori = ovrPoseOri.GetValue(pose);
                float qx = Convert.ToSingle(ovrQuatX.GetValue(ori));
                float qy = Convert.ToSingle(ovrQuatY.GetValue(ori));
                float qz = Convert.ToSingle(ovrQuatZ.GetValue(ori));
                float qw = Convert.ToSingle(ovrQuatW.GetValue(ori));
                unityRot = new Quaternion(-qx, -qy, qz, qw);
                if (Quaternion.Dot(unityRot, unityRot) < 0.0001f) unityRot = Quaternion.identity;
                else unityRot.Normalize();
            }
            else
            {
                unityRot = Quaternion.identity;
            }
            return true;
        }

        private static bool IsGameUsingOvrBody()
        {
            try
            {
                if (ovrBodyInstanceCountField != null && Convert.ToInt32(ovrBodyInstanceCountField.GetValue(null)) > 0)
                    return true;
            }
            catch { }
            try
            {
                var ik = VRRig.LocalRig != null ? VRRig.LocalRig.myIk : null;
                if (ik != null)
                {
                    if (ik.usingUpdatedIK || ik.canUseUpdatedIK)
                        return true;
                    var skelField = ik.GetType().GetField("skeleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    var skelComp = skelField?.GetValue(ik) as Component;
                    if (skelComp != null && skelComp.gameObject != null && skelComp.gameObject.activeSelf)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void StopOvr()
        {
            bool gameUsesOvr = IsGameUsingOvrBody();
            if (!ovrOwnedByUs || gameUsesOvr)
            {
                // Never kill Gorilla Tag's own OVRBody tracking session; restore it if somehow stopped
                if (gameUsesOvr && ovrGetEnabled != null && ovrStartBody2 != null && ovrJointSetUpperBody != null)
                {
                    try
                    {
                        bool stillOn = (bool)ovrGetEnabled.Invoke(null, null);
                        if (!stillOn)
                            ovrStartBody2.Invoke(null, new[] { ovrJointSetUpperBody });
                    }
                    catch { }
                }
                ovrStarted = false;
                ovrOwnedByUs = false;
                return;
            }
            if (!ovrStarted || ovrStopBody == null)
            {
                ovrStarted = false;
                ovrOwnedByUs = false;
                return;
            }
            ovrStarted = false;
            ovrOwnedByUs = false;
            try { ovrStopBody.Invoke(null, null); } catch { }
        }

        // =====================================================================
        // Backend 2: Virtual Desktop / SteamVR / ALVR / SlimeVR (OpenVR)
        // =====================================================================
        private static void EnsureOpenVrReflected()
        {
            if (svrReflectTried) return;
            svrReflectTried = true;
            try
            {
                Type openVrType = FindLoadedType("Valve.VR.OpenVR");
                if (openVrType == null)
                {
                    try { Assembly.Load("Unity.XR.OpenVR"); } catch { }
                    try { Assembly.Load("SteamVR"); } catch { }
                    openVrType = FindLoadedType("Valve.VR.OpenVR");
                }
                Type cvrSysType = FindLoadedType("Valve.VR.CVRSystem");
                Type originEnum = FindLoadedType("Valve.VR.ETrackingUniverseOrigin");
                Type classEnum = FindLoadedType("Valve.VR.ETrackedDeviceClass");
                Type propEnum = FindLoadedType("Valve.VR.ETrackedDeviceProperty");
                Type propErrEnum = FindLoadedType("Valve.VR.ETrackedPropertyError");
                svrPoseStructType = FindLoadedType("Valve.VR.TrackedDevicePose_t");
                Type matType = FindLoadedType("Valve.VR.HmdMatrix34_t");
                if (openVrType == null || cvrSysType == null || originEnum == null || classEnum == null ||
                    propEnum == null || propErrEnum == null || svrPoseStructType == null || matType == null)
                {
                    LogDiagThrottled("OpenVR reflection missing types");
                    return;
                }

                svrSystemProp = openVrType.GetProperty("System", BindingFlags.Public | BindingFlags.Static);
                svrOriginStanding = Enum.Parse(originEnum, "TrackingUniverseStanding");
                svrClassGenericTracker = (int)Enum.Parse(classEnum, "GenericTracker");
                svrPropControllerType = Enum.Parse(propEnum, "Prop_ControllerType_String");
                svrPropSerial = Enum.Parse(propEnum, "Prop_SerialNumber_String");
                svrPropModel = Enum.Parse(propEnum, "Prop_ModelNumber_String");
                try { svrPropRegisteredDeviceType = Enum.Parse(propEnum, "Prop_RegisteredDeviceType_String"); } catch { svrPropRegisteredDeviceType = null; }
                try { svrPropRenderModel = Enum.Parse(propEnum, "Prop_RenderModelName_String"); } catch { svrPropRenderModel = null; }
                try { svrPropTrackingSystemName = Enum.Parse(propEnum, "Prop_TrackingSystemName_String"); } catch { svrPropTrackingSystemName = null; }
                try { svrPropExpectedControllerType = Enum.Parse(propEnum, "Prop_ExpectedControllerType_String"); } catch { svrPropExpectedControllerType = null; }
                svrPropErrDefault = Activator.CreateInstance(propErrEnum);

                // Optional OpenVR Input role lookup (maps exact SteamVR / Virtual Desktop /user/... role paths)
                try
                {
                    svrInputProp = openVrType.GetProperty("Input", BindingFlags.Public | BindingFlags.Static);
                    Type cvrInputType = FindLoadedType("Valve.VR.CVRInput");
                    svrOriginInfoType = FindLoadedType("Valve.VR.InputOriginInfo_t");
                    if (svrInputProp != null && cvrInputType != null && svrOriginInfoType != null)
                    {
                        svrGetInputSourceHandle = cvrInputType.GetMethod("GetInputSourceHandle", new[] { typeof(string), typeof(ulong).MakeByRefType() });
                        svrGetOriginTrackedDeviceInfo = cvrInputType.GetMethod("GetOriginTrackedDeviceInfo", new[] { typeof(ulong), svrOriginInfoType.MakeByRefType(), typeof(uint) });
                        svrOriginTrackedDeviceIndex = svrOriginInfoType.GetField("trackedDeviceIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        svrOriginInfoSize = (uint)Marshal.SizeOf(svrOriginInfoType);
                    }
                }
                catch { }

                svrPoseArray = Array.CreateInstance(svrPoseStructType, 64);
                svrGetPoses = cvrSysType.GetMethod("GetDeviceToAbsoluteTrackingPose", new[] { originEnum, typeof(float), svrPoseArray.GetType() });
                svrGetDeviceClass = cvrSysType.GetMethod("GetTrackedDeviceClass", new[] { typeof(uint) });
                svrIsConnected = cvrSysType.GetMethod("IsTrackedDeviceConnected", new[] { typeof(uint) });
                svrGetStringProp = cvrSysType.GetMethod("GetStringTrackedDeviceProperty", new[] { typeof(uint), propEnum, typeof(StringBuilder), typeof(uint), propErrEnum.MakeByRefType() });

                const BindingFlags IF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                svrPoseIsValid = svrPoseStructType.GetField("bPoseIsValid", IF);
                svrPoseDeviceConnected = svrPoseStructType.GetField("bDeviceIsConnected", IF);
                svrPoseMatrix = svrPoseStructType.GetField("mDeviceToAbsoluteTracking", IF);
                svrMatFields = new FieldInfo[12];
                for (int i = 0; i < 12; i++)
                    svrMatFields[i] = matType.GetField("m" + i, IF);

                svrReflectOk = svrSystemProp != null && svrGetPoses != null && svrGetDeviceClass != null &&
                               svrIsConnected != null && svrPoseIsValid != null && svrPoseMatrix != null &&
                               svrMatFields[0] != null && svrMatFields[11] != null;
            }
            catch
            {
                svrReflectOk = false;
            }
        }

        private static void BuildOpenVrInputRoleMap(Dictionary<int, string> roleByDeviceIndex)
        {
            roleByDeviceIndex.Clear();
            if (svrInputProp == null || svrGetInputSourceHandle == null || svrGetOriginTrackedDeviceInfo == null || svrOriginInfoType == null || svrOriginTrackedDeviceIndex == null)
                return;
            try
            {
                object input = svrInputProp.GetValue(null, null);
                if (input == null) return;
                for (int i = 0; i < svrInputRolePaths.Length; i++)
                {
                    string path = svrInputRolePaths[i];
                    object[] hArgs = { path, 0UL };
                    svrGetInputSourceHandle.Invoke(input, hArgs);
                    ulong handle = hArgs[1] is ulong u ? u : 0UL;
                    if (handle == 0UL) continue;

                    object infoBox = Activator.CreateInstance(svrOriginInfoType);
                    object[] iArgs = { handle, infoBox, svrOriginInfoSize };
                    object errObj = svrGetOriginTrackedDeviceInfo.Invoke(input, iArgs);
                    int errCode = errObj != null ? Convert.ToInt32(errObj) : -1;
                    if (errCode != 0 || iArgs[1] == null) continue;
                    int devIdx = Convert.ToInt32(svrOriginTrackedDeviceIndex.GetValue(iArgs[1]));
                    if (devIdx > 0 && devIdx < 64 && !roleByDeviceIndex.ContainsKey(devIdx))
                        roleByDeviceIndex[devIdx] = path;
                }
            }
            catch { }
        }

        private static bool IsVirtualDesktopString(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string low = s.ToLowerInvariant();
            return low.Contains("virtualdesktop") || low.Contains("oculus_virtualdesktop") || low.Contains("virtual desktop");
        }

        private static bool TryReadOpenVr(out RawBodySample sample)
        {
            sample = default;
            EnsureOpenVrReflected();
            if (!svrReflectOk)
                return TryReadUnityXrTrackers(out sample);

            try
            {
                object sys = svrSystemProp.GetValue(null, null);
                if (sys == null)
                {
                    LogDiagThrottled("OpenVR.System==null (trying UnityXR fallback)");
                    return TryReadUnityXrTrackers(out sample);
                }

                svrGetPoses.Invoke(sys, new[] { svrOriginStanding, 0f, svrPoseArray });

                if (!ReadOpenVrPose(0, out Vector3 headPos, out Quaternion headRot))
                {
                    LogDiagThrottled("OpenVR HMD pose invalid (trying UnityXR fallback)");
                    return TryReadUnityXrTrackers(out sample);
                }

                BuildOpenVrInputRoleMap(svrRoleByIndex);
                string hmdSys = GetOpenVrString(sys, 0, svrPropTrackingSystemName);
                string hmdModel = GetOpenVrString(sys, 0, svrPropModel);
                string hmdSerial = GetOpenVrString(sys, 0, svrPropSerial);
                bool isVd = IsVirtualDesktopString(hmdSys) || IsVirtualDesktopString(hmdModel) || IsVirtualDesktopString(hmdSerial);

                var trackers = new List<NamedTracker>(8);
                var sigSb = new StringBuilder(256);
                for (uint i = 1; i < 64; i++)
                {
                    if (!(bool)svrIsConnected.Invoke(sys, new object[] { i })) continue;
                    int cls = Convert.ToInt32(svrGetDeviceClass.Invoke(sys, new object[] { i }));
                    if (cls != svrClassGenericTracker) continue;
                    if (!ReadOpenVrPose((int)i, out Vector3 tPos, out Quaternion tRot)) continue;

                    string cType = GetOpenVrString(sys, i, svrPropControllerType);
                    string serial = GetOpenVrString(sys, i, svrPropSerial);
                    string model = GetOpenVrString(sys, i, svrPropModel);
                    string regType = GetOpenVrString(sys, i, svrPropRegisteredDeviceType);
                    string rModel = GetOpenVrString(sys, i, svrPropRenderModel);
                    string trkSys = GetOpenVrString(sys, i, svrPropTrackingSystemName);
                    string expType = GetOpenVrString(sys, i, svrPropExpectedControllerType);
                    svrRoleByIndex.TryGetValue((int)i, out string rolePath);
                    if (!isVd && (IsVirtualDesktopString(trkSys) || IsVirtualDesktopString(serial) || IsVirtualDesktopString(model) || IsVirtualDesktopString(regType)))
                        isVd = true;

                    string stableId = !string.IsNullOrWhiteSpace(serial)
                        ? serial.Trim().ToLowerInvariant()
                        : (!string.IsNullOrWhiteSpace(cType) || !string.IsNullOrWhiteSpace(regType)
                            ? (cType + "|" + model + "|" + regType).Trim().ToLowerInvariant()
                            : (cType + "|" + model + "|" + regType + "|" + i).Trim().ToLowerInvariant());
                    string combinedKey = (rolePath + " " + cType + " " + expType + " " + serial + " " + model + " " + regType + " " + rModel + " " + trkSys).ToLowerInvariant();
                    trackers.Add(new NamedTracker
                    {
                        Index = (int)i,
                        Id = stableId,
                        Key = combinedKey,
                        Pos = tPos,
                        Rot = tRot
                    });
                    sigSb.Append(i).Append(':').Append(stableId).Append('=').Append(rolePath ?? "").Append('|');
                }

                if (trackers.Count < 2)
                {
                    if (TryReadUnityXrTrackers(out sample))
                        return true;
                    LogDiagThrottled($"OpenVR trackers={trackers.Count} (need >=2)");
                    return false;
                }

                string sig = sigSb.ToString();
                if (!string.Equals(lastLoggedTrackerSig, sig, StringComparison.Ordinal))
                {
                    lastLoggedTrackerSig = sig;
                    try
                    {
                        var dump = new StringBuilder(512);
                        dump.Append($"[QuestFullBodyTracker] Discovered {trackers.Count} {(isVd ? "Virtual Desktop" : "OpenVR")} tracker(s): ");
                        for (int i = 0; i < trackers.Count; i++)
                        {
                            var tr = trackers[i];
                            svrRoleByIndex.TryGetValue(tr.Index, out string rp);
                            dump.Append($"[#{tr.Index} id='{tr.Id}' role='{rp ?? ""}' key='{tr.Key.Trim()}'] ");
                        }
                        UnityEngine.Debug.Log(dump.ToString());
                    }
                    catch { }
                }

                return ClassifyTrackersToSample(isVd ? "Virtual Desktop FBT" : "SteamVR FBT", headPos, headRot, trackers, out sample);
            }
            catch (Exception ex)
            {
                LogDiagThrottled($"OpenVR read error: {ex.Message}");
                return TryReadUnityXrTrackers(out sample);
            }
        }

        private static bool TryReadUnityXrTrackers(out RawBodySample sample)
        {
            sample = default;
            try
            {
                xrDevices.Clear();
                InputDevices.GetDevices(xrDevices);
                Vector3 headPos = Vector3.zero;
                Quaternion headRot = Quaternion.identity;
                bool hasHead = false;
                var trackers = new List<NamedTracker>(8);

                for (int i = 0; i < xrDevices.Count; i++)
                {
                    InputDevice dev = xrDevices[i];
                    if (!dev.isValid) continue;
                    InputDeviceCharacteristics ch = dev.characteristics;

                    if ((ch & InputDeviceCharacteristics.HeadMounted) != 0)
                    {
                        if (dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 hp) &&
                            dev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion hr))
                        {
                            headPos = hp;
                            headRot = SanitizeQuat(hr);
                            hasHead = true;
                        }
                        continue;
                    }

                    bool isTracker = (ch & InputDeviceCharacteristics.TrackedDevice) != 0 &&
                                     (ch & (InputDeviceCharacteristics.HeadMounted | InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.TrackingReference)) == 0;
                    if (!isTracker) continue;

                    if (!dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 tp) ||
                        !dev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion tr))
                        continue;

                    string name = dev.name ?? "";
                    string mfg = "";
                    try { mfg = dev.manufacturer ?? ""; } catch { }
                    string serial = "";
                    try { serial = dev.serialNumber ?? ""; } catch { }
                    string id = !string.IsNullOrWhiteSpace(serial)
                        ? serial.Trim().ToLowerInvariant()
                        : (!string.IsNullOrWhiteSpace(name) ? name.Trim().ToLowerInvariant() : ("xr_" + i));
                    trackers.Add(new NamedTracker
                    {
                        Index = i,
                        Id = id,
                        Key = (name + " " + mfg + " " + serial).ToLowerInvariant(),
                        Pos = tp,
                        Rot = SanitizeQuat(tr)
                    });
                }

                if (trackers.Count < 2) return false;
                bool isVdXr = false;
                for (int i = 0; i < trackers.Count; i++)
                {
                    if (IsVirtualDesktopString(trackers[i].Key)) { isVdXr = true; break; }
                }
                if (!hasHead)
                {
                    Transform gh = ResolveGameHeadTransform();
                    if (gh != null)
                    {
                        headPos = gh.position;
                        headRot = gh.rotation;
                    }
                }
                return ClassifyTrackersToSample(isVdXr ? "Virtual Desktop FBT" : "UnityXR FBT", headPos, headRot, trackers, out sample);
            }
            catch
            {
                return false;
            }
        }

        private static string GetOpenVrString(object sys, uint idx, object prop)
        {
            if (svrGetStringProp == null || prop == null || svrPropErrDefault == null) return "";
            try
            {
                svrSb.Clear();
                object[] args = { idx, prop, svrSb, (uint)svrSb.Capacity, svrPropErrDefault };
                svrGetStringProp.Invoke(sys, args);
                return svrSb.ToString();
            }
            catch { return ""; }
        }

        private static bool ReadOpenVrPose(int index, out Vector3 unityPos, out Quaternion unityRot)
        {
            unityPos = Vector3.zero;
            unityRot = Quaternion.identity;
            object poseObj = svrPoseArray.GetValue(index);
            if (poseObj == null) return false;
            if (svrPoseDeviceConnected != null && !(bool)svrPoseDeviceConnected.GetValue(poseObj)) return false;
            if (!(bool)svrPoseIsValid.GetValue(poseObj)) return false;
            object mat = svrPoseMatrix.GetValue(poseObj);

            float m0 = Convert.ToSingle(svrMatFields[0].GetValue(mat));
            float m1 = Convert.ToSingle(svrMatFields[1].GetValue(mat));
            float m2 = Convert.ToSingle(svrMatFields[2].GetValue(mat));
            float m3 = Convert.ToSingle(svrMatFields[3].GetValue(mat));
            float m4 = Convert.ToSingle(svrMatFields[4].GetValue(mat));
            float m5 = Convert.ToSingle(svrMatFields[5].GetValue(mat));
            float m6 = Convert.ToSingle(svrMatFields[6].GetValue(mat));
            float m7 = Convert.ToSingle(svrMatFields[7].GetValue(mat));
            float m8 = Convert.ToSingle(svrMatFields[8].GetValue(mat));
            float m9 = Convert.ToSingle(svrMatFields[9].GetValue(mat));
            float m10 = Convert.ToSingle(svrMatFields[10].GetValue(mat));
            float m11 = Convert.ToSingle(svrMatFields[11].GetValue(mat));

            // SteamVR right-handed matrix -> Unity left-handed position & singularity-free rotation
            unityPos = new Vector3(m3, m7, -m11);

            Vector3 upU = new Vector3(m1, m5, -m9);
            Vector3 fwdU = new Vector3(-m2, -m6, m10);
            if (upU.sqrMagnitude > 0.0001f && fwdU.sqrMagnitude > 0.0001f)
                unityRot = Quaternion.LookRotation(fwdU.normalized, upU.normalized);
            else
                unityRot = Quaternion.identity;
            return true;
        }

        // =====================================================================
        // Backend 3: Local OSC UDP Receiver (127.0.0.1:9000)
        // =====================================================================
        private static void EnsureOscRunning()
        {
            if (oscRunning) return;
            try
            {
                oscBindError = null;
                oscClient = new UdpClient(new IPEndPoint(IPAddress.Loopback, 9000));
                oscClient.Client.ReceiveTimeout = 250;
                oscRunning = true;
                oscThread = new Thread(OscReceiveLoop) { IsBackground = true, Name = "QuestFBT_OSC" };
                oscThread.Start();
            }
            catch (Exception ex)
            {
                oscRunning = false;
                oscBindError = ex.Message;
                try { oscClient?.Close(); } catch { }
                oscClient = null;
            }
        }

        private static void StopOsc()
        {
            oscRunning = false;
            var cli = oscClient;
            var th = oscThread;
            oscClient = null;
            oscThread = null;
            try { cli?.Close(); } catch { }
            try { if (th != null && th.IsAlive) th.Join(200); } catch { }
            lock (oscLock) { oscTrackers.Clear(); }
        }

        private static void OscReceiveLoop()
        {
            var localClient = oscClient;
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (oscRunning && localClient != null && oscClient == localClient)
            {
                try
                {
                    byte[] data = localClient.Receive(ref remote);
                    if (data != null && data.Length >= 20)
                        ParseOscPacket(data, 0, data.Length);
                }
                catch (SocketException)
                {
                    if (!oscRunning || oscClient != localClient) break;
                }
                catch
                {
                    if (!oscRunning || oscClient != localClient) break;
                }
            }
        }

        private static void ParseOscPacket(byte[] data, int offset, int length)
        {
            int end = offset + length;
            if (length < 16) return;
            string addr = ReadOscString(data, ref offset, end);
            if (string.IsNullOrEmpty(addr)) return;

            if (addr == "#bundle")
            {
                offset += 8; // timetag
                while (offset + 4 <= end)
                {
                    int elemLen = ReadBigEndianInt32(data, offset);
                    offset += 4;
                    if (elemLen <= 0 || offset + elemLen > end) break;
                    ParseOscPacket(data, offset, elemLen);
                    offset += elemLen;
                }
                return;
            }

            if (!addr.StartsWith("/tracking/trackers/", StringComparison.OrdinalIgnoreCase)) return;
            string rest = addr.Substring("/tracking/trackers/".Length);
            int slash = rest.IndexOf('/');
            if (slash <= 0 || slash + 1 >= rest.Length) return;
            string id = rest.Substring(0, slash);
            string kind = rest.Substring(slash + 1);
            bool isPos = kind.Equals("position", StringComparison.OrdinalIgnoreCase);
            bool isRot = kind.Equals("rotation", StringComparison.OrdinalIgnoreCase);
            if (!isPos && !isRot) return;

            string tags = ReadOscString(data, ref offset, end);
            if (tags == null || !tags.StartsWith(",fff", StringComparison.Ordinal)) return;
            if (offset + 12 > end) return;

            float x = ReadBigEndianFloat(data, offset);
            float y = ReadBigEndianFloat(data, offset + 4);
            float z = ReadBigEndianFloat(data, offset + 8);
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z)) return;

            float now = (float)DateTime.UtcNow.TimeOfDay.TotalSeconds;
            lock (oscLock)
            {
                if (!oscTrackers.TryGetValue(id, out var entry))
                {
                    entry = new OscTrackerEntry();
                    oscTrackers[id] = entry;
                }
                if (isPos)
                {
                    entry.Pos = new Vector3(x, y, z);
                    entry.HasPos = true;
                    entry.LastPosAt = now;
                }
                else
                {
                    entry.Rot = Quaternion.Euler(x, y, z);
                    entry.HasRot = true;
                    entry.LastRotAt = now;
                }
            }
        }

        private static bool TryReadOsc(out RawBodySample sample)
        {
            sample = default;
            float now = (float)DateTime.UtcNow.TimeOfDay.TotalSeconds;
            Vector3 headPos = Vector3.zero;
            Quaternion headRot = Quaternion.identity;
            bool hasHead = false;
            var list = new List<NamedTracker>(8);

            lock (oscLock)
            {
                foreach (var kv in oscTrackers)
                {
                    var e = kv.Value;
                    if (!e.HasPos) continue;
                    float age = now - e.LastPosAt;
                    if (age < 0f) age += 86400f;
                    if (age > 1.5f) continue;

                    if (kv.Key.Equals("head", StringComparison.OrdinalIgnoreCase))
                    {
                        headPos = e.Pos;
                        headRot = e.HasRot ? e.Rot : Quaternion.identity;
                        hasHead = true;
                        continue;
                    }
                    list.Add(new NamedTracker
                    {
                        Index = list.Count + 1,
                        Id = "osc_" + kv.Key.ToLowerInvariant(),
                        Key = kv.Key.ToLowerInvariant(),
                        Pos = e.Pos,
                        Rot = e.HasRot ? e.Rot : Quaternion.identity
                    });
                }
            }

            if (list.Count < 2) return false;
            if (!hasHead)
            {
                Transform gh = ResolveGameHeadTransform();
                if (gh != null)
                {
                    headPos = gh.position;
                    headRot = gh.rotation;
                }
            }
            return ClassifyTrackersToSample("OSC FBT", headPos, headRot, list, out sample);
        }

        private static bool ClassifyTrackersToSample(string source, Vector3 headPos, Quaternion headRot, List<NamedTracker> trackers, out RawBodySample sample)
        {
            sample = default;
            // Snapshot live tracker list for T-Pose scanning
            lastScannedTrackers.Clear();
            lastScannedTrackers.AddRange(trackers);
            lastScannedHeadPos = headPos;
            lastScannedHeadRot = headRot;
            lastScannedSource = source;
            lastScanSeq++;

            bool hasHip = false, hasLF = false, hasRF = false, hasLK = false, hasRK = false;
            bool hasChest = false, hasLEl = false, hasREl = false;
            NamedTracker hip = default, lf = default, rf = default, lk = default, rk = default;
            NamedTracker chest = default, lel = default, rel = default;
            var unassigned = new List<NamedTracker>(trackers.Count);

            for (int i = 0; i < trackers.Count; i++)
            {
                var t = trackers[i];
                string tid = t.Id ?? "";
                // Priority 1: exact saved T-Pose tracker ID bindings (only within matching backend family)
                bool allowSavedIds = HasSavedCalibration &&
                    (string.IsNullOrEmpty(SavedSourceName) || string.Equals(GetBackendFamily(SavedSourceName), GetBackendFamily(source), StringComparison.Ordinal));
                if (allowSavedIds && !string.IsNullOrEmpty(tid))
                {
                    if (!hasHip && !string.IsNullOrEmpty(savedHipId) && string.Equals(tid, savedHipId, StringComparison.OrdinalIgnoreCase)) { hip = t; hasHip = true; continue; }
                    if (!hasLF && !string.IsNullOrEmpty(savedLFootId) && string.Equals(tid, savedLFootId, StringComparison.OrdinalIgnoreCase)) { lf = t; hasLF = true; continue; }
                    if (!hasRF && !string.IsNullOrEmpty(savedRFootId) && string.Equals(tid, savedRFootId, StringComparison.OrdinalIgnoreCase)) { rf = t; hasRF = true; continue; }
                    if (!hasLK && !string.IsNullOrEmpty(savedLKneeId) && string.Equals(tid, savedLKneeId, StringComparison.OrdinalIgnoreCase)) { lk = t; hasLK = true; continue; }
                    if (!hasRK && !string.IsNullOrEmpty(savedRKneeId) && string.Equals(tid, savedRKneeId, StringComparison.OrdinalIgnoreCase)) { rk = t; hasRK = true; continue; }
                    if (!hasChest && !string.IsNullOrEmpty(savedChestId) && string.Equals(tid, savedChestId, StringComparison.OrdinalIgnoreCase)) { chest = t; hasChest = true; continue; }
                    if (!hasLEl && !string.IsNullOrEmpty(savedLElbowId) && string.Equals(tid, savedLElbowId, StringComparison.OrdinalIgnoreCase)) { lel = t; hasLEl = true; continue; }
                    if (!hasREl && !string.IsNullOrEmpty(savedRElbowId) && string.Equals(tid, savedRElbowId, StringComparison.OrdinalIgnoreCase)) { rel = t; hasREl = true; continue; }
                }

                string k = t.Key ?? "";
                if (k.Contains("shoulder"))
                {
                    continue;
                }
                if (!hasChest && (k.Contains("chest") || k.Contains("torso") || k.Contains("spine") || k.Contains("/user/chest")))
                {
                    chest = t; hasChest = true;
                }
                else if (!hasLEl && (k.Contains("left_elbow") || k.Contains("leftelbow") || k.Contains("lelbow") || k.Contains("elbow_l") || k.Contains("elbow_left") || k.Contains("/user/elbow/left")))
                {
                    lel = t; hasLEl = true;
                }
                else if (!hasREl && (k.Contains("right_elbow") || k.Contains("rightelbow") || k.Contains("relbow") || k.Contains("elbow_r") || k.Contains("elbow_right") || k.Contains("/user/elbow/right")))
                {
                    rel = t; hasREl = true;
                }
                else if (!hasHip && (k.Contains("waist") || k.Contains("hip") || k.Contains("pelvis") || k.Contains("/user/waist") || k == "1"))
                {
                    hip = t; hasHip = true;
                }
                else if (!hasLF && (k.Contains("left_foot") || k.Contains("leftfoot") || k.Contains("lfoot") || k.Contains("foot_l") || k.Contains("foot_left") || k.Contains("left_ankle") || k.Contains("/user/foot/left") || k == "2"))
                {
                    lf = t; hasLF = true;
                }
                else if (!hasRF && (k.Contains("right_foot") || k.Contains("rightfoot") || k.Contains("rfoot") || k.Contains("foot_r") || k.Contains("foot_right") || k.Contains("right_ankle") || k.Contains("/user/foot/right") || k == "3"))
                {
                    rf = t; hasRF = true;
                }
                else if (!hasLK && (k.Contains("left_knee") || k.Contains("leftknee") || k.Contains("lknee") || k.Contains("knee_l") || k.Contains("knee_left") || k.Contains("/user/knee/left") || k == "4"))
                {
                    lk = t; hasLK = true;
                }
                else if (!hasRK && (k.Contains("right_knee") || k.Contains("rightknee") || k.Contains("rknee") || k.Contains("knee_r") || k.Contains("knee_right") || k.Contains("/user/knee/right") || k == "5"))
                {
                    rk = t; hasRK = true;
                }
                else
                {
                    unassigned.Add(t);
                }
            }

            // Geometric fallback when trackers don't publish standard role strings
            if ((!hasLF || !hasRF) && unassigned.Count >= 2)
            {
                unassigned.Sort((a, b) => a.Pos.y.CompareTo(b.Pos.y));
                Vector3 headRight = Vector3.ProjectOnPlane(headRot * Vector3.right, Vector3.up);
                if (headRight.sqrMagnitude < 0.001f) headRight = Vector3.right;
                headRight.Normalize();

                if (!hasLF && !hasRF)
                {
                    NamedTracker a = unassigned[0];
                    NamedTracker b = unassigned[1];
                    unassigned.RemoveRange(0, 2);
                    if (Vector3.Dot(a.Pos - headPos, headRight) <= Vector3.Dot(b.Pos - headPos, headRight))
                    { lf = a; rf = b; }
                    else
                    { lf = b; rf = a; }
                    hasLF = hasRF = true;
                }
                if (!hasHip && unassigned.Count > 0)
                {
                    NamedTracker cand = unassigned[unassigned.Count - 1];
                    if (cand.Pos.y > headPos.y - 1.05f)
                    {
                        hip = cand;
                        hasHip = true;
                    }
                }
            }

            if (!hasLF || !hasRF) return false;
            if (!hasHip)
            {
                // Synthesize hips between head and feet when only 2 foot trackers are present
                Vector3 feetMid = (lf.Pos + rf.Pos) * 0.5f;
                Vector3 headFwd = Vector3.ProjectOnPlane(headRot * Vector3.forward, Vector3.up);
                if (headFwd.sqrMagnitude < 0.001f) headFwd = Vector3.forward;
                hip = new NamedTracker
                {
                    Pos = new Vector3(Mathf.Lerp(headPos.x, feetMid.x, 0.35f), Mathf.Lerp(headPos.y, feetMid.y, 0.48f), Mathf.Lerp(headPos.z, feetMid.z, 0.35f)),
                    Rot = Quaternion.LookRotation(headFwd.normalized, Vector3.up)
                };
            }

            sample = new RawBodySample
            {
                Source = source,
                HeadPos = headPos,
                HeadRot = headRot,
                HipPos = hip.Pos,
                HipRot = hip.Rot,
                LFootPos = lf.Pos,
                LFootRot = lf.Rot,
                RFootPos = rf.Pos,
                RFootRot = rf.Rot,
                HasKnees = hasLK && hasRK,
                LKneePos = lk.Pos,
                RKneePos = rk.Pos,
                HasChest = hasChest,
                ChestRot = chest.Rot,
                HasElbows = hasLEl && hasREl,
                LElbowPos = lel.Pos,
                RElbowPos = rel.Pos
            };
            return true;
        }

        private static Type FindLoadedType(string fullName)
        {
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                try
                {
                    var t = asms[i].GetType(fullName, false);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        private static string ReadOscString(byte[] data, ref int offset, int end)
        {
            int start = offset;
            while (offset < end && data[offset] != 0) offset++;
            if (offset >= end) return null;
            string s = Encoding.ASCII.GetString(data, start, offset - start);
            offset = (offset + 4) & ~3;
            return s;
        }

        private static int ReadBigEndianInt32(byte[] d, int i) =>
            (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];

        private static float ReadBigEndianFloat(byte[] d, int i)
        {
            byte[] b = { d[i + 3], d[i + 2], d[i + 1], d[i] };
            return BitConverter.ToSingle(b, 0);
        }

        private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}
