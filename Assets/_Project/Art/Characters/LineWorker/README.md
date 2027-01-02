# Line Worker: model notes

Built from the two concept sheets. About 16,600 triangles, one 2048 texture set, plus a 1024 glow texture for the wrench. 1.80 m tall, as tall as an adult (concept prompt). The origin is on the ground between the feet.

The wrench is on the robot's **left** arm, as in the front view and the action pose. The side and back views on the sheet draw it mirrored.

It is also the base for the Furnace Worker (Enemy Roster: same AI and model, new look). The forearms, wrench and hand are separate pieces inside the mesh, so they can be swapped in Blender.

## Bones

All parts are rigid, except the hose, which bends with the left elbow. In every hinge bone, X is the axis that bends. All values below are Blender values. In Unity, X angles keep their sign, but Y and Z angles and X positions flip.

| Bone | Moves | Animate |
|---|---|---|
| Root | Whole robot | Leave alone, move the object instead |
| Hips | Everything above the legs, plus the leg roots | Position for bob and crouch, rotation for lean |
| Spine, Chest, Neck, Head | Upper body | Small rotations, up to about 15 degrees each. Head Y turns the head |
| Shoulder_L / _R | Shoulder joint, pad and arm | Small shrugs |
| Pad_L / Pad_R | Shoulder pads | Automatic in Blender, or rotate Z |
| UpperArm_L / _R | Arm | X: negative swings forward and up (-164 is overhead) |
| LowerArm_L / _R | Elbow | X, -110 to 8 degrees (negative bends) |
| Hand_L | The whole wrench | Y: turns it. 90 degrees shows its flat side to a side-on camera |
| Wrench_Jaw | Moving jaw | X position, -0.008 to 0.076 m (positive closes) |
| Wrench_Worm | Adjuster screw | X spin |
| Wrench_Tip | Nothing: marks the jaw opening | Attach the hitbox, sparks and glow light here |
| Hand_R | Right hand | Any |
| Thumb, Index, Middle, Ring, Pinky | Fingers, right hand only | X: positive curls |
| UpperLeg_L / _R, LowerLeg_L / _R | Legs | Driven by the foot controls. Knee X, -6 to 110 degrees |
| Foot_L / _R, Toe_L / _R | Feet | Toe X, -45 to 20 degrees (negative lifts the toes) |

Blender enforces the elbow, knee, toe and jaw limits. Unity enforces none of them.

## Controls (Blender only, never exported)

| Control | What it does |
|---|---|
| IK_Foot_L / _R | Plants the foot: move the hips and the knees follow |
| Pole_Knee_L / _R | Points the knee |
| IK_Hand_L / _R, Pole_Elbow_L / _R | The same for the arms (off by default) |
| Fist_R | X: 0 relaxed, 90 fist, -25 open hand |

Properties on the rig object, 0 to 1:

- `ik_leg_L`, `ik_leg_R`: 1 = foot controls (default), 0 = rotate the leg bones by hand.
- `ik_arm_L`, `ik_arm_R`: 0 = rotate the arm bones by hand (default, best for swings), 1 = hand controls.
- `auto_pads`: the pads swing clear when an arm goes up. Default 1.
- `alert`: previews the wrench glow.

The leg bones and arm controls are hidden at first. Show them in the armature's Bone Collections panel.

## Animate in Blender (4.5 LTS or newer)

1. Open `LineWorker.blend`, select the rig, go to Pose Mode and keyframe. Each action becomes one clip.
2. In the Scripting tab, run `export_to_unity.py`. It writes `LineWorker.fbx` next to the .blend with every action, with the controls baked in. Replace the FBX in Unity with it, keeping the .meta file.

`Outline_PreviewOnly` is only for Blender and is never exported.

## Unity 6 (URP)

- Files go to `Assets/_Project/Art/Characters/LineWorker/`. The rig type is Generic, like the other enemies.
- Humanoid is possible, for example to reuse Mixamo clips: the skeleton has every bone Unity requires. This has not been tested. Humanoid clips do not move the pads, the jaw or the screw.
- Attack telegraph: raise the arm and swap `M_LineWorker_Wrench` for `M_LineWorker_Wrench_Alert` for at least 0.4 seconds before the swing (Enemy Roster rule). Turn on Bloom to get the halo from the concept art.
- `M_LineWorker_ChipLight` is separate so the red chip light can be switched off.
- No vertex is split by hard edges, so an inverted-hull outline has no gaps.

If materials are not assigned: select the FBX, open the Materials tab and drag each material onto the matching name.
