# Spark (MT-09): model notes

Built from the two concept sheets (`Spark_v1.0`). About 38,700 triangles, plus 4 for the arc effect. One texture set: a 4096 base colour and 2048 maps, plus a 1024 texture for the electric arc. 1.90 m to the top of the head, 1.94 m to the antenna tips, 1.17 m wide. The origin is on the ground between the feet.

The height was not on the sheets. 1.90 m is a proposal, next to the Line Worker (1.80 m) and the War Prototype (2.70 m).

## Choices where the sheets disagree

- The arc cutter follows the detail sheet for its parts (motor box, coil rings, prongs) and the full views for its colours (grey collar, copper leads).
- The hand has four fingers and a thumb, as in the open palm drawing.
- The side view on the sheet is three-quarter, so the true profile is worked out from all three views.
- The black hole with loose wires on the left of the chest is modelled. It fits the story: the control chip that burnt out. There is no red chip light.

## Bones

The arms, body and head use the Line Worker's names. The legs do not: they bend back like a bird's and have one more joint, so Line Worker and Mixamo clips do not fit. All values are Blender values, 0 = the pose in the front view. In Unity, X angles keep their sign, but Y and Z angles and X positions flip.

| Bone | Moves | Animate |
|---|---|---|
| Root | Whole robot | Leave alone, move the object instead |
| Hips | Everything above the legs | Position for bob and crouch, rotation for lean |
| Spine, Chest, Neck | Upper body. The waist and neck bend | Small rotations, up to about 12 degrees each |
| Head | Head | X -24 to 16, Y -60 to 60, Z -14 to 14 |
| Shoulder_L / _R | Whole arm | Small shrugs |
| Pad_L / _R | Shoulder pads | Automatic in Blender |
| UpperArm_L / _R | Arm | X: negative swings forward and up. Z: raises it sideways, positive on the right arm, negative on the left |
| LowerArm_L / _R | Elbow | X: negative bends. Left -95 to 48, right -95 to 60 |
| Hand_L; Thumb, Index, Middle, Ring, Pinky _01 to _03 | Left hand | Fingers X: positive curls |
| Hand_R | The whole cutter | Y: spins it. 90 degrees shows both prongs to a side-on camera |
| Cutter_Head | Front of the cutter | Y position, -0.026 (recoil) to 0.022 m |
| Prong_Outer, Prong_Inner | Prongs | X: positive opens |
| UpperLeg, MidLeg, LowerLeg, Foot | Legs, top to bottom | Driven by the foot controls. MidLeg X -46 to 66, LowerLeg X -74 to 60 |
| Toe and Claw, _Outer, _Middle, _Inner | Three toes per foot | X: positive grips |
| Antenna_L / _R, Wires | Coil rods, loose chest wires | Sway, X and Z |
| WaistPiston, WaistRod, AnklePiston, AnkleRod | Pistons | Automatic in Blender |
| Arc | Electric arc | Scale and Y rotation, to flicker |
| Cutter_Tip | Nothing: just in front of the nozzle | Cutter hitbox, shot and Power Surge spawn point |
| Antenna_Tip_L / _R | Nothing | Power Surge sparks |
| Palm_L | Nothing: left palm | Interact point, held objects |

The Blender rig enforces the ranges for the head, elbows, MidLeg, LowerLeg and Cutter_Head. Unity enforces none of them.

## Controls (Blender only, never exported)

| Control | What it does |
|---|---|
| IK_Foot_L / _R, Pole_Knee_L / _R | Plant the feet, point the knees |
| Hock_L / _R | X: leans the lower leg while the foot stays planted, -10 to 30 |
| Claws_L / _R | X: 60 grips, -45 lifts the claws |
| Fist_L | X: 0 relaxed, 90 fist, -25 open |
| Prongs | X: opens both prongs, up to 40 |
| IK_Hand_L / _R, Pole_Elbow_L / _R | The same for the arms (off by default). The right one sits at the cutter tip |

Properties on the rig object, 0 to 1:

- `ik_leg_L`, `ik_leg_R`: 1 = foot controls (default). Use 0 for jumps, dashes and Wall Cling, where rotating the leg bones by hand is easier.
- `ik_arm_L`, `ik_arm_R`: 0 = rotate by hand (default, best for swings).
- `auto_pads`: the pads swing clear when an arm goes up. Default 1.
- `power` (coil and arc) and `lights`: previews only.

With the feet planted, the hips can drop 0.30 m and rise 0.10 m, each foot can step 0.4 m forward and back, and lift 0.3 m.

The leg bones, fingers, claws, arm controls, markers and helpers are hidden at first. Show them in the armature's Bone Collections panel.

### Poses to start from

| Pose | Settings |
|---|---|
| Cutter strike | Hips 0.17 m down, 0.10 m forward. Right foot 0.40 m forward, left foot 0.28 m back. Hips X 8, Y 12; Spine X 6, Y 8; Chest X 6, Y 8. UpperArm_R X -72, LowerArm_R X -24, Hand_R Y 90, Prongs 12. UpperArm_L X 38, Z -14, LowerArm_L X -62, Fist_L 70 |
| Run | Leg controls off. Hips X 14. UpperLeg_L X -62, MidLeg_L 26, LowerLeg_L -8. UpperLeg_R X 28, MidLeg_R -14, LowerLeg_R 22, Foot_R 30. Arms opposite the legs, elbows near -60 |
| Wall Cling | Leg controls off. Hips X -10. UpperLeg_L X -78, MidLeg_L 26, Foot_L -34. UpperLeg_R X -34, MidLeg_R 26, LowerLeg_R -18, Foot_R -54. Toes X 20, claws X 26. UpperArm_L X -148 |

## Animate in Blender (4.5 LTS or newer)

1. Open `Spark.blend`, select the rig, go to Pose Mode and keyframe. Each action becomes one clip.
2. In the Scripting tab, run `export_to_unity.py`. It writes `Spark.fbx` next to the .blend with every action, with the controls baked in. Replace the FBX in Unity with it, keeping the .meta file.

If you import the FBX back into Blender, its importer connects some bones to their parents and hides their position keys. The FBX itself is correct. Keep working in the .blend.

`Outline_PreviewOnly` is only for Blender and is never exported.

## Unity 6 (URP)

- Files go to `Assets/_Project/Art/Characters/Spark/`. The rig type is Generic.
- `Arc_Mesh` is visible on import: turn it off, and on only while the cutter is powered (light attack, short-range shot, Power Surge).
- While powered, also swap `M_Spark_Coil` for `M_Spark_Coil_Powered`. Bloom adds the halo.
- `M_Spark_Eye`, `M_Spark_Core` (chest hexagon and antenna tips) and `M_Spark_Coil` are separate. Set their emission to black for the downed state, or drive the core from the charge meter.
- All glows are cyan. Orange stays reserved for danger; the copper parts do not glow.
- Sparks, bolts and dash trails are not included. Make them as particles.
- The base colour imports at 4096. Set its Max Size to 2048 if you need the memory.
- No collider is included. A capsule about 1.9 m tall is enough for movement.
- No vertex is split by hard edges, so an inverted-hull outline has no gaps. Leave the outline off `M_Spark_Arc`.

If materials are not assigned: select the FBX, open the Materials tab and drag each material onto the matching name.
