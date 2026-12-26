using System;
using System.Collections.Generic;
using UnityEngine;

namespace YellowBotMenu
{
    public sealed partial class BotBridgeClient : IDisposable
    {
        public static readonly string[] GiantHandSideLabels =
        {
            "Right Hand", "Left Hand", "Dual Both Hands"
        };

        public static readonly string[] BotScaleOrchestraLabels =
        {
            "Off", "Match My Size", "Inverted", "Small-to-Giant Cascade"
        };

        public static readonly string[] LocalGravityModeLabels =
        {
            "Normal", "Low-G Float (0.35x)", "Zero-G Hover", "Radial Planet Pulse"
        };

        public static readonly string[] LocalSlipModeLabels =
        {
            "Normal", "Max-Slip Ice Skating", "Super-Sticky Climb"
        };

        public sealed class ScannedSizePreset
        {
            public string Name;
            public int LayerMask;
            public float MinScale;
            public float MaxScale;
        }

        // Giant Hand Controls (#2 + Mode 109)
        public int GiantHandSide = 0; // 0=Right, 1=Left, 2=Dual
        public float GiantHandScale = 1.0f; // 0.5..2.5
        public float GiantHandHeight = 2.4f; // 0.5..6.0

        // All-Map SizeChanger Scanner (#1)
        public readonly List<ScannedSizePreset> ScannedSizePresets = new List<ScannedSizePreset>();
        public int ScannedSizePresetIndex = 0;
        public bool LocalScannedSizeEnabled = false;
        public bool BotScannedSizeEnabled = false;
        private float lastScannedSizeApplyAt = -10f;

        // Size-Reactive Movement (#3)
        public bool SizeReactiveMovement = false;
        private bool hasOrigJumpVals = false;
        private float origMaxJumpSpeed = 6.5f;
        private float origJumpMultiplier = 1.1f;

        // Owner-Only Bot Scale Orchestra (#4)
        public int BotScaleOrchestraMode = 0;

        // Zero-G Float & Radial Planet Gravity (#6)
        public int LocalGravityMode = 0;
        private float lastRadialPulseAt = -10f;

        // Max-Slip Ice Skating & Super-Sticky Climb (#8)
        public int LocalSlipMode = 0;
        private bool hasOrigSlipVals = false;
        private float origDefaultSlideFactor = 0.03f;
        private float origSlideControl = 0.00425f;

        // Rig Cosmetics & Toy Modifiers (#13, #14, #15, #16)
        public bool BubbleGumLoop = false;
        public bool HandEffectsStickyLoop = false;
        public bool ParachuteBalloonLoop = false;
        public bool PropHuntMirrorLoop = false;
        private float lastBubbleGumAt = -10f;
        private float lastHandFxStickyAt = -10f;
        private float lastParachuteBalloonAt = -10f;
        private float lastPropHuntMirrorAt = -10f;

        public string GetActiveScannedSizeLabel()
        {
            if (ScannedSizePresets.Count == 0) return "None (Tap Scan)";
            int idx = Mathf.Clamp(ScannedSizePresetIndex, 0, ScannedSizePresets.Count - 1);
            var p = ScannedSizePresets[idx];
            return $"{p.Name} (Mask {p.LayerMask}, {p.MinScale:0.00}x-{p.MaxScale:0.00}x)";
        }

        public int GetActiveScannedSizeMask()
        {
            if (ScannedSizePresets.Count == 0) return 0;
            int idx = Mathf.Clamp(ScannedSizePresetIndex, 0, ScannedSizePresets.Count - 1);
            return ScannedSizePresets[idx].LayerMask;
        }

