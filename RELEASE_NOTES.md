Changelog vs. 1.10.9

```diff
ADDED:
+ Spider Pounce / Lunge (LeftAlt default, rebindable) with crouch wind-up and directional surface stick onto walls, ramps, trees, or ceilings
+ Synced Spider Skitter Footstep SFX (vanilla RPC_PlayHandTap synced to procedural limb touchdowns, toggleable and saved in config)
+ Top-right collapsible Room Joiner HUD with Existing Only vs Join / Create mode, Leave Room button, live player count, auto bot-follow, and color-coded Photon error reporting (ROOM FULL, NOT FOUND, ROOM CLOSED, SERVER FULL, etc.)
+ Silent Stalker Creep (Left Ctrl in Spider Mode) with 0.37m low predatory crouch, 1.8 m/s slow-motion steps, widened stance, and muted footsteps
+ Sideways Crab-Spider Scuttle (A/D strafe) keeping the spider facing forward on floors, walls, and ceilings with wider square stance, snappier lateral cadence, lean, and scissor splay
+ Spider Skid-Stop Brake with wide 4-leg braking slide, chest recoil, claw vibration, and rapid skitter taps after Shift sprinting
+ Charged Jumping-Spider Super-Leap (tap Space for normal hop or hold Space 0.14s-0.65s to coil tight and launch high onto roofs, branches, walls, or ceilings)

CHANGED:
+ Smooth Standing <-> Spider transitions (0.28s enter / 0.26s exit) across body height, pitch, wall-normal unwind, 4-limb poses, head pitch, wrist/ankle rotations, and knee IK pole handoff
+ Real-spider alternating diagonal-pair walk gait (FL+BR <-> FR+BL with metachronal rear delay) replacing chaotic per-limb stepping
+ Shift sprint surge in Spider Mode (4.4 walk -> 9.2 sprint) scaling alternating leg cadence, jump/air steering, and torso sway proportionally
+ Jump-to-any-surface latching preserving launch surface rotation and predictively pre-aligning into the next wall, ramp, tree, ceiling, or floor
+ Bent and widened upright standing/walking/sprinting upper arms (+/-0.38m out, -0.70m down, +0.10-0.12m forward) for cleaner separation from legs
+ Automatic config persistence across enabled/disabled toggles and keybinds (including NoliStar and DualConsoleCompat flags)

FIXED:
+ Fixed spider jump takeoff reliability using an airborne tucked limb pose so hand colliders never pin the rig to the floor or wall
+ Fixed rear spider legs trailing or pushing backward during walking and sprinting
+ Fixed spider rigs snapping sideways onto walls before legs climb; front legs now reach onto walls and ledges first with smooth foot-driven torso follow-through
+ Fixed Room Joiner breaking NetworkSystem via raw PhotonNetwork.Disconnect; now uses native NetworkSystem.ReturnToSinglePlayer and ConnectToRoom / AttemptToJoinSpecificRoomWithCallback
```
