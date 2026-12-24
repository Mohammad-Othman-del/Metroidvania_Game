# Spark (MT-09): model notes

Version 2, 23 December 2026. Built from the five concept sheets (`Spark_v1.0` to `Spark_v1.0_5`). About 43,000 triangles, plus 4 for the arc effect. One texture set: a 4096 base colour and 2048 maps, plus a 1024 texture for the electric arc. 1.90 m to the top of the head, 1.94 m to the antenna tips, 1.18 m wide. The origin is on the ground between the feet.

The height was not on the sheets. 1.90 m is a proposal, next to the Line Worker (1.80 m) and the War Prototype (2.70 m).

Changed in version 2, from the new head, chest and shoulder pad sheets: the eye is sunk into the helmet, the chest is pushed forward and tapers at the bottom, the hexagon core is cut into the chest plate, the shoulder pads are smaller and faceted, and the shoulders have round sockets. The arms moved 25 mm back to fit the sockets. Bone names, controls and limits are the same as in version 1.

**Fixed with the animation set:** in the earlier Unity packages the eye, the hexagon core and the glow in the cutter's nozzle faced backwards, so Unity would not have drawn them. Import the current package over the old one.

## Choices where the sheets disagree

- The head, chest, waist and shoulder pads follow the new detail sheets. Everything else follows the first two sheets.
- The head sheet draws the antennas on the ears. The other sheets draw them on the back, so they are on the back.
- The head sheet's side view shows the lens bulging a little. The eye is sunk in instead, as requested.
- The arc cutter follows the detail sheet for its parts (motor box, coil rings, prongs) and the full views for its colours (grey collar, copper leads).
- The hand has four fingers and a thumb, as in the open palm drawing.
- The side view on the sheet is three-quarter, so the true profile is worked out from all three views.
- The black hole with loose copper and black wires on the left of the chest is modelled. It fits the story: the control chip that burnt out. There is no red chip light.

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

## Clips

All clips stay in place: the movement code moves the robot. 60 fps, a key on every frame.

| Clip | Length | Loops | What happens |
|---|---|---|---|
| Idle | 3.0 s | Yes | Breathing, small sway |
| Idle_LookAround | 4.0 s | No | Turns his head and chest one way, then the other |
| Idle_CheckArms | 5.4 s | No | Lifts the hand, opens and closes it, then raises and spins the cutter |
| Run | 0.6 s | Yes | Two steps. Matches 4.9 m/s |
| Run_Start | 0.3 s | No | Idle into Run |
| Run_Stop, Run_Stop_Mirror | 0.5 s | No | Brakes on the left or the right foot, back to Idle |
| Turn_RightToLeft, Turn_LeftToRight | 0.37 s | No | Plants a foot, swings round past the camera, drives off the other way |
| Jump_Takeoff | 0.18 s | No | Push off |
| Jump_Rise, Jump_Apex, Jump_Fall | 0.6 s | Yes | Air poses, mixed by vertical speed |
| Land | 0.43 s | No | Absorbs the landing, back to Idle |
| Dash | 0.2 s | No | Ground dash, as long as the GDD's active time |
| Dash_End | 0.32 s | No | Recovery, back to Idle |

- Footsteps in Run: left foot lands at 0.0 s, right foot at 0.3 s. Use these for sounds and dust.
- The Air Dash, attacks, Wall Cling, hurt and downed clips are not made yet.

## Playing them in Unity

Three files work together:

- `Spark_Animator.controller`: holds every clip as a state. It has no transition arrows on purpose, because the script does the blending.
- `SparkAnimator.cs`: picks the clip, blends to it and turns the robot. It does not move him.
- `SparkTestMover.cs`: a stand-in player on a flat, endless floor, to try the clips. Remove it when your own controller is ready.

### Try it

1. Drag `Spark.fbx` into the scene. Look at him with a camera that points along +Z, so right on screen is +X.
2. On his Animator component, set Controller to `Spark_Animator`.
3. Add the component `SparkTestMover`. It adds `SparkAnimator` too.
4. Press Play. A and D or the arrows run, Space jumps (hold for higher), Left Shift dashes. Leave him alone for 4 to 8 seconds and he looks around or checks his arms.

### Use it with your own controller

```csharp
// every frame, in Update, after the movement is worked out
spark.SetMotion(direction, velocity, grounded);   // direction: -1, 0 or 1, what the player is pressing

// on the frame a ground dash starts
spark.Dash();
```

- Do not rotate or flip the robot in your own code. `SparkAnimator` turns him. `SnapFacing(1)` or `SnapFacing(-1)` turns him at once, for spawning and room changes.
- Put your collider and movement on a parent object and Spark under it, so the turn does not rotate them.
- Set Jump Speed on the component to your jump's starting speed, and Dash Time to your dash's length.
- The run speeds up and slows down with the velocity, so the feet match from about 2.5 to 7.8 m/s.
- The turn was made for a run at 4.9 m/s that brakes and speeds up at 40 m/s². With very different numbers the planted foot slides a little.
- `SetPower(true)` shows the electric arc. It is off when the game starts.
- When a blend would push a foot under the floor, the script lifts the body by that much for a few frames. It uses the height of the robot's own origin as the floor.
- For online play, send `Current` and `Facing`, or call `SetMotion` with the other player's direction, velocity and grounded state.

These were tested by running the scripts outside Unity on the exported clips. They have not been opened in Unity itself.

## Animate in Blender (4.5 LTS or newer)

1. Open `Spark.blend`, select the rig, go to Pose Mode and keyframe. Each action becomes one clip.
2. In the Scripting tab, run `export_to_unity.py`. It writes `Spark.fbx` next to the .blend with every action, with the controls baked in. Replace the FBX in Unity with it, keeping the .meta file. The .meta file lists the clips, so add each new one with the + button in the FBX's Animation tab, and add it to `Spark_Animator` as a state.

If you import the FBX back into Blender, its importer connects some bones to their parents and hides their position keys. The FBX itself is correct. Keep working in the .blend.

`Outline_PreviewOnly` is only for Blender and is never exported.

## Unity 6 (URP)

- Files go to `Assets/_Project/Art/Characters/Spark/`, scripts to `Assets/_Project/Scripts/Player/`. The rig type is Generic.
- `Arc_Mesh` is visible on import. `SparkAnimator` hides it. Show it with `SetPower(true)` only while the cutter is powered (light attack, short-range shot, Power Surge).
- While powered, also swap `M_Spark_Coil` for `M_Spark_Coil_Powered`. Bloom adds the halo.
- `M_Spark_Eye`, `M_Spark_Core` (chest hexagon and antenna tips) and `M_Spark_Coil` are separate. Set their emission to black for the downed state, or drive the core from the charge meter.
- All glows are cyan. Orange stays reserved for danger; the copper parts do not glow.
- Sparks, bolts and dash trails are not included. Make them as particles.
- The base colour imports at 4096. Set its Max Size to 2048 if you need the memory.
- No collider is included. A capsule about 1.9 m tall is enough for movement.
- No vertex is split by hard edges, so an inverted-hull outline has no gaps. Leave the outline off `M_Spark_Arc`.

If materials are not assigned: select the FBX, open the Materials tab and drag each material onto the matching name.