        private float SampleVrFingerCurl(bool isLeft, int channel)
        {
            try
            {
                var p = ControllerInputPoller.instance;
                if (p == null) return 0f;
                if (isLeft)
                {
                    if (channel == 0) return Mathf.Clamp01(p.leftControllerIndexFloat);
                    if (channel == 1) return Mathf.Clamp01(p.leftControllerGripFloat);
                    bool t = p.leftControllerPrimaryButton || p.leftControllerSecondaryButton ||
                             p.leftControllerPrimaryButtonTouch || p.leftControllerSecondaryButtonTouch;
                    return t ? 1f : 0f;
                }
                else
                {
                    if (channel == 0) return Mathf.Clamp01(p.rightControllerIndexFloat);
                    if (channel == 1) return Mathf.Clamp01(p.rightControllerGripFloat);
                    bool t = p.rightControllerPrimaryButton || p.rightControllerSecondaryButton ||
                             p.rightControllerPrimaryButtonTouch || p.rightControllerSecondaryButtonTouch;
                    return t ? 1f : 0f;
                }
            }
            catch { return 0f; }
        }

        // #1 All-Map SizeChanger Scanner
        public void ScanMapSizeChangers()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            ScannedSizePresets.Clear();
            var seenMasks = new HashSet<int>();
            try
            {
                var scs = WsFindObjects("SizeChanger", 0.1f);
                for (int i = 0; i < scs.Length; i++)
                {
                    var c = scs[i] as Component;
                    if (c == null) continue;
                    int mask = 0;
                    if (WsGetMember(c, "SizeLayerMask") is int m) mask = m;
                    if (mask <= 0)
                    {
                        bool a = WsGetMember(c, "affectLayerA") is bool ba && ba;
                        bool b = WsGetMember(c, "affectLayerB") is bool bb && bb;
                        bool cc = WsGetMember(c, "affectLayerC") is bool bc && bc;
                        bool d = WsGetMember(c, "affectLayerD") is bool bd && bd;
                        if (a) mask |= 1;
                        if (b) mask |= 2;
                        if (cc) mask |= 4;
                        if (d) mask |= 8;
                    }
                    if (mask <= 0 || !seenMasks.Add(mask)) continue;
                    float minS = WsGetMember(c, "minScale") is float mn ? mn : 0.25f;
                    float maxS = WsGetMember(c, "maxScale") is float mx ? mx : 1.0f;
                    ScannedSizePresets.Add(new ScannedSizePreset
                    {
                        Name = c.gameObject != null ? c.gameObject.name : $"SizeChanger_{i}",
                        LayerMask = mask,
                        MinScale = minS,
                        MaxScale = maxS
                    });
                }
                var nsv = WsFindObjects("NativeSizeVolume", 0.1f);
                for (int i = 0; i < nsv.Length; i++)
                {
                    var c = nsv[i] as Component;
                    if (c == null) continue;
                    object settings = WsGetMember(c, "settings");
                    float targetS = settings != null && WsGetMember(settings, "WorldScale") is float ws ? ws : 1.0f;
                    int mask = 1;
                    if (seenMasks.Add(1000 + i))
                    {
                        ScannedSizePresets.Add(new ScannedSizePreset
                        {
                            Name = c.gameObject != null ? c.gameObject.name : $"NativeVol_{i}",
                            LayerMask = mask,
                            MinScale = targetS,
                            MaxScale = targetS
                        });
                    }
                }
            }
            catch { }
            ScannedSizePresetIndex = 0;
            StatusMessage = ScannedSizePresets.Count > 0
                ? $"Found {ScannedSizePresets.Count} map SizeChanger mask(s)"
                : "No SizeChanger objects found in loaded map";
        }

