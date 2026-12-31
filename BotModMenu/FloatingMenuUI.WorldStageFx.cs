using System.Collections.Generic;
using UnityEngine;

namespace YellowBotMenu
{
    public sealed partial class FloatingMenuUI
    {
        private void AddWorldStageBetaItems(List<FeatureItem> list)
        {
            if (list == null || !BananaConsole.IsLocalBetaUser) return;

            // --- Band & Stage (#1, #2, #3, #4, #5, #11, #13, #14, #15, #35 + Mode 112) ---
            list.Add(new FeatureItem
            {
                Id = "ws_paper_plane_fire",
                Title = "Paper Plane Air Squadron [BETA]",
                Category = "Band & Stage",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Launch",
                StatusText = () => "Launch Event 176 paper plane volley",
                OnPrimary = () => bridge.TriggerPaperPlaneSquadron(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_paper_plane_loop",
                Title = "Paper Plane Squadron Loop [BETA]",
                Category = "Band & Stage",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.PaperPlaneSquadLoop,
                StatusText = () => "Auto-launch every 1.65s",
                OnPrimary = () => { bridge.PaperPlaneSquadLoop = !bridge.PaperPlaneSquadLoop; bridge.PushStateImmediate(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_artillery_fire",
                Title = "Artillery Cannon Barrage [BETA]",
                Category = "Band & Stage",
                Initial = "A",
                IsToggle = false,
                ActionLabel = () => "Fire",
                StatusText = () => "Fire scene ArtilleryCannon instances",
                OnPrimary = () => bridge.TriggerArtilleryBarrage(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_artillery_loop",
                Title = "Artillery Barrage Loop [BETA]",
                Category = "Band & Stage",
                Initial = "A",
                IsToggle = true,
                IsOn = () => bridge.ArtilleryBarrageLoop,
                StatusText = () => "Repeat cannon barrage every 1.25s",
                OnPrimary = () => bridge.ArtilleryBarrageLoop = !bridge.ArtilleryBarrageLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_photobooth_snap",
                Title = "Photo Booth Shutter [BETA]",
                Category = "Band & Stage",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Snap",
                StatusText = () => "Trigger PhotoBoothCamera.Capture(60)",
                OnPrimary = () => bridge.TriggerPhotoBoothSnap(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_photobooth_print",
                Title = "Photo Booth Print [BETA]",
                Category = "Band & Stage",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Print",
                StatusText = () => "Trigger PhotoBoothCamera.Print()",
                OnPrimary = () => bridge.TriggerPhotoBoothPrint(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_photobooth_loop",
                Title = "Photo Booth Loop [BETA]",
                Category = "Band & Stage",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.PhotoBoothLoop,
                StatusText = () => "Auto shutter every 1.6s",
                OnPrimary = () => bridge.PhotoBoothLoop = !bridge.PhotoBoothLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_lck_director",
                Title = "Social Camera Director [BETA]",
                Category = "Band & Stage",
                Initial = "L",
                IsToggle = true,
                IsOn = () => bridge.LckCameraDirectorOn,
                StatusText = () => "Frame active bots with LCK camera",
                OnPrimary = () => bridge.ToggleLckCameraDirector(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_lck_focus",
                Title = "Focus Social Camera On Bots [BETA]",
                Category = "Band & Stage",
                Initial = "L",
                IsToggle = false,
                ActionLabel = () => "Aim",
                StatusText = () => "Snap LCK follower toward bot centroid",
                OnPrimary = () => bridge.TriggerLckCameraFocusBots(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_arcade_demo",
                Title = "Arcade Cabinet Demo [BETA]",
                Category = "Band & Stage",
                Initial = "G",
                IsToggle = false,
                ActionLabel = () => "Pulse",
                StatusText = () => "Broadcast arcade cabinet demo FX",
                OnPrimary = () => bridge.TriggerArcadeCabinetDemo(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_arcade_loop",
                Title = "Arcade Demo Loop [BETA]",
                Category = "Band & Stage",
                Initial = "G",
                IsToggle = true,
                IsOn = () => bridge.ArcadeCabinetLoop,
                StatusText = () => "Repeat arcade demo every 1.4s",
                OnPrimary = () => bridge.ArcadeCabinetLoop = !bridge.ArcadeCabinetLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_mode_arcade",
                Title = "Arcade Cabinet Squad [BETA]",
                Category = "Modes",
                Initial = "G",
                IsToggle = true,
                IsOn = () => bridge.Mode == 112 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Shoulder-to-shoulder arcade stance (Mode 112)",
                OnPrimary = () => SetMode(112),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_spotlight_pulse",
                Title = "Metro Spotlight Stage Show [BETA]",
                Category = "Band & Stage",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Sweep",
                StatusText = () => "Sweep Metropolis spotlights once",
                OnPrimary = () => bridge.TriggerMetroSpotlightShow(false),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_spotlight_loop",
                Title = "Metro Spotlight Sweep Loop [BETA]",
                Category = "Band & Stage",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.MetroSpotlightLoop,
                StatusText = () => "Continuous smooth stage pan/tilt",
                OnPrimary = () => bridge.MetroSpotlightLoop = !bridge.MetroSpotlightLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_party_wizard",
                Title = "Party Horn & Wizard Fanfare [BETA]",
                Category = "Band & Stage",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => "Fire",
                StatusText = () => "Trigger horn, staff & launcher FX",
                OnPrimary = () => bridge.TriggerPartyWizardFanfare(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_party_wizard_loop",
                Title = "Party Fanfare Loop [BETA]",
                Category = "Band & Stage",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.PartyWizardLoop,
                StatusText = () => "Repeat celebration burst every 1.25s",
                OnPrimary = () => bridge.PartyWizardLoop = !bridge.PartyWizardLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_wearable_lightshow",
                Title = "Wearable State Lightshow [BETA]",
                Category = "Band & Stage",
                Initial = "W",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.WearableLightshowLabels[Mathf.Clamp(bridge.WearableLightshowMode, 0, BotBridgeClient.WearableLightshowLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "WEARABLE LIGHTSHOW",
                    GetOptions = () => BotBridgeClient.WearableLightshowLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.WearableLightshowMode, 0, BotBridgeClient.WearableLightshowLabels.Length - 1),
                    OnSelectIndex = idx => bridge.SetWearableLightshowMode(idx)
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_jam_band",
                Title = "Guitar & Drum Jam Band [BETA]",
                Category = "Band & Stage",
                Initial = "J",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.JamBandModeLabels[Mathf.Clamp(bridge.JamBandMode, 0, BotBridgeClient.JamBandModeLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "JAM BAND MODE",
                    GetOptions = () => BotBridgeClient.JamBandModeLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.JamBandMode, 0, BotBridgeClient.JamBandModeLabels.Length - 1),
                    OnSelectIndex = idx => bridge.SetJamBandMode(idx)
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_local_drum",
                Title = "Local Drum Hit [BETA]",
                Category = "Band & Stage",
                Initial = "D",
                IsToggle = false,
                ActionLabel = () => "Hit",
                StatusText = () => "Play next drum on your rig (RPC_PlayDrum)",
                OnPrimary = () => bridge.TriggerLocalDrumHit(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_clock_sweep",
                Title = "World Clock Chime Sweep [BETA]",
                Category = "Band & Stage",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => "Chime",
                StatusText = () => "Swing pendulum & pulse clock FX",
                OnPrimary = () => bridge.TriggerWorldClockSweep(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_clock_loop",
                Title = "World Clock Sweep Loop [BETA]",
                Category = "Band & Stage",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.WorldClockLoop,
                StatusText = () => "Continuous chime sweep (restores on off)",
                OnPrimary = () => bridge.WorldClockLoop = !bridge.WorldClockLoop,
                CanFavorite = true
            });

            // --- Ghost & SI (#6, #7, #8, #9, #21, #22, #23, #24, #25, #29 + Mode 113) ---
            list.Add(new FeatureItem
            {
                Id = "ws_gr_flash",
                Title = "GR Flash Strobe [BETA]",
                Category = "Ghost & SI",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => "Flash",
                StatusText = () => "Pulse Ghost Reactor flash cones",
                OnPrimary = () => bridge.TriggerGrFlashStrobe(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_gr_flash_loop",
                Title = "GR Flash Strobe Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.GrFlashStrobeLoop,
                StatusText = () => "Strobe every 1.05s",
                OnPrimary = () => bridge.GrFlashStrobeLoop = !bridge.GrFlashStrobeLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_gr_lantern",
                Title = "GR Lantern Pulse [BETA]",
                Category = "Ghost & SI",
                Initial = "L",
                IsToggle = false,
                ActionLabel = () => "Pulse",
                StatusText = () => "Pulse Ghost Reactor lanterns",
                OnPrimary = () => bridge.TriggerGrLanternPulse(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_gr_lantern_loop",
                Title = "GR Lantern Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "L",
                IsToggle = true,
                IsOn = () => bridge.GrLanternLoop,
                StatusText = () => "Pulse lanterns every 1.25s",
                OnPrimary = () => bridge.GrLanternLoop = !bridge.GrLanternLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_gr_shield",
                Title = "GR Shield Deflect Wall [BETA]",
                Category = "Ghost & SI",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Deflect",
                StatusText = () => "Pulse directional shield block FX",
                OnPrimary = () => bridge.TriggerGrShieldDeflect(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_gr_shield_loop",
                Title = "GR Shield Wall Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.GrShieldLoop,
                StatusText = () => "Repeat shield deflect FX every 0.95s",
                OnPrimary = () => bridge.GrShieldLoop = !bridge.GrShieldLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_mode_shield",
                Title = "Ghost Shield Phalanx [BETA]",
                Category = "Modes",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.Mode == 113 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Curved shield wall formation (Mode 113)",
                OnPrimary = () => SetMode(113),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_si_gadget",
                Title = "SI Zipline & Wing Show [BETA]",
                Category = "Ghost & SI",
                Initial = "Z",
                IsToggle = false,
                ActionLabel = () => "Pulse",
                StatusText = () => "Pulse LaserZipline, Wing & Teleporter FX",
                OnPrimary = () => bridge.TriggerSiGadgetShow(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_si_gadget_loop",
                Title = "SI Gadget Show Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "Z",
                IsToggle = true,
                IsOn = () => bridge.SiGadgetShowLoop,
                StatusText = () => "Repeat SI gadget FX every 1.05s",
                OnPrimary = () => bridge.SiGadgetShowLoop = !bridge.SiGadgetShowLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_second_look",
                Title = "Second-Look Skeleton [BETA]",
                Category = "Ghost & SI",
                Initial = "K",
                IsToggle = false,
                ActionLabel = () => "Summon",
                StatusText = () => "Activate skeleton (Master) or local FX",
                OnPrimary = () => bridge.TriggerSecondLookSkeleton(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_xray_toggle",
                Title = "X-Ray Skeleton Overlay [BETA]",
                Category = "Ghost & SI",
                Initial = "X",
                IsToggle = true,
                IsOn = () => bridge.XRaySkeletonOn,
                StatusText = () => "Toggle XRaySkeleton material overlay",
                OnPrimary = () => bridge.ToggleXRaySkeletonOverlay(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_xray_mat",
                Title = "Cycle X-Ray Material [BETA]",
                Category = "Ghost & SI",
                Initial = "X",
                IsToggle = false,
                ActionLabel = () => "Next",
                StatusText = () => $"Material index #{bridge.XRayMaterialIndex}",
                OnPrimary = () => bridge.CycleXRayMaterial(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_ghost_pal",
                Title = "Ghost Pal Bouncer [BETA]",
                Category = "Ghost & SI",
                Initial = "G",
                IsToggle = false,
                ActionLabel = () => "Bounce",
                StatusText = () => "Trigger GhostPal FX bounce",
                OnPrimary = () => bridge.TriggerGhostPalBounce(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_ghost_pal_loop",
                Title = "Ghost Pal Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "G",
                IsToggle = true,
                IsOn = () => bridge.GhostPalLoop,
                StatusText = () => "Repeat GhostPal FX every 1.05s",
                OnPrimary = () => bridge.GhostPalLoop = !bridge.GhostPalLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_battery_surge",
                Title = "Battery Charger Crank Surge [BETA]",
                Category = "Ghost & SI",
                Initial = "B",
                IsToggle = false,
                ActionLabel = () => "Surge",
                StatusText = () => "Cycle BatteryCharger event phase & FX",
                OnPrimary = () => bridge.TriggerBatteryCrankSurge(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_battery_loop",
                Title = "Battery Surge Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BatteryCrankLoop,
                StatusText = () => "Repeat charger surge every 1.25s",
                OnPrimary = () => bridge.BatteryCrankLoop = !bridge.BatteryCrankLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_id_scanner",
                Title = "ID Card Scanner Beep [BETA]",
                Category = "Ghost & SI",
                Initial = "I",
                IsToggle = false,
                ActionLabel = () => "Scan",
                StatusText = () => "Trigger authorized scanner beep & flash",
                OnPrimary = () => bridge.TriggerIdCardScanner(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_id_scanner_loop",
                Title = "ID Scanner Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "I",
                IsToggle = true,
                IsOn = () => bridge.IdCardScannerLoop,
                StatusText = () => "Repeat scanner beep every 1.05s",
                OnPrimary = () => bridge.IdCardScannerLoop = !bridge.IdCardScannerLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_dash_yoyo",
                Title = "SI Dash Yo-Yo Tricks [BETA]",
                Category = "Ghost & SI",
                Initial = "Y",
                IsToggle = false,
                ActionLabel = () => "Trick",
                StatusText = () => "Pulse SIGadgetDashYoyo trick FX",
                OnPrimary = () => bridge.TriggerDashYoyoTricks(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_dash_yoyo_loop",
                Title = "Dash Yo-Yo Loop [BETA]",
                Category = "Ghost & SI",
                Initial = "Y",
                IsToggle = true,
                IsOn = () => bridge.DashYoyoLoop,
                StatusText = () => "Repeat Yo-Yo FX every 1.05s",
                OnPrimary = () => bridge.DashYoyoLoop = !bridge.DashYoyoLoop,
                CanFavorite = true
            });

            // --- Toys & Props (#10, #12, #16, #17, #18, #19, #20, #31, #32, #33, #34 + Modes 114, 115, 116) ---
            list.Add(new FeatureItem
            {
                Id = "ws_spinner_turbo",
                Title = "Spinner Turbo Spin [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Spin",
                StatusText = () => "Boost ManipulatableSpinner velocity",
                OnPrimary = () => bridge.TriggerSpinnerTurbo(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_spinner_loop",
                Title = "Spinner Turbo Loop [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.SpinnerTurboLoop,
                StatusText = () => "Keep spinners spinning every 0.85s",
                OnPrimary = () => bridge.SpinnerTurboLoop = !bridge.SpinnerTurboLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_bubble_cloud",
                Title = "Bubble & Cloud Parade FX [BETA]",
                Category = "Toys & Props",
                Initial = "B",
                IsToggle = false,
                ActionLabel = () => "Pulse",
                StatusText = () => "Pulse Bubbler & CloudUmbrella FX",
                OnPrimary = () => bridge.TriggerBubbleCloudParade(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_bubble_cloud_loop",
                Title = "Bubble & Cloud Loop [BETA]",
                Category = "Toys & Props",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BubbleCloudLoop,
                StatusText = () => "Repeat bubble & cloud FX every 0.95s",
                OnPrimary = () => bridge.BubbleCloudLoop = !bridge.BubbleCloudLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_mode_bubble",
                Title = "Bubble & Cloud Parade [BETA]",
                Category = "Modes",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.Mode == 114 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Two-column umbrella parade (Mode 114)",
                OnPrimary = () => SetMode(114),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_toy_car",
                Title = "Crankable Toy Car Fleet [BETA]",
                Category = "Toys & Props",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Launch",
                StatusText = () => "Pulse CrankableToyCarHoldable deploy FX",
                OnPrimary = () => bridge.TriggerToyCarFleet(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_toy_car_loop",
                Title = "Toy Car Fleet Loop [BETA]",
                Category = "Toys & Props",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.ToyCarFleetLoop,
                StatusText = () => "Repeat toy car pulse every 1.55s",
                OnPrimary = () => bridge.ToyCarFleetLoop = !bridge.ToyCarFleetLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_fishing_flock",
                Title = "Fishing Rod & Fish Flock [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => "Cast",
                StatusText = () => "Toggle bobber reel & flock FX",
                OnPrimary = () => bridge.TriggerFishingFlock(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_fishing_loop",
                Title = "Fishing & Flock Loop [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.FishingFlockLoop,
                StatusText = () => "Alternate reel in/out every 1.25s",
                OnPrimary = () => bridge.FishingFlockLoop = !bridge.FishingFlockLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_insect_swarm",
                Title = "Butterfly & Bee Swarm Dir [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Direct",
                StatusText = () => "Guide swarm avoid point to bot center",
                OnPrimary = () => bridge.TriggerInsectSwarmDirect(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_insect_loop",
                Title = "Swarm Director Loop [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.InsectSwarmLoop,
                StatusText = () => "Update swarm guide every 1.05s",
                OnPrimary = () => bridge.InsectSwarmLoop = !bridge.InsectSwarmLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_kite_pinwheel",
                Title = "Kite & Pinwheel Wind Gust [BETA]",
                Category = "Toys & Props",
                Initial = "K",
                IsToggle = false,
                ActionLabel = () => "Gust",
                StatusText = () => "Boost kite dynamics & pinwheel spin",
                OnPrimary = () => bridge.TriggerKitePinwheelWind(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_kite_loop",
                Title = "Kite & Pinwheel Loop [BETA]",
                Category = "Toys & Props",
                Initial = "K",
                IsToggle = true,
                IsOn = () => bridge.KitePinwheelLoop,
                StatusText = () => "Sustained wind gust (restores on off)",
                OnPrimary = () => bridge.KitePinwheelLoop = !bridge.KitePinwheelLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_shopping_cart",
                Title = "Shopping Cart Derby FX [BETA]",
                Category = "Toys & Props",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Boost",
                StatusText = () => "Pulse ShoppingCart & wheel FX",
                OnPrimary = () => bridge.TriggerShoppingCartDerby(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_shopping_loop",
                Title = "Shopping Cart Loop [BETA]",
                Category = "Toys & Props",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.ShoppingCartLoop,
                StatusText = () => "Repeat cart derby FX every 1.05s",
                OnPrimary = () => bridge.ShoppingCartLoop = !bridge.ShoppingCartLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_mode_cart",
                Title = "Shopping Cart Convoy [BETA]",
                Category = "Modes",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.Mode == 115 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Oval convoy derby track (Mode 115)",
                OnPrimary = () => SetMode(115),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_atm_kiosk",
                Title = "ATM & Kiosk Sparkle Pop [BETA]",
                Category = "Toys & Props",
                Initial = "A",
                IsToggle = false,
                ActionLabel = () => "Pop",
                StatusText = () => "Visual diorama & balance refresh only",
                OnPrimary = () => bridge.TriggerAtmKioskSparkle(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_atm_kiosk_loop",
                Title = "ATM & Kiosk Sparkle Loop [BETA]",
                Category = "Toys & Props",
                Initial = "A",
                IsToggle = true,
                IsOn = () => bridge.AtmKioskSparkleLoop,
                StatusText = () => "Repeat visual sparkle every 1.55s",
                OnPrimary = () => bridge.AtmKioskSparkleLoop = !bridge.AtmKioskSparkleLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_flag_cauldron",
                Title = "Flag Cauldron Color Wave [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => "Wave",
                StatusText = () => "Cycle FlagCauldronColorer mode",
                OnPrimary = () => bridge.TriggerFlagCauldronWave(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_flag_cauldron_loop",
                Title = "Flag Cauldron Loop [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.FlagCauldronLoop,
                StatusText = () => "Cycle cauldron color wave every 1.05s",
                OnPrimary = () => bridge.FlagCauldronLoop = !bridge.FlagCauldronLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_voting_card",
                Title = "Voting Card Applause [BETA]",
                Category = "Toys & Props",
                Initial = "V",
                IsToggle = false,
                ActionLabel = () => "Wave",
                StatusText = () => "Toggle VotingCard.SetVisible wave",
                OnPrimary = () => bridge.TriggerVotingCardApplause(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_voting_loop",
                Title = "Voting Card Loop [BETA]",
                Category = "Toys & Props",
                Initial = "V",
                IsToggle = true,
                IsOn = () => bridge.VotingCardLoop,
                StatusText = () => "Wave voting cards every 1.05s",
                OnPrimary = () => bridge.VotingCardLoop = !bridge.VotingCardLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_finger_flag",
                Title = "Finger Flag Twirl [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => "Twirl",
                StatusText = () => "Extend & twirl FingerFlagWearable",
                OnPrimary = () => bridge.TriggerFingerFlagTwirl(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_finger_flag_loop",
                Title = "Finger Flag Loop [BETA]",
                Category = "Toys & Props",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.FingerFlagLoop,
                StatusText = () => "Twirl finger flags every 1.05s",
                OnPrimary = () => bridge.FingerFlagLoop = !bridge.FingerFlagLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "ws_mode_cheer",
                Title = "Cheer & Voting Squad [BETA]",
                Category = "Modes",
                Initial = "V",
                IsToggle = true,
                IsOn = () => bridge.Mode == 116 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Semicircle cheering & twirling (Mode 116)",
                OnPrimary = () => SetMode(116),
                CanFavorite = true
            });

            // --- Approved Size Changers, Gravity, Surface & Rig Modifiers (#1, #3, #4, #6, #8, #13, #14, #15, #16) ---
            list.Add(new FeatureItem
            {
                Id = "rm_scan_size",
                Title = "Scan Map SizeChangers [BETA]",
                Category = "Shrink",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Scan",
                StatusText = () => bridge.GetActiveScannedSizeLabel(),
                OnPrimary = () => bridge.ScanMapSizeChangers(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_cycle_size",
                Title = "Next Scanned Size Mask [BETA]",
                Category = "Shrink",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Next",
                StatusText = () => bridge.GetActiveScannedSizeLabel(),
                OnPrimary = () => bridge.CycleScannedSizePreset(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_local_scanned_size",
                Title = "My Scanned Size Mask [BETA]",
                Category = "Shrink",
                Initial = "M",
                IsToggle = true,
                IsOn = () => bridge.LocalScannedSizeEnabled,
                StatusText = () => "Apply scanned map SizeLayerMask to you",
                OnPrimary = () => { bridge.LocalScannedSizeEnabled = !bridge.LocalScannedSizeEnabled; bridge.PushStateImmediate(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_bot_scanned_size",
                Title = "Bots Scanned Size Mask [BETA]",
                Category = "Shrink",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BotScannedSizeEnabled,
                StatusText = () => "Apply scanned map SizeLayerMask to bots",
                OnPrimary = () => { bridge.BotScannedSizeEnabled = !bridge.BotScannedSizeEnabled; bridge.PushStateImmediate(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_size_reactive_move",
                Title = "Size-Reactive Movement [BETA]",
                Category = "Shrink",
                Initial = "R",
                IsToggle = true,
                IsOn = () => bridge.SizeReactiveMovement,
                StatusText = () => "Scale jump/speed cleanly with your size",
                OnPrimary = () => bridge.SetSizeReactiveMovement(!bridge.SizeReactiveMovement),
                CanFavorite = true
            });
            if (BananaConsole.IsLocalOwnerAdmin)
            {
                list.Add(new FeatureItem
                {
                    Id = "rm_bot_scale_orchestra",
                    Title = "Bot Scale Orchestra [OWNER]",
                    Category = "Shrink",
                    Initial = "O",
                    IsToggle = false,
                    ActionLabel = () => "Pick",
                    StatusText = () => BotBridgeClient.BotScaleOrchestraLabels[Mathf.Clamp(bridge.BotScaleOrchestraMode, 0, BotBridgeClient.BotScaleOrchestraLabels.Length - 1)],
                    DropdownFactory = () => new DropdownSpec
                    {
                        Title = "BOT SCALE ORCHESTRA [OWNER]",
                        GetOptions = () => BotBridgeClient.BotScaleOrchestraLabels,
                        GetSelectedIndex = () => Mathf.Clamp(bridge.BotScaleOrchestraMode, 0, BotBridgeClient.BotScaleOrchestraLabels.Length - 1),
                        OnSelectIndex = idx => bridge.SetBotScaleOrchestraMode(idx)
                    },
                    CanFavorite = true
                });
            }
            list.Add(new FeatureItem
            {
                Id = "rm_gravity_mode",
                Title = "Zero-G & Radial Gravity [BETA]",
                Category = "World FX",
                Initial = "G",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.LocalGravityModeLabels[Mathf.Clamp(bridge.LocalGravityMode, 0, BotBridgeClient.LocalGravityModeLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "GRAVITY MODE",
                    GetOptions = () => BotBridgeClient.LocalGravityModeLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.LocalGravityMode, 0, BotBridgeClient.LocalGravityModeLabels.Length - 1),
                    OnSelectIndex = idx => bridge.SetLocalGravityMode(idx)
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_mode_zerog",
                Title = "Zero-G Orbital Sphere [BETA]",
                Category = "Modes",
                Initial = "Z",
                IsToggle = true,
                IsOn = () => bridge.Mode == 117 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Bots float weightlessly on 3D sphere (Mode 117)",
                OnPrimary = () => SetMode(117),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_slip_mode",
                Title = "Ice Slip / Sticky Climb [BETA]",
                Category = "World FX",
                Initial = "I",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.LocalSlipModeLabels[Mathf.Clamp(bridge.LocalSlipMode, 0, BotBridgeClient.LocalSlipModeLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "SURFACE SLIP MODE",
                    GetOptions = () => BotBridgeClient.LocalSlipModeLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.LocalSlipMode, 0, BotBridgeClient.LocalSlipModeLabels.Length - 1),
                    OnSelectIndex = idx => bridge.SetLocalSlipMode(idx)
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_bubble_gum",
                Title = "Bubble Gum Inflate & Pop [BETA]",
                Category = "Toys & Props",
                Initial = "B",
                IsToggle = false,
                ActionLabel = () => "Pop",
                StatusText = () => "Inflate & pop BubbleGum/GumBubble FX",
                OnPrimary = () => bridge.TriggerBubbleGumPop(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_bubble_gum_loop",
                Title = "Bubble Gum Loop [BETA]",
                Category = "Toys & Props",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BubbleGumLoop,
                StatusText = () => "Auto pop FX every 1.25s",
                OnPrimary = () => bridge.BubbleGumLoop = !bridge.BubbleGumLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_sticky_hand",
                Title = "Hand FX & Sticky Slap [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Slap",
                StatusText = () => "Pulse HandEffectsOverride & StickyHand",
                OnPrimary = () => bridge.TriggerHandEffectsStickySlap(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_sticky_hand_loop",
                Title = "Sticky Hand Loop [BETA]",
                Category = "Toys & Props",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.HandEffectsStickyLoop,
                StatusText = () => "Repeat sticky hand slap every 1.05s",
                OnPrimary = () => bridge.HandEffectsStickyLoop = !bridge.HandEffectsStickyLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_parachute_balloon",
                Title = "Parachute & Balloon FX [BETA]",
                Category = "Toys & Props",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Drop",
                StatusText = () => "Pulse ParachuteProjectile & Balloons",
                OnPrimary = () => bridge.TriggerParachuteBalloonFx(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_parachute_loop",
                Title = "Parachute & Balloon Loop [BETA]",
                Category = "Toys & Props",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.ParachuteBalloonLoop,
                StatusText = () => "Repeat drop FX every 1.15s",
                OnPrimary = () => bridge.ParachuteBalloonLoop = !bridge.ParachuteBalloonLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_mode_parachute",
                Title = "Parachute Drop Squad [BETA]",
                Category = "Modes",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.Mode == 118 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Staggered slow-fall risers (Mode 118)",
                OnPrimary = () => SetMode(118),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_prophunt_mirror",
                Title = "Prop Hunt & Mirror FX [BETA]",
                Category = "Toys & Props",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Pulse",
                StatusText = () => "Pulse PropHuntZone & MaterialMirror",
                OnPrimary = () => bridge.TriggerPropHuntMirrorFx(),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_prophunt_loop",
                Title = "Prop Hunt Mirror Loop [BETA]",
                Category = "Toys & Props",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.PropHuntMirrorLoop,
                StatusText = () => "Repeat prop FX every 1.25s",
                OnPrimary = () => bridge.PropHuntMirrorLoop = !bridge.PropHuntMirrorLoop,
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "rm_mode_statues",
                Title = "Prop Hunt Freeze Statues [BETA]",
                Category = "Modes",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.Mode == 119 && !bridge.CopyMovement && !bridge.FreezeBots,
                StatusText = () => "Still-life frozen statue ring (Mode 119)",
                OnPrimary = () => SetMode(119),
                CanFavorite = true
            });
        }

        private void AddPublicEspAndProfileItems(List<FeatureItem> list)
        {
            if (list == null) return;

            // --- Profile & Stats (#1 - #12: Mod-Checker Props, Inspector, Platform, Ranked Badge & GTPlayerStats) ---
            list.Add(new FeatureItem
            {
                Id = "pp_vanilla_guard",
                Title = "Clean Vanilla Props Guard",
                Category = "Profile & Stats",
                Initial = "G",
                IsToggle = true,
                IsOn = () => bridge.CleanVanillaPropsGuard,
                StatusText = () => "Block non-vanilla keys on LocalPlayer",
                OnPrimary = () => { bridge.SetCleanVanillaPropsGuard(!bridge.CleanVanillaPropsGuard); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_mod_picker",
                Title = "Custom Mod List Picker",
                Category = "Profile & Stats",
                Initial = "M",
                IsToggle = false,
                ActionLabel = () => $"{bridge.GetActiveCustomModCount()} On",
                StatusText = () => "Toggle tags from 36 community mods",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "TOGGLE MOD CHECKER TAG",
                    GetOptions = () => bridge.GetModPickerDropdownOptions(),
                    GetSelectedIndex = () => -1,
                    OnSelectIndex = idx => { bridge.ToggleModKeyAtIndex(idx); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_keys",
                Title = "Custom Mod Key Input",
                Category = "Profile & Stats",
                Initial = "K",
                IsToggle = false,
                ActionLabel = () => "Type",
                StatusText = () => bridge.CustomTypedModKeys.Count > 0 ? $"{bridge.CustomTypedModKeys.Count} custom typed key(s)" : "Comma-separated custom property keys",
                OnPrimary = () => OpenKeyboard(new KeyboardSpec
                {
                    Title = "Custom mod keys (comma-separated)",
                    MaxLength = 120,
                    OnSubmit = txt => { bridge.ApplyCustomModKeysCsv(txt); SaveAllConfig(); }
                }, string.Join(", ", bridge.CustomTypedModKeys)),
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_clear_mods",
                Title = "Clear Custom Mod Tags",
                Category = "Profile & Stats",
                Initial = "C",
                IsToggle = false,
                ActionLabel = () => "Clear",
                StatusText = () => "Remove all custom mod tags from self/bots",
                OnPrimary = () => { bridge.ClearAllCustomModKeys(); SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_all_mods_showcase",
                Title = "All-Mods Showcase Toggle",
                Category = "Profile & Stats",
                Initial = "A",
                IsToggle = true,
                IsOn = () => bridge.AllModsShowcaseOn,
                StatusText = () => $"Broadcast all {BotBridgeClient.KnownModEntries.Length} known mod tags",
                OnPrimary = () => { bridge.SetAllModsShowcase(!bridge.AllModsShowcaseOn); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_bot_sync_mods",
                Title = "Bot Sync Mod Tags",
                Category = "Profile & Stats",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BotSyncModTags,
                StatusText = () => "Mirror active custom mod tags to bots",
                OnPrimary = () => { bridge.SetBotSyncModTags(!bridge.BotSyncModTags); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_bot_platform",
                Title = "Bot Platform Tag",
                Category = "Profile & Stats",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.BotPlatformLabels[Mathf.Clamp(bridge.BotPlatformIndex, 0, BotBridgeClient.BotPlatformLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "BOT PLATFORM TAG",
                    GetOptions = () => BotBridgeClient.BotPlatformLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.BotPlatformIndex, 0, BotBridgeClient.BotPlatformLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.SetBotPlatformIndex(idx); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_lobby_inspector",
                Title = "Lobby Mod Checker Inspector",
                Category = "Profile & Stats",
                Initial = "I",
                IsToggle = true,
                IsOn = () => bridge.LobbyModInspectorOn,
                StatusText = () => "Show detected mods & platform in Players tab",
                OnPrimary = () => { bridge.LobbyModInspectorOn = !bridge.LobbyModInspectorOn; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_my_platform",
                Title = "My Platform Tag",
                Category = "Profile & Stats",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.PlatformTagLabels[Mathf.Clamp(bridge.LocalPlatformIndex, 0, BotBridgeClient.PlatformTagLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "MY PLATFORM TAG",
                    GetOptions = () => BotBridgeClient.PlatformTagLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.LocalPlatformIndex, 0, BotBridgeClient.PlatformTagLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.SetLocalPlatformIndex(idx); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_ranked_toggle",
                Title = "My Ranked Badge Override",
                Category = "Profile & Stats",
                Initial = "R",
                IsToggle = true,
                IsOn = () => bridge.LocalRankedBadgeOn,
                StatusText = () => $"Tier {bridge.LocalRankedTier} | {bridge.LocalRankedElo} ELO",
                OnPrimary = () => { bridge.SetLocalRankedBadgeOn(!bridge.LocalRankedBadgeOn); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_ranked_tier",
                Title = "My Ranked Tier (0-17)",
                Category = "Profile & Stats",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => $"#{bridge.LocalRankedTier}",
                StatusText = () => "Cycle tier 0 to 17",
                OnPrimary = () => { bridge.SetLocalRankedTier((bridge.LocalRankedTier + 1) % 18); SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_ranked_elo",
                Title = "My Ranked ELO (0-4000)",
                Category = "Profile & Stats",
                Initial = "E",
                IsToggle = false,
                ActionLabel = () => $"{bridge.LocalRankedElo}",
                StatusText = () => "Pick displayed Ranked ELO",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "MY RANKED ELO",
                    GetOptions = () => { var a = new string[BotBridgeClient.RankedEloPresets.Length]; for (int i = 0; i < a.Length; i++) a[i] = BotBridgeClient.RankedEloPresets[i].ToString(); return a; },
                    GetSelectedIndex = () => System.Array.IndexOf(BotBridgeClient.RankedEloPresets, bridge.LocalRankedElo),
                    OnSelectIndex = idx => { if (idx >= 0 && idx < BotBridgeClient.RankedEloPresets.Length) { bridge.SetLocalRankedElo(BotBridgeClient.RankedEloPresets[idx]); SaveAllConfig(); } }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_fps",
                Title = "Custom FPS Display",
                Category = "Profile & Stats",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.CustomFpsEnabled,
                StatusText = () => $"{bridge.CustomFpsValue} FPS (GTPlayerStats)",
                OnPrimary = () => { bridge.CustomFpsEnabled = !bridge.CustomFpsEnabled; bridge.PushStateImmediate(); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_fps_val",
                Title = "Custom FPS Value",
                Category = "Profile & Stats",
                Initial = "F",
                IsToggle = false,
                ActionLabel = () => $"{bridge.CustomFpsValue}",
                StatusText = () => "Pick displayed FPS",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "CUSTOM FPS VALUE",
                    GetOptions = () => { var a = new string[BotBridgeClient.CustomFpsPresets.Length]; for (int i = 0; i < a.Length; i++) a[i] = BotBridgeClient.CustomFpsPresets[i] + " FPS"; return a; },
                    GetSelectedIndex = () => System.Array.IndexOf(BotBridgeClient.CustomFpsPresets, bridge.CustomFpsValue),
                    OnSelectIndex = idx => { if (idx >= 0 && idx < BotBridgeClient.CustomFpsPresets.Length) { bridge.CustomFpsValue = BotBridgeClient.CustomFpsPresets[idx]; bridge.PushStateImmediate(); SaveAllConfig(); } }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_tfps",
                Title = "Custom Target FPS Display",
                Category = "Profile & Stats",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.CustomTargetFpsEnabled,
                StatusText = () => $"{bridge.CustomTargetFpsValue} Hz Target",
                OnPrimary = () => { bridge.CustomTargetFpsEnabled = !bridge.CustomTargetFpsEnabled; bridge.PushStateImmediate(); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_tfps_val",
                Title = "Custom Target FPS Value",
                Category = "Profile & Stats",
                Initial = "T",
                IsToggle = false,
                ActionLabel = () => $"{bridge.CustomTargetFpsValue}Hz",
                StatusText = () => "Pick displayed target refresh",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "CUSTOM TARGET FPS",
                    GetOptions = () => { var a = new string[BotBridgeClient.CustomTargetFpsPresets.Length]; for (int i = 0; i < a.Length; i++) a[i] = BotBridgeClient.CustomTargetFpsPresets[i] + " Hz"; return a; },
                    GetSelectedIndex = () => System.Array.IndexOf(BotBridgeClient.CustomTargetFpsPresets, bridge.CustomTargetFpsValue),
                    OnSelectIndex = idx => { if (idx >= 0 && idx < BotBridgeClient.CustomTargetFpsPresets.Length) { bridge.CustomTargetFpsValue = BotBridgeClient.CustomTargetFpsPresets[idx]; bridge.PushStateImmediate(); SaveAllConfig(); } }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_ping",
                Title = "Custom Ping Display",
                Category = "Profile & Stats",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.CustomPingEnabled,
                StatusText = () => $"{bridge.CustomPingValue} ms (GTPlayerStats)",
                OnPrimary = () => { bridge.CustomPingEnabled = !bridge.CustomPingEnabled; bridge.PushStateImmediate(); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_custom_ping_val",
                Title = "Custom Ping Value",
                Category = "Profile & Stats",
                Initial = "P",
                IsToggle = false,
                ActionLabel = () => $"{bridge.CustomPingValue}ms",
                StatusText = () => "Pick displayed Ping",
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "CUSTOM PING VALUE",
                    GetOptions = () => { var a = new string[BotBridgeClient.CustomPingPresets.Length]; for (int i = 0; i < a.Length; i++) a[i] = BotBridgeClient.CustomPingPresets[i] + " ms"; return a; },
                    GetSelectedIndex = () => System.Array.IndexOf(BotBridgeClient.CustomPingPresets, bridge.CustomPingValue),
                    OnSelectIndex = idx => { if (idx >= 0 && idx < BotBridgeClient.CustomPingPresets.Length) { bridge.CustomPingValue = BotBridgeClient.CustomPingPresets[idx]; bridge.PushStateImmediate(); SaveAllConfig(); } }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "pp_spaz_stats",
                Title = "Spaz / Animated Stats",
                Category = "Profile & Stats",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.SpazStatsEnabled,
                StatusText = () => "Cycle live FPS, Target FPS & Ping",
                OnPrimary = () => { bridge.SpazStatsEnabled = !bridge.SpazStatsEnabled; bridge.PushStateImmediate(); SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "pp_bot_stats_sync",
                Title = "Sync Custom Stats To Bots",
                Category = "Profile & Stats",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.BotCustomStatsSync,
                StatusText = () => "Mirror custom/spaz stats onto all bots",
                OnPrimary = () => { bridge.BotCustomStatsSync = !bridge.BotCustomStatsSync; bridge.PushStateImmediate(); SaveAllConfig(); },
                CanFavorite = true
            });

            // --- Player-Colored Wireframe ESP & Minecraft Nametags (Public for everyone) ---
            list.Add(new FeatureItem
            {
                Id = "esp_wireframe_main",
                Title = "Wireframe ESP (Player Color)",
                Category = "Visuals & ESP",
                Initial = "W",
                IsToggle = true,
                IsOn = () => bridge.WireframeEspEnabled,
                StatusText = () => "Through-wall mesh wireframe in player color",
                OnPrimary = () => { bridge.WireframeEspEnabled = !bridge.WireframeEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_wireframe_self",
                Title = "Wireframe ESP: Show Self",
                Category = "Visuals & ESP",
                Initial = "W",
                IsToggle = true,
                IsOn = () => bridge.WireframeEspSelf,
                StatusText = () => "Include your own rig in wireframe ESP",
                OnPrimary = () => { bridge.WireframeEspSelf = !bridge.WireframeEspSelf; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_main",
                Title = "Nametags (Custom / Minecraft)",
                Category = "Nametags",
                Initial = "N",
                IsToggle = true,
                IsOn = () => bridge.MinecraftNametagsEnabled,
                StatusText = () => $"Style: {BotBridgeClient.NametagStyleLabels[Mathf.Clamp(bridge.NametagStylePreset, 0, BotBridgeClient.NametagStyleLabels.Length - 1)]}",
                OnPrimary = () => { bridge.MinecraftNametagsEnabled = !bridge.MinecraftNametagsEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "nt_style_preset",
                Title = "Nametag Style Preset",
                Category = "Nametags",
                Initial = "S",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.NametagStyleLabels[Mathf.Clamp(bridge.NametagStylePreset, 0, BotBridgeClient.NametagStyleLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "NAMETAG STYLE PRESET",
                    GetOptions = () => BotBridgeClient.NametagStyleLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.NametagStylePreset, 0, BotBridgeClient.NametagStyleLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.NametagStylePreset = Mathf.Clamp(idx, 0, BotBridgeClient.NametagStyleLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "nt_accent_mode",
                Title = "Nametag Accent Color",
                Category = "Nametags",
                Initial = "A",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.NametagAccentLabels[Mathf.Clamp(bridge.NametagAccentMode, 0, BotBridgeClient.NametagAccentLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "NAMETAG ACCENT COLOR",
                    GetOptions = () => BotBridgeClient.NametagAccentLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.NametagAccentMode, 0, BotBridgeClient.NametagAccentLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.NametagAccentMode = Mathf.Clamp(idx, 0, BotBridgeClient.NametagAccentLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_sliders_drawer",
                Title = "Nametag Size / Height / Opacity",
                Category = "Nametags",
                Initial = "Z",
                IsToggle = false,
                ActionLabel = () => "Tune",
                StatusText = () => $"Scale {bridge.NametagScale:0.00}x  ·  Height {bridge.NametagHeightOffset:0.00}m  ·  Opacity {Mathf.RoundToInt(bridge.NametagBgOpacity * 100f)}%",
                OnPrimary = () => ToggleInlineDrawerById("nt_sliders_drawer"),
                InlineDrawerFactory = () => new InlineDrawerSpec
                {
                    Sliders = new[]
                    {
                        new InlineSliderDef { Label = "Scale", Min = 0.5f, Max = 2.0f, Step = 0.05f, Get = () => bridge.NametagScale, Set = v => { bridge.NametagScale = Mathf.Clamp(v, 0.5f, 2.0f); SaveAllConfig(); }, Format = v => $"{v:0.00}x" },
                        new InlineSliderDef { Label = "Height", Min = 0.30f, Max = 1.40f, Step = 0.02f, Get = () => bridge.NametagHeightOffset, Set = v => { bridge.NametagHeightOffset = Mathf.Clamp(v, 0.30f, 1.40f); SaveAllConfig(); }, Format = v => $"{v:0.00}m" },
                        new InlineSliderDef { Label = "Opacity", Min = 0f, Max = 1f, Step = 0.05f, Get = () => bridge.NametagBgOpacity, Set = v => { bridge.NametagBgOpacity = Mathf.Clamp01(v); SaveAllConfig(); }, Format = v => $"{Mathf.RoundToInt(v * 100f)}%" }
                    }
                },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_show_platform",
                Title = "Nametags: Show Platform Icon",
                Category = "Nametags",
                Initial = "P",
                IsToggle = true,
                IsOn = () => bridge.NametagShowPlatform,
                StatusText = () => "Steam / Quest / Oculus / PC badge",
                OnPrimary = () => { bridge.NametagShowPlatform = !bridge.NametagShowPlatform; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_show_distance",
                Title = "Nametags: Show Distance (m)",
                Category = "Nametags",
                Initial = "D",
                IsToggle = true,
                IsOn = () => bridge.NametagShowDistance,
                StatusText = () => "Distance readout from camera",
                OnPrimary = () => { bridge.NametagShowDistance = !bridge.NametagShowDistance; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_show_badges",
                Title = "Nametags: Status Badges",
                Category = "Nametags",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.NametagShowBadges,
                StatusText = () => "Show [TAG], [BOT], [MENU], [MOD] pills",
                OnPrimary = () => { bridge.NametagShowBadges = !bridge.NametagShowBadges; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_show_accent_bar",
                Title = "Nametags: Left Accent Bar",
                Category = "Nametags",
                Initial = "I",
                IsToggle = true,
                IsOn = () => bridge.NametagShowAccentBar,
                StatusText = () => "Glowing vertical accent bar",
                OnPrimary = () => { bridge.NametagShowAccentBar = !bridge.NametagShowAccentBar; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "nt_dynamic_scale",
                Title = "Nametags: Dynamic Distance Scale",
                Category = "Nametags",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.NametagDynamicScale,
                StatusText = () => "Keep tags crisp near & far",
                OnPrimary = () => { bridge.NametagDynamicScale = !bridge.NametagDynamicScale; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_mods",
                Title = "Nametags: Show Mods",
                Category = "Nametags",
                Initial = "M",
                IsToggle = true,
                IsOn = () => bridge.NametagShowMods,
                StatusText = () => "Display detected community mods",
                OnPrimary = () => { bridge.NametagShowMods = !bridge.NametagShowMods; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_fpsping",
                Title = "Nametags: Show FPS & Ping",
                Category = "Nametags",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.NametagShowFpsPing,
                StatusText = () => "Color-coded FPS and ms ping readout",
                OnPrimary = () => { bridge.NametagShowFpsPing = !bridge.NametagShowFpsPing; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_color",
                Title = "Nametags: Show 0-9 Color Code",
                Category = "Nametags",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.NametagShowColorCode,
                StatusText = () => "Show Gorilla Tag RGB(0-9) code",
                OnPrimary = () => { bridge.NametagShowColorCode = !bridge.NametagShowColorCode; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_walls",
                Title = "Nametags: Through Walls",
                Category = "Nametags",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.NametagThroughWalls,
                StatusText = () => "Render nametags over geometry",
                OnPrimary = () => { bridge.NametagThroughWalls = !bridge.NametagThroughWalls; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mctags_self",
                Title = "Nametags: Show Self",
                Category = "Nametags",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.NametagShowSelf,
                StatusText = () => "Show nametag above your own rig",
                OnPrimary = () => { bridge.NametagShowSelf = !bridge.NametagShowSelf; SaveAllConfig(); },
                CanFavorite = false
            });

            // --- Overhead Mod-Menu Symbols, GT Badges, Room HUD & Extra ESP (Public for everyone) ---
            list.Add(new FeatureItem
            {
                Id = "esp_mod_symbols",
                Title = "Overhead Mod-Menu Symbols",
                Category = "Visuals & ESP",
                Initial = "O",
                IsToggle = true,
                IsOn = () => bridge.OverheadModSymbolsEnabled,
                StatusText = () => "Floating icons for Hamburbur, ii Stupid, ii Reborn & more",
                OnPrimary = () => { bridge.OverheadModSymbolsEnabled = !bridge.OverheadModSymbolsEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_mod_symbols_self",
                Title = "Overhead Symbols: Show Self",
                Category = "Visuals & ESP",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.OverheadModSymbolsShowSelf,
                StatusText = () => "Include your own rig symbol badge",
                OnPrimary = () => { bridge.OverheadModSymbolsShowSelf = !bridge.OverheadModSymbolsShowSelf; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_gt_badges",
                Title = "Official GT Rare Badges",
                Category = "Visuals & ESP",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.OfficialGtBadgesEnabled,
                StatusText = () => "Admin, Mod Stick, Finger Painter, AA Creator, Illustrator",
                OnPrimary = () => { bridge.OfficialGtBadgesEnabled = !bridge.OfficialGtBadgesEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_gt_badge_toast",
                Title = "Rare Badge Join Toast",
                Category = "Visuals & ESP",
                Initial = "J",
                IsToggle = true,
                IsOn = () => bridge.OfficialGtBadgeJoinToast,
                StatusText = () => "Alert toast when a rare badge player is detected",
                OnPrimary = () => { bridge.OfficialGtBadgeJoinToast = !bridge.OfficialGtBadgeJoinToast; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_flagged_mod_toast",
                Title = "Flagged Menu Join Toast",
                Category = "Visuals & ESP",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.FlaggedModJoinToast,
                StatusText = () => "DTASLOI-style alert when a flagged menu joins",
                OnPrimary = () => { bridge.FlaggedModJoinToast = !bridge.FlaggedModJoinToast; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_autoscan_c68",
                Title = "Auto-Scan Console 68 Users",
                Category = "Visuals & ESP",
                Initial = "A",
                IsToggle = true,
                IsOn = () => console != null && console.AutoScanConsoleUsers,
                StatusText = () => "Ping isusing on room/player join",
                OnPrimary = () => { if (console != null) { console.AutoScanConsoleUsers = !console.AutoScanConsoleUsers; SaveAllConfig(); } },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_c68_beacons",
                Title = "Console 68 Sky Beacons",
                Category = "Visuals & ESP",
                Initial = "L",
                IsToggle = true,
                IsOn = () => console != null && console.ConsoleUserBeaconsEnabled,
                StatusText = () => "Flash menu-colored sky beams on detect",
                OnPrimary = () => { if (console != null) { console.ConsoleUserBeaconsEnabled = !console.ConsoleUserBeaconsEnabled; SaveAllConfig(); } },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "esp_room_hud",
                Title = "Room & Mod Summary HUD",
                Category = "Visuals & ESP",
                Initial = "H",
                IsToggle = true,
                IsOn = () => bridge.RoomSummaryHudEnabled,
                StatusText = () => "Live room code, players, menus & playtime",
                OnPrimary = () => { bridge.RoomSummaryHudEnabled = !bridge.RoomSummaryHudEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_box_3d",
                Title = "3D Bounding Box ESP",
                Category = "Visuals & ESP",
                Initial = "X",
                IsToggle = true,
                IsOn = () => bridge.BoxEspEnabled,
                StatusText = () => "Through-wall 3D boxes (red when tagged)",
                OnPrimary = () => { bridge.BoxEspEnabled = !bridge.BoxEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_tracers",
                Title = "Hand / Screen Tracers",
                Category = "Visuals & ESP",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.TracersEspEnabled,
                StatusText = () => "Snaplines from right hand to players",
                OnPrimary = () => { bridge.TracersEspEnabled = !bridge.TracersEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_skeleton",
                Title = "Skeleton / Bone ESP",
                Category = "Visuals & ESP",
                Initial = "K",
                IsToggle = true,
                IsOn = () => bridge.SkeletonEspEnabled,
                StatusText = () => "Head-spine-arm bone lines through walls",
                OnPrimary = () => { bridge.SkeletonEspEnabled = !bridge.SkeletonEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_gamesense_rings",
                Title = "Hand-Tap Gamesense Rings",
                Category = "Visuals & ESP",
                Initial = "R",
                IsToggle = true,
                IsOn = () => bridge.GamesenseRingsEnabled,
                StatusText = () => "Expanding colored rings on player hand taps",
                OnPrimary = () => { bridge.GamesenseRingsEnabled = !bridge.GamesenseRingsEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "esp_ghost_reactor",
                Title = "Ghost Reactor Object ESP",
                Category = "Visuals & ESP",
                Initial = "G",
                IsToggle = true,
                IsOn = () => bridge.GhostReactorEspEnabled,
                StatusText = () => "Cores, Critters & Resources through walls",
                OnPrimary = () => { bridge.GhostReactorEspEnabled = !bridge.GhostReactorEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });

            // --- custom Visual Mods Suite ---
            list.Add(new FeatureItem
            {
                Id = "vis_arraylist",
                Title = "Advanced ArrayList (Theme Matched)",
                Category = "Visuals & ESP",
                Initial = "A",
                IsToggle = true,
                IsOn = () => bridge.VisualArrayListEnabled,
                StatusText = () => "Auto-sorted by width · matches active Menu Theme",
                OnPrimary = () => { bridge.VisualArrayListEnabled = !bridge.VisualArrayListEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_quick_room_join_hud",
                Title = "Top-Right Room Join HUD",
                Category = "Visuals & ESP",
                Initial = "J",
                IsToggle = true,
                IsOn = () => bridge.QuickRoomJoinHudEnabled,
                StatusText = () => "Type room code top-right -> join & bots auto-follow",
                OnPrimary = () =>
                {
                    bridge.QuickRoomJoinHudEnabled = !bridge.QuickRoomJoinHudEnabled;
                    config.QuickRoomJoinHud = bridge.QuickRoomJoinHudEnabled;
                    SaveAllConfig();
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_arraylist_lower",
                Title = "ArrayList: Lowercase Mode",
                Category = "Visuals & ESP",
                Initial = "l",
                IsToggle = true,
                IsOn = () => bridge.VisualArrayListLowercase,
                StatusText = () => "Render active module names in lowercase",
                OnPrimary = () => { bridge.VisualArrayListLowercase = !bridge.VisualArrayListLowercase; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "vis_arraylist_side",
                Title = "ArrayList: Align Right Side",
                Category = "Visuals & ESP",
                Initial = "R",
                IsToggle = true,
                IsOn = () => bridge.VisualArrayListRightSide,
                StatusText = () => bridge.VisualArrayListRightSide ? "Right side (stripe on right)" : "Left side (stripe on left)",
                OnPrimary = () => { bridge.VisualArrayListRightSide = !bridge.VisualArrayListRightSide; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "vis_watermark",
                Title = "Watermark Pill",
                Category = "Visuals & ESP",
                Initial = "W",
                IsToggle = true,
                IsOn = () => bridge.VisualWatermarkEnabled,
                StatusText = () => "Top-left pill: Banana Botter | FPS | Ping | Room",
                OnPrimary = () => { bridge.VisualWatermarkEnabled = !bridge.VisualWatermarkEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_chams",
                Title = "Player Chams (X-Ray Glow)",
                Category = "Visuals & ESP",
                Initial = "C",
                IsToggle = true,
                IsOn = () => bridge.VisualChamsEnabled,
                StatusText = () => $"Color: {BotBridgeClient.VisualChamsColorLabels[Mathf.Clamp(bridge.VisualChamsColorMode, 0, BotBridgeClient.VisualChamsColorLabels.Length - 1)]}",
                OnPrimary = () => { bridge.VisualChamsEnabled = !bridge.VisualChamsEnabled; SaveAllConfig(); },
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "CHAMS COLOR MODE",
                    GetOptions = () => BotBridgeClient.VisualChamsColorLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.VisualChamsColorMode, 0, BotBridgeClient.VisualChamsColorLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.VisualChamsColorMode = Mathf.Clamp(idx, 0, BotBridgeClient.VisualChamsColorLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_corner_box",
                Title = "2D Corner-Box ESP",
                Category = "Visuals & ESP",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.VisualCornerBoxEspEnabled,
                StatusText = () => "Crisp L-bracket corner boxes on players",
                OnPrimary = () => { bridge.VisualCornerBoxEspEnabled = !bridge.VisualCornerBoxEspEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_hand_trails",
                Title = "Hand Trails & Motion Ribbons",
                Category = "Visuals & ESP",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.VisualHandTrailsEnabled,
                StatusText = () => $"Color: {BotBridgeClient.VisualHandTrailColorLabels[Mathf.Clamp(bridge.VisualHandTrailsColorMode, 0, BotBridgeClient.VisualHandTrailColorLabels.Length - 1)]}",
                OnPrimary = () => { bridge.VisualHandTrailsEnabled = !bridge.VisualHandTrailsEnabled; SaveAllConfig(); },
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "HAND TRAILS COLOR",
                    GetOptions = () => BotBridgeClient.VisualHandTrailColorLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.VisualHandTrailsColorMode, 0, BotBridgeClient.VisualHandTrailColorLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.VisualHandTrailsColorMode = Mathf.Clamp(idx, 0, BotBridgeClient.VisualHandTrailColorLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_hand_trails_all",
                Title = "Hand Trails: All Players",
                Category = "Visuals & ESP",
                Initial = "T",
                IsToggle = true,
                IsOn = () => bridge.VisualHandTrailsAllPlayers,
                StatusText = () => "Apply motion ribbons to everyone in lobby",
                OnPrimary = () => { bridge.VisualHandTrailsAllPlayers = !bridge.VisualHandTrailsAllPlayers; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "vis_target_hud",
                Title = "Target Info HUD",
                Category = "Visuals & ESP",
                Initial = "I",
                IsToggle = true,
                IsOn = () => bridge.VisualTargetHudEnabled,
                StatusText = () => "Bottom-center lock-on player card",
                OnPrimary = () => { bridge.VisualTargetHudEnabled = !bridge.VisualTargetHudEnabled; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "vis_mini_radar",
                Title = "Mini 2D Lobby Radar",
                Category = "Visuals & ESP",
                Initial = "R",
                IsToggle = true,
                IsOn = () => bridge.VisualMiniRadarEnabled,
                StatusText = () => "Bottom-left radar rotated to look yaw",
                OnPrimary = () => { bridge.VisualMiniRadarEnabled = !bridge.VisualMiniRadarEnabled; SaveAllConfig(); },
                CanFavorite = true
            });

            // --- World & Camera FX ---
            list.Add(new FeatureItem
            {
                Id = "wc_world_theme",
                Title = "World & Sky Theme",
                Category = "World & Cam",
                Initial = "W",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.VisualWorldThemeLabels[Mathf.Clamp(bridge.VisualWorldTheme, 0, BotBridgeClient.VisualWorldThemeLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "WORLD & SKY THEME",
                    GetOptions = () => BotBridgeClient.VisualWorldThemeLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.VisualWorldTheme, 0, BotBridgeClient.VisualWorldThemeLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.VisualWorldTheme = Mathf.Clamp(idx, 0, BotBridgeClient.VisualWorldThemeLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "wc_no_fog",
                Title = "Disable Fog",
                Category = "World & Cam",
                Initial = "F",
                IsToggle = true,
                IsOn = () => bridge.VisualNoFog,
                StatusText = () => "Clear distance fog across all maps",
                OnPrimary = () => { bridge.VisualNoFog = !bridge.VisualNoFog; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "wc_fullbright",
                Title = "Fullbright",
                Category = "World & Cam",
                Initial = "B",
                IsToggle = true,
                IsOn = () => bridge.VisualFullbright,
                StatusText = () => "Maximum flat ambient lighting",
                OnPrimary = () => { bridge.VisualFullbright = !bridge.VisualFullbright; SaveAllConfig(); },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "wc_foot_sparkles",
                Title = "Footstep Sparkles (WalkSim)",
                Category = "World & Cam",
                Initial = "S",
                IsToggle = true,
                IsOn = () => bridge.VisualFootstepParticles,
                StatusText = () => "Lavender star bursts under footsteps",
                OnPrimary = () => { bridge.VisualFootstepParticles = !bridge.VisualFootstepParticles; SaveAllConfig(); },
                CanFavorite = false
            });
            list.Add(new FeatureItem
            {
                Id = "wc_pc_fov",
                Title = "PC Custom FOV",
                Category = "World & Cam",
                Initial = "V",
                IsToggle = true,
                IsOn = () => bridge.VisualPcFovEnabled,
                StatusText = () => $"FOV {Mathf.RoundToInt(bridge.VisualPcFov)}° (PC only)",
                OnPrimary = () => { bridge.VisualPcFovEnabled = !bridge.VisualPcFovEnabled; SaveAllConfig(); },
                InlineDrawerFactory = () => new InlineDrawerSpec
                {
                    Sliders = new[]
                    {
                        new InlineSliderDef { Label = "FOV", Min = 60f, Max = 120f, Step = 1f, Get = () => bridge.VisualPcFov, Set = v => { bridge.VisualPcFov = Mathf.Clamp(v, 60f, 120f); SaveAllConfig(); }, Format = v => $"{Mathf.RoundToInt(v)}°" }
                    }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "wc_third_person",
                Title = "PC 3rd-Person Orbit Cam",
                Category = "World & Cam",
                Initial = "3",
                IsToggle = true,
                IsOn = () => bridge.VisualThirdPersonCamEnabled,
                StatusText = () => $"Dist {bridge.VisualThirdPersonDist:0.0}m (auto-yields on V 1st-person)",
                OnPrimary = () => { bridge.VisualThirdPersonCamEnabled = !bridge.VisualThirdPersonCamEnabled; SaveAllConfig(); },
                InlineDrawerFactory = () => new InlineDrawerSpec
                {
                    Sliders = new[]
                    {
                        new InlineSliderDef { Label = "Distance", Min = 1.4f, Max = 5.0f, Step = 0.1f, Get = () => bridge.VisualThirdPersonDist, Set = v => { bridge.VisualThirdPersonDist = Mathf.Clamp(v, 1.4f, 5.0f); SaveAllConfig(); }, Format = v => $"{v:0.0}m" }
                    }
                },
                CanFavorite = true
            });
            list.Add(new FeatureItem
            {
                Id = "wc_crosshair",
                Title = "Custom Crosshair",
                Category = "World & Cam",
                Initial = "+",
                IsToggle = false,
                ActionLabel = () => "Pick",
                StatusText = () => BotBridgeClient.VisualCrosshairLabels[Mathf.Clamp(bridge.VisualCrosshairMode, 0, BotBridgeClient.VisualCrosshairLabels.Length - 1)],
                DropdownFactory = () => new DropdownSpec
                {
                    Title = "CUSTOM CROSSHAIR",
                    GetOptions = () => BotBridgeClient.VisualCrosshairLabels,
                    GetSelectedIndex = () => Mathf.Clamp(bridge.VisualCrosshairMode, 0, BotBridgeClient.VisualCrosshairLabels.Length - 1),
                    OnSelectIndex = idx => { bridge.VisualCrosshairMode = Mathf.Clamp(idx, 0, BotBridgeClient.VisualCrosshairLabels.Length - 1); SaveAllConfig(); }
                },
                CanFavorite = false
            });
        }
    }
}
