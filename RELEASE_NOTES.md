Changelog vs. 1.10.8

```diff
ADDED:
+ Optional "Spider Wall-Climb & Surface IK" toggle in the Legs tab (saved in config) for 3D wall climbing, upside-down ceiling crawling, front-legs-first wall/slope attachment, and per-foot uneven-ground raycasting
+ 31 Hz spider surface sync over IPC (upper/lower surface rotations, contact normals, and all 4 world-space limb targets) rendered server-side in Modes 120 and 124
+ NumpadPeriod (NUM DEL) and Numpad0-9 keybind mappings plus Delete, Home, End, PageUp, and PageDown quick-preset options
+ Selftest #98 verifying Spider wall transitions, upside-down ceiling crawling, and uneven-ground per-foot IK across Modes 120 and 124

CHANGED:
+ Rebound Spider Mode default hotkey from LeftCtrl+S to I (automatically migrates saved LeftCtrl+S bindings to I) and removed the hardcoded Ctrl+S fallback and S-key suppression
+ Rebuilt Spider Mode across Modes 120, 124, 78/79, and solo WalkSim using world-space floor-planted limbs, 0.54m body suspension at 76 deg pitch, delayed rear-leg yaw (clamped +/-42 deg), and a 4-limb metachronal stepping wave
+ Inverted forward-knee IK elbow poles during Spider mode so vanilla GorillaIK bends the back knees upward into a high inverted-V spider arch (and outward/downward off walls and ceilings)
+ Lowered standing and walking upper arms across Mode 124, Mode 78/79, and WalkSim (-0.74 Idle, -0.72 Walk, -0.68 Sprint; Mode 120 weld drop -0.72) with fuller forward/back swing (0.24 Walk / 0.30 Sprint)
+ Hardened MenuConfig.Save with temp-file replace/copy fallback to direct write, isolated backup writes, bool return status, and explicit error logging
+ Updated Selftest #96 to verify floor-planted spider limbs, delayed rear-leg yaw + catch-up, inverted Spider IK poles, and long/low swinging walking arms

FIXED:
+ Fixed back spider feet floating up into the air behind the torso by converting world-space floor contacts into body-local hand coordinates
+ Fixed missing else guard on Mode 124 Spider block so welded emotes are never overwritten by spider leg math
+ Fixed config saves silently failing or skipping BananaKeybinds by isolating each subsystem WriteToConfig inside Plugin.SaveAllConfigNow, hooking Application.quitting, and adding BananaKeybinds.WriteToConfig to the FloatingMenuUI fallback
+ Fixed Unity 6 New Input System conflicts in BananaKeybinds by returning immediately from Keyboard.current instead of falling through to legacy Input.GetKeyDown/GetKey
+ Fixed keybind UI rows and OnKeyboardTextInput so capturing/selecting Delete saves immediately and refreshes the row label without leaking keys into text inputs
```