        public void CycleScannedSizePreset()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            if (ScannedSizePresets.Count == 0) ScanMapSizeChangers();
            if (ScannedSizePresets.Count == 0) return;
            ScannedSizePresetIndex = (ScannedSizePresetIndex + 1) % ScannedSizePresets.Count;
            if (LocalScannedSizeEnabled) ApplyLocalScannedSizeMask(GetActiveScannedSizeMask());
            PushStateImmediate();
            StatusMessage = $"SizeChanger -> {GetActiveScannedSizeLabel()}";
        }

        private void ApplyLocalScannedSizeMask(int mask)
        {
            if (mask <= 0) return;
            try
            {
                var gt = WsFindType("GorillaTagger");
                object inst = gt != null ? WsProp(gt, "Instance")?.GetValue(null, null) : null;
                object offlineRig = inst != null ? WsGetMember(inst, "offlineVRRig") : null;
                object rs = offlineRig != null ? WsGetMember(offlineRig, "reliableState") : null;
                if (rs != null)
                {
                    WsSetMember(rs, "sizeLayerMask", mask);
                    WsInvoke(rs, "SetIsDirty");
                }
            }
            catch { }
        }

        // #2 Giant Hand Controls
        public void SetGiantHandSide(int side)
        {
            GiantHandSide = Mathf.Clamp(side, 0, GiantHandSideLabels.Length - 1);
            PushStateImmediate();
            StatusMessage = $"Giant Hand -> {GiantHandSideLabels[GiantHandSide]}";
        }

        public void AdjustGiantHandScale(float delta)
        {
            GiantHandScale = Mathf.Clamp(GiantHandScale + delta, 0.5f, 2.5f);
            PushStateImmediate();
            StatusMessage = $"Giant Hand Scale -> {GiantHandScale:0.00}x";
        }

        public void AdjustGiantHandHeight(float delta)
        {
            GiantHandHeight = Mathf.Clamp(GiantHandHeight + delta, 0.5f, 6.0f);
            PushStateImmediate();
            StatusMessage = $"Giant Hand Height -> {GiantHandHeight:0.0}m";
        }

        // #3 Size-Reactive Movement
        public void SetSizeReactiveMovement(bool enable)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            SizeReactiveMovement = enable;
            if (!enable) RestoreJumpDefaults();
            StatusMessage = enable ? "Size-Reactive Movement ON" : "Size-Reactive Movement OFF (restored)";
        }

        private void ApplySizeReactiveMovement()
        {
            try
            {
                var gtPlayer = GetGtPlayerInstance();
                if (gtPlayer == null) return;
                if (!hasOrigJumpVals)
                {
                    if (WsGetMember(gtPlayer, "maxJumpSpeed") is float mjs) origMaxJumpSpeed = mjs;
                    if (WsGetMember(gtPlayer, "jumpMultiplier") is float jm) origJumpMultiplier = jm;
                    hasOrigJumpVals = true;
                }
                float effScale = Mathf.Clamp(GetLocalPlayerScale(), 0.25f, 3.5f);
                WsSetMember(gtPlayer, "maxJumpSpeed", origMaxJumpSpeed * Mathf.Lerp(0.75f, 1.8f, (effScale - 0.25f) / 3.25f));
                WsSetMember(gtPlayer, "jumpMultiplier", origJumpMultiplier * Mathf.Lerp(0.85f, 1.6f, (effScale - 0.25f) / 3.25f));
            }
            catch { }
        }

        private void RestoreJumpDefaults()
        {
            if (!hasOrigJumpVals) return;
            try
            {
                var gtPlayer = GetGtPlayerInstance();
                if (gtPlayer != null)
                {
                    WsSetMember(gtPlayer, "maxJumpSpeed", origMaxJumpSpeed);
                    WsSetMember(gtPlayer, "jumpMultiplier", origJumpMultiplier);
                }
            }
            catch { }
        }

        // #4 Owner-Only Bot Scale Orchestra
        public void SetBotScaleOrchestraMode(int mode)
        {
            if (!BananaConsole.IsLocalOwnerAdmin) { StatusMessage = "Owner-only feature"; return; }
            BotScaleOrchestraMode = Mathf.Clamp(mode, 0, BotScaleOrchestraLabels.Length - 1);
            PushStateImmediate();
            StatusMessage = $"Bot Scale Orchestra -> {BotScaleOrchestraLabels[BotScaleOrchestraMode]}";
        }

        // #6 Zero-G Float & Radial Planet Gravity
        public void SetLocalGravityMode(int mode)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            LocalGravityMode = Mathf.Clamp(mode, 0, LocalGravityModeLabels.Length - 1);
            StatusMessage = $"Gravity Mode -> {LocalGravityModeLabels[LocalGravityMode]}";
        }

        private void ApplyLocalGravityTick(float now)
        {
            if (LocalGravityMode <= 0) return;
            try
            {
                var gtPlayer = GetGtPlayerInstance();
                if (gtPlayer != null && WsGetMember(gtPlayer, "playerRigidBody") is Rigidbody rb)
                {
                    if (LocalGravityMode == 1)
                    {
                        rb.AddForce(-Physics.gravity * 0.65f, ForceMode.Acceleration);
                    }
                    else if (LocalGravityMode == 2)
                    {
                        rb.AddForce(-Physics.gravity * 1.0f, ForceMode.Acceleration);
                    }
                    else if (LocalGravityMode == 3)
                    {
                        Vector3 anchor = GetActiveBotCentroidOrLocal();
                        Vector3 dir = anchor - rb.position;
                        if (dir.sqrMagnitude > 0.25f)
                            rb.AddForce(-Physics.gravity + dir.normalized * 6.5f, ForceMode.Acceleration);
                        else
                            rb.AddForce(-Physics.gravity * 0.9f, ForceMode.Acceleration);
                    }
                }
                if (LocalGravityMode == 3 && now - lastRadialPulseAt >= 1.5f)
                {
                    lastRadialPulseAt = now;
                    var rgs = WsFindObjects("RadialGravity");
                    for (int i = 0; i < rgs.Length; i++)
                        if (rgs[i] is Component c) WsPulseChildFx(c, false);
                }
            }
            catch { }
        }

        // #8 Max-Slip Ice Skating & Super-Sticky Climb
        public void SetLocalSlipMode(int mode)
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            LocalSlipMode = Mathf.Clamp(mode, 0, LocalSlipModeLabels.Length - 1);
            ApplyLocalSlipMode();
            StatusMessage = $"Surface Mode -> {LocalSlipModeLabels[LocalSlipMode]}";
        }

        private void ApplyLocalSlipMode()
        {
            try
            {
                var gtPlayer = GetGtPlayerInstance();
                if (gtPlayer == null) return;
                if (!hasOrigSlipVals)
                {
                    if (WsGetMember(gtPlayer, "defaultSlideFactor") is float dsf) origDefaultSlideFactor = dsf;
                    if (WsGetMember(gtPlayer, "slideControl") is float sc) origSlideControl = sc;
                    hasOrigSlipVals = true;
                }
                if (LocalSlipMode == 0)
                {
                    WsSetMember(gtPlayer, "defaultSlideFactor", origDefaultSlideFactor);
                    WsSetMember(gtPlayer, "slideControl", origSlideControl);
                }
                else if (LocalSlipMode == 1)
                {
                    WsSetMember(gtPlayer, "defaultSlideFactor", 0.99f);
                    WsSetMember(gtPlayer, "slideControl", 0.001f);
                }
                else if (LocalSlipMode == 2)
                {
                    WsSetMember(gtPlayer, "defaultSlideFactor", 0.0001f);
                    WsSetMember(gtPlayer, "slideControl", 0.5f);
                }
            }
            catch { }
        }

        private static object GetGtPlayerInstance()
        {
            var t = WsFindType("GorillaLocomotion.GTPlayer");
            if (t == null) return null;
            var p = WsProp(t, "Instance");
            if (p != null) { try { return p.GetValue(null, null); } catch { } }
            var f = WsField(t, "Instance");
            if (f != null) { try { return f.GetValue(null); } catch { } }
            return null;
        }

        // #13 Inflating Bubble Gum & Pop FX
        public void TriggerBubbleGumPop()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastBubbleGumAt < 1.20f) return;
            lastBubbleGumAt = now;
            int count = 0;
            var gums = WsFindObjects("BubbleGumEvents");
            for (int i = 0; i < gums.Length; i++)
            {
                var c = gums[i] as Component;
                if (c == null) continue;
                WsPulseChildFx(c, true);
                count++;
            }
            var bubbles = WsFindObjects("GumBubble");
            for (int i = 0; i < bubbles.Length; i++)
            {
                var c = bubbles[i] as Component;
                if (c == null) continue;
                WsSetMember(c, "targetScale", Vector3.one * 1.45f);
                WsPulseChildFx(c, true);
                count++;
            }
            StatusMessage = count > 0 ? $"Bubble gum pop FX pulsed ({count})" : "No BubbleGum/GumBubble in scene";
        }

        // #14 Hand Effects Override & Sticky Hand Slap
        public void TriggerHandEffectsStickySlap()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastHandFxStickyAt < 1.00f) return;
            lastHandFxStickyAt = now;
            int count = 0;
            string[] names = { "HandEffectsOverrideCosmetic", "StickyHand" };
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
            StatusMessage = count > 0 ? $"Sticky hand slap FX pulsed ({count})" : "No HandEffectsOverride/StickyHand in scene";
        }

        // #15 Parachute Drop & Paintbrawl Balloons
        public void TriggerParachuteBalloonFx()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastParachuteBalloonAt < 1.10f) return;
            lastParachuteBalloonAt = now;
            int count = 0;
            string[] names = { "ParachuteProjectile", "PaintbrawlBalloons" };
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
            StatusMessage = count > 0 ? $"Parachute & balloon FX pulsed ({count})" : "No ParachuteProjectile/PaintbrawlBalloons in scene";
        }

        // #16 Prop Hunt Freeze Statues & Material Mirror
        public void TriggerPropHuntMirrorFx()
        {
            if (!BananaConsole.IsLocalBetaUser) { StatusMessage = "Requires Beta access"; return; }
            float now = Time.realtimeSinceStartup;
            if (now - lastPropHuntMirrorAt < 1.20f) return;
            lastPropHuntMirrorAt = now;
            int count = 0;
            string[] names = { "PropHuntPropZone", "CosmeticStatusMaterialMirror" };
            for (int n = 0; n < names.Length; n++)
            {
                var objs = WsFindObjects(names[n]);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c == null) continue;
                    WsPulseChildFx(c, false);
                    count++;
                }
            }
            StatusMessage = count > 0 ? $"Prop Hunt & material mirror FX ({count})" : "No PropHuntPropZone/MaterialMirror in scene";
        }

        // Fake Ghost BEES Preset (Mode 9 + Bright Bee Yellow + Nickname "BEE")
        public void ActivateFakeGhostBeesPreset()
        {
            Mode = 9;
            BeeStyle = 1;
            CopyMovement = false;
            FreezeBots = false;
            ColorMode = 0;
            CustomBotColor = new Color(1.0f, 0.94f, 0.04f, 1.0f);
            FormationColorTheme = true;
            Nickname = "BEE";
            RefreshAppearanceNow();
            PushStateImmediate();
            StatusMessage = "Fake Ghost BEES active (Yellow + BEE)";
        }

        private void ResetRigModifiers()
        {
            LocalScannedSizeEnabled = false;
            BotScannedSizeEnabled = false;
            SizeReactiveMovement = false;
            RestoreJumpDefaults();
            BotScaleOrchestraMode = 0;
            LocalGravityMode = 0;
            LocalSlipMode = 0;
            ApplyLocalSlipMode();
            BubbleGumLoop = false;
            HandEffectsStickyLoop = false;
            ParachuteBalloonLoop = false;
            PropHuntMirrorLoop = false;
        }

        private void TickRigModifiers(float now)
        {
            if (!BananaConsole.IsLocalBetaUser) return;
            if (LocalScannedSizeEnabled && now - lastScannedSizeApplyAt >= 1.0f)
            {
                lastScannedSizeApplyAt = now;
                ApplyLocalScannedSizeMask(GetActiveScannedSizeMask());
            }
            if (SizeReactiveMovement) ApplySizeReactiveMovement();
            if (LocalGravityMode > 0) ApplyLocalGravityTick(now);
            if (LocalSlipMode > 0) ApplyLocalSlipMode();
            if (BubbleGumLoop && now - lastBubbleGumAt >= 1.25f) TriggerBubbleGumPop();
            if (HandEffectsStickyLoop && now - lastHandFxStickyAt >= 1.05f) TriggerHandEffectsStickySlap();
            if (ParachuteBalloonLoop && now - lastParachuteBalloonAt >= 1.15f) TriggerParachuteBalloonFx();
            if (PropHuntMirrorLoop && now - lastPropHuntMirrorAt >= 1.25f) TriggerPropHuntMirrorFx();
        }
    }
}
