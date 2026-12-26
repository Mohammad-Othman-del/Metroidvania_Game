using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays Spark's clips and lets one flow into the next.
/// A new clip starts at once, on the frame it is asked for. What is left of the old pose, and the speed it was moving at, fades out on top of it.
/// Feet that stand on the floor stay where they stand until the new clip lifts them. No foot goes under the floor.
/// It never moves the game object. It only needs an Animator whose controller has one state per clip, named like the clip.
/// </summary>
public sealed class SparkPoseBlender
{
    sealed class Leg
    {
        public Transform upper, mid, lower, foot;
        public Transform[] pointBone;       // heel and ball on the foot, then one under each claw
        public Vector3[] point;
        public float kneeSide;
        public Vector3 ball, oldBall;       // ball of the foot in the model's space: on screen now, and one frame ago
        public Vector3 off, offSpeed;       // distance from the new clip's foot, fading out
        public bool follow, hold, steer; public float time, hop;
        public float drift, step = -1f, stepFrom, lift;      // attacks: how far the standing foot is from the clip's, because the game moved him
    }

    const float MinFold = 0.32f;            // hip to hock distance the leg cannot fold below
    const float StepFold = 0.26f;           // a little closer for the moment of a quick step during an attack
    const float SwordOut = 0.26f;           // the sword arm, when he breaks off an attack
    const float Limbs = 0.11f;              // arms and legs never blend faster than this, so they trail the body a little
    const float Carry = 0.5f;               // seconds his weight takes to settle over the planted feet
    const float HeadAside = 50f;            // degrees his head turns towards the camera while he lies on the floor
    const float Frame = 1f / 60f;
    readonly Animator animator;
    readonly Transform model, hips, head;
    readonly Vector3 face;                  // the way his eye points, in the head's own space
    float aside;
    readonly Transform[] bones;
    readonly bool[] limb, swordArm;
    readonly Quaternion[] poseQ, oldQ;      // what was on screen in the last frame, and in the one before
    readonly Vector3[] poseP, oldP;
    readonly Vector3[] offR, offRSpeed, offP, offPSpeed;
    readonly Leg[] legs;
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    readonly int hipsIndex;
    readonly Transform[] fingers; readonly Quaternion[] openHand; float fingersOpen;
    readonly Transform sword, wrist, cutter; readonly Transform[] leftArm; readonly Quaternion[] armA;
    float clipTip, scrape, wristTurn;      // the clip's own blade above the floor, how firmly the tip is held down, and what the wrist gives for it, in degrees
    Vector3 lastPosition; float still;
    bool fresh; float lastPace, carrySpeed, carryTime = 9f;       // his weight carrying on when he brakes into an attack
    float blendTime = 1f, blendLength = 1f, limbLength = 1f, swordLength = 1f, lastDt = Frame, floor, size = 1f;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    public float Speed = 1f;
    /// <summary>1 = nothing in his left hand: the fingers relax. 0 = they close round the spike.</summary>
    public float EmptyHand;
    /// <summary>World height of the ground at a point, or NaN if there is none. The sword tip follows it. Null = the ground is as flat as the floor under his feet.</summary>
    public Func<Vector3, float> Ground;
    /// <summary>True while the sword's tip lies on the floor.</summary>
    public bool TipOnFloor { get { return scrape > 0.5f; } }
    /// <summary>Where the tip is right now, in the world. For scrape sparks.</summary>
    public Vector3 Tip { get { return sword != null ? sword.TransformPoint(Blade[0]) : model.position; } }

    /// <summary>Point of the arc cutter, in the world.</summary>
    public Vector3 CutterTip { get { return cutter != null ? cutter.position : model.position; } }

    /// <summary>How far your code moves him forward during a wind-up, in metres, and by when, in seconds. The clips count on it, so the feet stay put.
    /// Other values work too: then he shuffles his feet once.</summary>
    static readonly Dictionary<string, Vector2> Travel = new Dictionary<string, Vector2>
    {
        { "Atk_L", new Vector2(0.42f, 0.15f) }, { "Atk_L_Run", new Vector2(0.42f, 0.15f) }, { "Atk_LL", new Vector2(0.45f, 0.15f) }, { "Atk_LLL", new Vector2(0.42f, 0.15f) },
        { "Atk_LLLL", new Vector2(0.8f, 0.52f) }, { "Atk_H", new Vector2(0.65f, 0.26f) }, { "Atk_HH", new Vector2(0.45f, 0.26f) }, { "Atk_LH", new Vector2(0.6f, 0.26f) },
        { "Atk_LLH", new Vector2(0.65f, 0.26f) }, { "Atk_HHL", new Vector2(0.45f, 0.15f) }, { "Atk_HHLL", new Vector2(0.45f, 0.15f) }, { "Atk_LLHL", new Vector2(0.5f, 0.34f) },
        { "Atk_LHL", new Vector2(0.5f, 0.34f) }, { "Atk_LHLL", new Vector2(0.7f, 0.54f) }, { "Atk_HHLLL", new Vector2(0.55f, 0.54f) }, { "Atk_LLLH", new Vector2(0.6f, 0.42f) },
        { "Atk_LHH", new Vector2(0.45f, 0.42f) }, { "Atk_Launcher", new Vector2(0.25f, 0.26f) }
    };
    // the end of the blade in the sword bone: the point, and the corner of the cutting edge
    static readonly Vector3[] Blade = { new Vector3(0.0475f, 1.198f, 0f), new Vector3(-0.0475f, 1.108f, 0f) };
    const float TipTouches = 0.02f;         // a clip whose blade is this close to the floor means it to lie on it
    const float WristGives = 50f;           // degrees

    /// <summary>He is dragging the sword behind him, so a jump or a light attack can start from there.</summary>
    public bool Drags { get { return Clip == "Run" || Clip == "Dash" || Clip == "Dash_ToRun" || Clip == "Land_ToRun" || (Clip == "Run_Start" || Clip == "Land_Hero_ToRun") && ClipTime > 0.2f || Clip != null && Clip.StartsWith("Turn"); } }
    /// <summary>The clip that fits where the sword is now: out of the run, the drag is the wind-up.</summary>
    public string Variant(string clip)
    {
        if (EmptyHand > 0.5f || !Drags || clip != "Atk_L" && clip != "Jump_Takeoff") return clip;
        return clips.ContainsKey(clip + "_Run") ? clip + "_Run" : clip;
    }
    /// <summary>When the next attack may start: seconds into the recovery. Attacks that are not in this list end the combo.</summary>
    static readonly Dictionary<string, float> NextFrom = new Dictionary<string, float>
    {
        { "Atk_L", 0.1f }, { "Atk_L_Run", 0.1f }, { "Atk_LL", 0.1f }, { "Atk_LLL", 0.1f }, { "Atk_H", 0.18f }, { "Atk_HH", 0.18f },
        { "Atk_LH", 0.18f }, { "Atk_LLH", 0.18f }, { "Atk_HHL", 0.1f }, { "Atk_HHLL", 0.1f }, { "Atk_LHL", 0.2f }, { "AirAtk_L", 0.1f },
        { "AirAtk_LL", 0.1f }, { "AirAtk_LLL", 0.1f }
    };
    public static bool NextAfter(string clip, out float recovery) { return NextFrom.TryGetValue(clip, out recovery); }
    /// <summary>Clips that play once up to this second and then repeat only what comes after it: in the air he winds up tighter and tighter, then he holds it.</summary>
    static float LoopFrom(string clip) { return clip == "PowerSurge_Air_Hold" ? 1.05f : -1f; }
    static readonly string[] Grounded = { "Atk_", "PowerSurge", "SpikeThrow", "SpikeCatch", "CutThrough", "ChargedFists", "Hit_" };

    static bool Aloft(string clip) { return clip.StartsWith("Air") || clip.Contains("_Air"); }
    /// <summary>Moves that plant his feet.</summary>
    static bool Plants(string clip) { if (Aloft(clip)) return false; foreach (string g in Grounded) if (clip.StartsWith(g)) return true; return false; }
    static float Moved(string clip, float time) { Vector2 t; return Travel.TryGetValue(clip, out t) ? t.x * Mathf.Clamp01(time / t.y) : 0f; }
    public float Length(string clip) { return clips[clip].length; }
    public bool Has(string clip) { return clips.ContainsKey(clip); }
    public bool Loops(string clip) { return clips[clip].isLooping || LoopFrom(clip) >= 0f; }
    public bool Done { get { return !Loops(Clip) && ClipTime >= clips[Clip].length - 1e-4f; } }

    /// <summary>How long the old pose takes to fade when this clip starts, in seconds.</summary>
    public float BlendInto(string clip)
    {
        if (clip.StartsWith("Idle")) return 0.22f;
        if (clip == "AirSlam_LLLH_Land") return 0.22f;               // the drill may stop at any point of its turn
        if (clip.StartsWith("AirSlam")) return clip.EndsWith("_Land") ? 0.04f : 0.06f;
        switch (clip)
        {
            case "AirDash": return 0.05f;
            case "WallJump": return 0.06f;
            case "Dash": case "Jump_Takeoff": case "Jump_Takeoff_Run": return 0.07f;
            case "Hit_Light": case "Hit_Heavy": case "Hit_Light_Back": case "Hit_Heavy_Back": case "Knockdown": return 0.08f;
            case "Land_Hero": return 0.08f;
            case "Land_Hero_ToRun": return 0.12f;
            case "PowerSurge_Fire1": case "PowerSurge_Fire2": case "PowerSurge_Fire3": return Clip == "PowerSurge_To2" || Clip == "PowerSurge_To3" ? 0.14f : 0.10f;
            case "GetUp": return Clip == "Death" ? 0.40f : 0.14f;
            case "WallCling_Grab": return 0.08f;
            case "WallCling_Loop": case "CutThrough_Hold": case "CutThrough_Slash": return 0.10f;
            case "Land": case "Land_ToRun": case "Run": return 0.12f;
            case "Jump_Apex": case "Jump_Fall": return 0.18f;
        }
        if (Plants(clip) || Aloft(clip)) return Clip != null && (Plants(Clip) || Aloft(Clip)) ? 0.10f : 0.14f;      // out of the move before it the poses match already
        return 0.16f;
    }

    public SparkPoseBlender(Animator animator)
    {
        this.animator = animator;
        model = animator.transform;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = false;       // evaluated by hand in Tick, so the order is always clip, blend, legs
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;

        Transform root = Find(model, "Root");
        if (root == null) throw new Exception("Spark: no bone called Root under " + model.name);
        var list = new List<Transform>();
        Collect(root, list);
        bones = list.ToArray(); int n = bones.Length;
        poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n];
        offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n]; limb = new bool[n]; swordArm = new bool[n];
        for (int i = 0; i < n; i++) for (Transform t = bones[i]; t != null && t != root; t = t.parent) if (t.name.StartsWith("Shoulder") || t.name.StartsWith("UpperArm") || t.name.StartsWith("UpperLeg")) { limb[i] = true; if (t.name == "UpperArm_L") swordArm[i] = true; }
        hips = Find(root, "Hips");
        hipsIndex = Array.IndexOf(bones, hips);
        var hand = new List<Transform>(); foreach (Transform t in bones) if (t.name.EndsWith("_L") && (t.name.StartsWith("Index") || t.name.StartsWith("Middle") || t.name.StartsWith("Ring") || t.name.StartsWith("Pinky") || t.name.StartsWith("Thumb"))) hand.Add(t);
        fingers = hand.ToArray(); openHand = new Quaternion[fingers.Length];
        if (clips.ContainsKey("SpikeThrow")) { Evaluate("SpikeThrow", 0.75f); for (int i = 0; i < fingers.Length; i++) openHand[i] = fingers[i].localRotation; }
        sword = Find(root, "Spike"); wrist = Find(root, "Hand_L"); cutter = Find(root, "Cutter_Tip");
        var arm = new List<Transform>(); Transform upperArm = Find(root, "UpperArm_L"); if (upperArm != null) Collect(upperArm, arm); arm.Remove(sword); arm.RemoveAll(t => t.name == "Spike_Tip");
        leftArm = arm.ToArray(); armA = new Quaternion[leftArm.Length];
        head = Find(root, "Head"); Evaluate("Idle", 0f); face = Quaternion.Inverse(head.rotation) * model.forward;
        FindLights();
        lastPosition = model.position;
        legs = new[] { MakeLeg(root, "L"), MakeLeg(root, "R") };
    }

    public void Play(string clip, float time = 0f, bool turn = false) { Play(clip, time, BlendInto(clip), turn); }

    /// <summary>Start a clip. turn = the caller wants the model to face the other way from now on.</summary>
    public void Play(string clip, float time, float blend, bool turn) { Play(clip, time, blend, turn ? Quaternion.AngleAxis(180f, Vector3.up) * model.rotation : model.rotation, turn); }

    /// <summary>Start a clip and set the model's rotation. His body stays as it is in the world and turns to the new rotation during the blend.</summary>
    public void Play(string clip, float time, float blend, Quaternion rotation, bool turn)
    {
        if (!clips.ContainsKey(clip)) { Debug.LogWarning("Spark has no clip called " + clip); return; }
        if (Clip == null)
        {
            Clip = clip; ClipTime = time; model.rotation = rotation; lastPosition = model.position; Evaluate(clip, time); blendTime = blendLength = limbLength = swordLength = 1f;
            foreach (Leg l in legs) { l.kneeSide = KneeSide(l); l.ball = l.oldBall = Ball(l); }
            for (int i = 0; i < bones.Length; i++) { poseQ[i] = oldQ[i] = bones[i].localRotation; poseP[i] = oldP[i] = bones[i].localPosition; }
            return;
        }
        int count = bones.Length; float T = Mathf.Max(0.001f, blend), TL = Mathf.Max(T, Limbs), g = Frame / Mathf.Max(lastDt, 1e-4f);
        float TS = Moves(clip) && !Moves(Clip) || Clip == "PowerSurge_To3" && clip != "PowerSurge_Hold3" ? Mathf.Max(TL, SwordOut) : TL;            // cut out of an attack: the heavy sword takes longer to come round than he does
        for (int i = 0; i < count; i++) { bones[i].localRotation = poseQ[i]; bones[i].localPosition = poseP[i]; }
        float[] stoodAt = { Low(legs[0]), Low(legs[1]) };
        var nowQ = (Quaternion[])poseQ.Clone(); var nowP = (Vector3[])poseP.Clone(); var wasQ = (Quaternion[])oldQ.Clone(); var wasP = (Vector3[])oldP.Clone();
        var nowBall = new[] { legs[0].ball, legs[1].ball }; var wasBall = new[] { legs[0].oldBall, legs[1].oldBall };
        if (turn)       // the game object turns round. The hips carry the turn, so his body stays as it was in the world.
        {
            Transform root = hips.parent; Quaternion q0 = root.rotation * nowQ[hipsIndex], q1 = root.rotation * wasQ[hipsIndex];
            Vector3 p0 = root.TransformPoint(nowP[hipsIndex]), p1 = root.TransformPoint(wasP[hipsIndex]);
            for (int j = 0; j < 2; j++) { nowBall[j] = model.TransformPoint(nowBall[j]); wasBall[j] = model.TransformPoint(wasBall[j]); }
            model.rotation = rotation;
            Quaternion back = Quaternion.Inverse(root.rotation);
            nowQ[hipsIndex] = back * q0; wasQ[hipsIndex] = back * q1; nowP[hipsIndex] = root.InverseTransformPoint(p0); wasP[hipsIndex] = root.InverseTransformPoint(p1);
            for (int j = 0; j < 2; j++) { nowBall[j] = model.InverseTransformPoint(nowBall[j]); wasBall[j] = model.InverseTransformPoint(wasBall[j]); }
        }

        bool onGround = Mathf.Abs(floor) < 0.01f, plants = Plants(clip); fresh = plants && !clip.StartsWith("Hit_"); if (!fresh) carrySpeed = 0f;
        still = 0f; foreach (Leg l in legs) { l.drift = 0f; l.step = -1f; l.lift = 0f; }

        // where the new clip is now, one frame later, and what its feet do in the next quarter of a second
        var later = new float[2, 5]; var ball0 = new Vector3[2]; var ball1 = new Vector3[2]; var nextQ = new Quaternion[count]; var nextP = new Vector3[count];
        for (int k = 1; k <= 4; k++) { Evaluate(clip, time + 0.06f * k); for (int j = 0; j < 2; j++) later[j, k] = Low(legs[j]); }
        Evaluate(clip, time + Frame);
        for (int i = 0; i < count; i++) { nextQ[i] = bones[i].localRotation; nextP[i] = bones[i].localPosition; }
        for (int j = 0; j < 2; j++) ball1[j] = Ball(legs[j]);
        Evaluate(clip, time);
        for (int j = 0; j < 2; j++) { ball0[j] = Ball(legs[j]); later[j, 0] = Low(legs[j]); }

        for (int i = 0; i < count; i++)
        {
            Quaternion q = Short(nowQ[i] * Quaternion.Inverse(bones[i].localRotation));
            if (i == hipsIndex && turn && q.w < 0.3f)       // about half a turn either way: always turn his chest past the camera (camera looks along +Z)
            {
                float up = (hips.parent.rotation * new Vector3(q.x, q.y, q.z)).y;
                if (up * model.forward.x < 0f) q = Minus(q);
            }
            Quaternion onward = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i]))) * g) * nowQ[i];          // the old movement, one frame further
            Quaternion q2 = onward * Quaternion.Inverse(nextQ[i]);
            if (q.x * q2.x + q.y * q2.y + q.z * q2.z + q.w * q2.w < 0f) q2 = Minus(q2);
            float t = swordArm[i] ? TS : limb[i] ? TL : T;
            offR[i] = Log(q); offRSpeed[i] = Calm(offR[i], (Log(q2) - offR[i]) / Frame, t, 0.4f);
            offP[i] = nowP[i] - bones[i].localPosition; offPSpeed[i] = Calm(offP[i], (nowP[i] + (nowP[i] - wasP[i]) * g - nextP[i] - offP[i]) / Frame, t, 0.12f);
        }

        bool landing = clip.StartsWith("Land") && clip != "Land_Hero_ToRun";
        for (int j = 0; j < 2; j++)
        {
            Leg l = legs[j]; l.follow = l.hold = false; l.time = l.hop = 0f;
            l.off = nowBall[j] - ball0[j]; l.offSpeed = Calm(l.off, (nowBall[j] + (nowBall[j] - wasBall[j]) * g - ball1[j] - l.off) / Frame, T, 0.12f);
            float far = Mathf.Sqrt(l.off.x * l.off.x + l.off.z * l.off.z); bool stood = landing || stoodAt[j] - floor < 0.02f, down = later[j, 0] < 0.01f, lifts = false;
            for (int k = 1; k <= 4; k++) if (later[j, k] > 0.01f) lifts = true;
            if (plants && onGround)     // attacks: a standing foot stays where it is in the world, even while the game moves him
            {
                l.follow = !(far > 0.25f && later[j, 1] > 0.01f);               // far away and about to lift: swing it round with the leg instead
                if (!l.follow) l.hop = 0.08f;
                else if (stood && down && far < 0.45f) { l.drift = l.off.z; l.off.y = l.off.z = 0f; l.offSpeed = Vector3.zero; }
                else if (far > 0.04f) l.hop = Mathf.Min(0.08f, 0.012f + far * 0.3f);
            }
            else if (clip == "Dash") l.hop = stood ? 0.06f : 0f;                     // he shoots off: both feet leave the ground
            else if (stood && down && lifts && far < 0.26f) { l.follow = l.hold = true; l.offSpeed = Vector3.zero; l.off.y = 0f; }
            else if (far <= 0.04f || (landing && down))                         // already in the right place: follow the clip's foot exactly
            {
                l.follow = true;
                if (down || later[j, 1] < 0.01f) l.offSpeed = Vector3.zero;
                if (landing && down) l.off.y = 0f;
            }
            else l.hop = Mathf.Min(0.11f, 0.012f + far * 0.4f);                 // too far away: a small step
        }
        Clip = clip; ClipTime = time; blendTime = 0f; blendLength = T; limbLength = TL; swordLength = TS;
    }

    /// <summary>Call once a frame, after the movement. floorY = world height of the ground under him.</summary>
    public void Tick(float dt, float floorY)
    {
        if (dt <= 0f) return;
        UpdateLights(dt);
        size = model.lossyScale.y; float moved = Vector3.Dot(model.position - lastPosition, model.forward) / size; lastPosition = model.position;
        if (Mathf.Abs(moved) > 1f) moved = 0f;                      // teleported
        floor = (floorY - model.position.y) / size; bool onGround = Mathf.Abs(floor) < 0.01f;
        float expected = Clip == "PowerSurge_Fire3" ? moved : Moved(Clip, ClipTime + dt * Speed) - Moved(Clip, ClipTime);        // the third shot throws him back: there his feet plough over the floor with him
        ClipTime += dt * Speed; blendTime += dt; lastDt = dt;
        if (fresh)          // he was running: his weight carries on for a moment over the planted feet
        {
            fresh = false; float brake = lastPace - moved / dt;
            if (Mathf.Abs(brake) > 0.8f && onGround) { carrySpeed = Mathf.Clamp(brake, -4.5f, 4.5f); carryTime = 0f; }
        }
        lastPace = moved / dt; carryTime += dt;
        float carry = carryTime < Carry ? carrySpeed * carryTime * Mathf.Pow(1f - carryTime / Carry, 3f) : 0f;
        Evaluate(Clip, ClipTime); clipTip = BladeLow() / size;
        bool act = Plants(Clip), stand = act && onGround;
        still = Mathf.Abs(moved) < 0.1f * dt ? still + dt : 0f;
        for (int j = 0; j < 2; j++)
        {
            Leg l = legs[j]; l.oldBall = l.ball; l.lift = 0f; float low = Low(l); Vector3 ball = Ball(l);
            // the game moves him while he attacks (the step forward): a foot on the floor stays there, and steps up again once he has stopped
            if (!stand) { l.drift = 0f; l.step = -1f; }
            else if (l.step >= 0f)
            {
                l.step += dt / 0.15f; float part = Mathf.Min(1f, l.step), m = Mathf.Clamp01((part - 0.12f) / 0.72f), s = Mathf.Sin(Mathf.PI * part);
                l.drift = l.stepFrom * (1f - m * m * (3f - 2f * m)); l.lift = 0.05f * s * s;
                if (part >= 1f) l.step = -1f;
            }
            else if (low < 0.006f)
            {
                l.drift = Mathf.Clamp(l.drift - (moved - expected), -0.6f, 0.6f);
                if ((still > 0.04f && Mathf.Abs(l.drift) > 0.06f || Mathf.Abs(l.drift) > 0.32f) && legs[1 - j].step < 0f) { l.step = 0f; l.stepFrom = l.drift; }
            }
            else l.drift *= Mathf.Max(0f, 1f - dt / 0.05f);
            if (l.hold && low > 0.008f) l.hold = false;
            if (!l.hold) l.time += dt;
            float a, b; if (Fade(l.time, limbLength, out a, out b)) l.follow = false;
            l.steer = l.follow || l.drift != 0f || carry != 0f;
            if (!l.steer) continue;
            ball.z += l.drift; ball += l.off * a + l.offSpeed * b;
            l.ball = ball;
        }
        float bodyA, bodyB, limbA, limbB, armsA, armsB; Fade(blendTime, swordLength, out armsA, out armsB); Fade(blendTime, blendLength, out bodyA, out bodyB); Fade(blendTime, limbLength, out limbA, out limbB);
        for (int i = 0; i < bones.Length; i++)
        {
            oldQ[i] = poseQ[i]; oldP[i] = poseP[i];
            float a = swordArm[i] ? armsA : limb[i] ? limbA : bodyA, b = swordArm[i] ? armsB : limb[i] ? limbB : bodyB;
            if (a > 0f) { bones[i].localRotation = Exp(offR[i] * a + offRSpeed[i] * b) * bones[i].localRotation; bones[i].localPosition += offP[i] * a + offPSpeed[i] * b; }
        }

        if (carry != 0f) hips.position += model.forward * (carry * size);
        float k = Mathf.Min(1f, blendTime / (act ? limbLength : blendLength)), arc = k < 1f ? Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.75f)) : 0f; arc *= arc;
        bool even = Mathf.Abs(model.lossyScale.x - size) < 0.02f * size;                    // squashed flat (the placeholder for being down): leave the legs alone
        if (even) foreach (Leg l in legs)
        {
            if (l.steer) Move(l, model.TransformPoint(l.ball) - l.pointBone[1].TransformPoint(l.point[1]));
            float low = Low(l) - floor, want = Mathf.Max(l.hop * arc, l.lift), up = Mathf.Max(low < want ? want - Mathf.Max(low, 0f) : 0f, low < 0f ? -low : 0f);
            if (up > 1e-5f) Move(l, Vector3.up * (up * size), l.step >= 0f || act && l.hop > 0f ? StepFold : MinFold);
        }
        float under = Mathf.Min(Low(legs[0]), Low(legs[1])) - floor;
        if (under < 0f) hips.position += Vector3.up * (-under * size);       // a leg that cannot fold further lifts the body instead

        TipToGround(dt, onGround, floorY);
        for (int i = 0; i < bones.Length; i++) { poseQ[i] = bones[i].localRotation; poseP[i] = bones[i].localPosition; }
        foreach (Leg l in legs) l.ball = Ball(l);
        // lying down he lets his head fall towards the camera (it looks along +Z), whichever way he faces: that is where his eye goes out
        bool lies = Clip == "Downed_Loop" || Clip == "Knockdown" && ClipTime > 0.7f || Clip == "Death" && ClipTime > 1.9f || Clip == "GetUp" && ClipTime < 0.2f;
        aside = Mathf.MoveTowards(aside, lies ? 1f : 0f, dt / 0.7f);
        if (aside > 0f)
        {
            Vector3 up = head.rotation * Vector3.up; float to = Vector3.Dot(Vector3.Cross(up, head.rotation * face), new Vector3(0f, 0f, -1f)) > 0f ? 1f : -1f;
            head.rotation = Quaternion.AngleAxis(to * HeadAside * aside * aside * (3f - 2f * aside), up) * head.rotation;
        }
        fingersOpen = Mathf.MoveTowards(fingersOpen, !Clip.StartsWith("SpikeThrow") && !Clip.StartsWith("SpikeCatch") && !Moves(Clip) ? EmptyHand : 0f, dt / 0.15f);
        if (fingersOpen > 0f) for (int i = 0; i < fingers.Length; i++) fingers[i].localRotation = Quaternion.Slerp(fingers[i].localRotation, openHand[i], 0.6f * fingersOpen);
    }

    /// <summary>The blade never goes through the ground, and where a clip lays its tip on the floor it stays on the floor: during blends, up and down slopes. His wrist gives.</summary>
    void TipToGround(float dt, bool onGround, float floorY)
    {
        bool lies = onGround && sword != null && EmptyHand < 0.5f && Mathf.Abs(clipTip) < TipTouches;
        scrape = Mathf.MoveTowards(scrape, lies ? 1f : 0f, dt / 0.08f);
        if (!onGround || sword == null || EmptyHand >= 0.5f) { wristTurn = 0f; return; }
        float hold = scrape * scrape * (3f - 2f * scrape), stab = Mathf.Clamp01((clipTip + 0.06f) / 0.04f), left = WristGives;       // a clip that drives the blade into the floor may do so
        float total = 0f, lowest = wristTurn - 700f * dt;              // up at once, so the blade is never in the ground; down a step it sinks quickly but softly
        for (int n = 0; n < 4; n++)
        {
            Vector3 a = sword.TransformPoint(Blade[0]), b = sword.TransformPoint(Blade[1]), low = a.y - At(a, floorY) < b.y - At(b, floorY) ? a : b, arm = low - wrist.position, ahead = new Vector3(arm.x, 0f, arm.z);
            float r = arm.magnitude, give = Mathf.Max(0f, left), flat = ahead.magnitude; if (r < 1e-3f) break;
            if (flat > 1e-3f) ahead = ahead * (1f / flat);
            float ground = At(low, floorY), rises = 0f;
            if (Ground != null) { rises = (ground - At(low - ahead * (0.3f * size), floorY)) / (0.3f * size); if (Mathf.Abs(rises) > 1.2f) rises = 0f; }     // a step is not a slope
            float gap = low.y - ground, share = gap < 0f ? stab : hold;
            if (share <= 0f || Mathf.Abs(gap) < 1e-4f) break;
            if (n == 0 && gap < 0f && flat < 0.5f * r)          // hanging almost straight down it goes round on his left, so it never flips from front to back
            {
                float down = Mathf.Clamp((ground - wrist.position.y) / r, -0.999f, 0.999f), need = Mathf.Sqrt(1f - down * down), part = flat / r, side = Mathf.Clamp01((0.5f - part) / 0.4f); side = side * side * (3f - 2f * side) * share;
                if (need > part && side > 0f)
                {
                    Vector3 to = ahead * part - model.right * ((need - part) * side), sw = (to.normalized * need + Vector3.up * down) * r; sw = arm + (sw - arm) * side;
                    Quaternion q = Quaternion.FromToRotation(arm, sw); total += Quaternion.Angle(Quaternion.identity, q); left -= 0.5f * total; wrist.rotation = q * wrist.rotation; continue;
                }
            }
            float now = Mathf.Asin(Mathf.Clamp(arm.y / r, -1f, 1f)), want = Mathf.Atan2(rises, 1f) + Mathf.Asin(Mathf.Clamp((ground - rises * flat - wrist.position.y) / (r * Mathf.Sqrt(1f + rises * rises)), -0.999f, 0.999f));
            float turn = Mathf.Clamp((want - now) * 180f / Mathf.PI * (n == 0 || gap < 0f ? share : hold > 0.999f ? 1f : 0f), -give, gap < 0f ? Mathf.Max(0f, left + 35f) : give);
            if (gap > 0f && total + turn < lowest) turn = Mathf.Min(0f, lowest - total);
            if (Mathf.Abs(turn) < 1e-3f) break;
            left -= Mathf.Abs(turn); total += turn; wrist.rotation = Quaternion.AngleAxis(turn, Vector3.Cross(arm, Vector3.up).normalized) * wrist.rotation;
        }
        wristTurn = total;
    }

    float At(Vector3 point, float floorY)
    {
        float y = Ground != null ? Ground(point) : floorY;
        return float.IsNaN(y) || Mathf.Abs(y - floorY) > 1.2f * size ? floorY : y;              // over a ledge: he holds it level
    }

    float BladeLow() { return sword == null ? 1f : Mathf.Min(sword.TransformPoint(Blade[0]).y, sword.TransformPoint(Blade[1]).y) - model.position.y; }

    /// <summary>Standing, running, jumping, landing, dashing. Without the sword his left arm then moves as in Idle_Empty and Run_Empty.</summary>
    static bool Moves(string clip) { return clip != null && (clip.StartsWith("Idle") || clip.StartsWith("Run") || clip.StartsWith("Turn") || clip.StartsWith("Land") || clip.StartsWith("Jump") || clip.StartsWith("Dash")); }

    /// <summary>How much a movement clip is running (0 to 1) and which second of Run it matches.</summary>
    float RunPart(string clip, float time, out float at)
    {
        float t = Mathf.Clamp01(time / clips[clip].length); at = time;
        if (clip == "Run_Start") { at = time - Frame; return t; }
        if (clip == "Run_Stop") { at = time + 51f * Frame; return Mathf.Clamp01(1f - 1.6f * t); }
        if (clip == "Run_Stop_Mirror") { at = time + 24f * Frame; return Mathf.Clamp01(1f - 1.6f * t); }
        if (clip == "Dash_ToRun") { at = time + 26f * Frame; return t; }
        if (clip == "Land_Hero_ToRun") { at = time - 5f * Frame; return t; }
        if (clip == "Land_ToRun") return t;
        return clip == "Run" || clip.StartsWith("Turn") ? 1f : 0f;
    }

    /// <summary>Other moves without the sword: how far his left arm hangs as in Idle_Empty, or holds on to the wall itself.</summary>
    static float EmptyPart(string clip, float t, out bool wall)
    {
        wall = clip.StartsWith("Wall");
        if (clip == "WallCling_Grab") return Mathf.Clamp01(t / 0.2f);
        if (clip == "WallCling_Loop") return 1f;
        if (clip == "WallJump") { wall = t < 0.2f; return wall ? 1f - Mathf.Clamp01((t - 0.1f) / 0.1f) : Mathf.Clamp01((t - 0.2f) / 0.2f); }
        if (clip == "GetUp") return Mathf.Clamp01((t - 0.5f) / 0.4f);
        if (clip == "Death") return 1f - Mathf.Clamp01((t - 1.2f) / 0.4f);
        if (clip == "Knockdown") return 1f - Mathf.Clamp01((t - 0.3f) / 0.3f);
        return clip.StartsWith("PowerSurge") || clip.StartsWith("Hit_") || clip == "ChargedFists" || clip == "AirDash" ? 1f : 0f;
    }

    void Evaluate(string clip, float time)
    {
        if (EmptyHand <= 0f || leftArm == null || clip.EndsWith("_Empty") || !clips.ContainsKey("Idle_Empty") || !clips.ContainsKey("Run_Empty")) { Raw(clip, time); return; }
        float at, part = 1f;
        if (Moves(clip))
        {
            float run = RunPart(clip, time, out at);
            if (run > 0f) { Raw("Run_Empty", at); for (int i = 0; i < leftArm.Length; i++) armA[i] = leftArm[i].localRotation; }
            if (run < 1f) { Raw("Idle_Empty", time); for (int i = 0; i < leftArm.Length; i++) armA[i] = run > 0f ? Quaternion.Slerp(leftArm[i].localRotation, armA[i], run * run * (3f - 2f * run)) : leftArm[i].localRotation; }
        }
        else
        {
            bool wall; part = EmptyPart(clip, time, out wall); part = part * part * (3f - 2f * part);
            if (part <= 0f || wall && !clips.ContainsKey("WallCling_Empty")) { Raw(clip, time); return; }
            Raw(wall ? "WallCling_Empty" : "Idle_Empty", wall && clip != "WallCling_Loop" ? 0f : time); for (int i = 0; i < leftArm.Length; i++) armA[i] = leftArm[i].localRotation;
        }
        Raw(clip, time);
        for (int i = 0; i < leftArm.Length; i++) leftArm[i].localRotation = Quaternion.Slerp(leftArm[i].localRotation, armA[i], EmptyHand * part);
    }

    void Raw(string clip, float time)
    {
        AnimationClip c = clips[clip];
        float from = LoopFrom(clip), t = from >= 0f ? (time < from ? Mathf.Max(0f, time) : from + Mathf.Repeat(time - from, c.length - from)) : c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
        animator.Play(clip, 0, Mathf.Min(t / c.length, 0.99999f));
        animator.Update(0f);
    }

    /// <summary>Weights for the old pose (a) and its speed (b). Both end softly at zero. Returns true when done.</summary>
    static bool Fade(float time, float length, out float a, out float b)
    {
        float k = Mathf.Min(1f, time / length), c = (1f - k) * (1f - k) * (1f - k);
        a = c * (1f + 3f * k + 6f * k * k); b = c * k * (1f + 3f * k) * length; return k >= 1f;
    }

    /// <summary>The speed the old movement may keep: enough to flow on, never so much that it runs past the new pose.</summary>
    static Vector3 Calm(Vector3 x, Vector3 v, float T, float cap)
    {
        float n = x.magnitude; Vector3 d = n > 1e-7f ? x * (1f / n) : Vector3.zero; float p = Vector3.Dot(v, d); Vector3 o = v - d * p; float w = o.magnitude;
        p = Mathf.Clamp(p, -Mathf.Max(2.5f * n, cap) / T, cap / T);
        return d * p + o * Mathf.Min(1f, cap / T / Mathf.Max(w, 1e-9f));
    }

    static Quaternion Minus(Quaternion q) { return new Quaternion(-q.x, -q.y, -q.z, -q.w); }
    static Quaternion Short(Quaternion q) { return q.w < 0f ? Minus(q) : q; }
    static Vector3 Log(Quaternion q)
    {
        float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z), k = n > 1e-7f ? 2f * Mathf.Atan2(n, q.w) / n : 2f;
        return new Vector3(q.x * k, q.y * k, q.z * k);
    }
    static Quaternion Exp(Vector3 v)
    {
        float a = v.magnitude, k = a > 1e-7f ? Mathf.Sin(a * 0.5f) / a : 0.5f;
        return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(a * 0.5f));
    }

    Vector3 Ball(Leg l) { return model.InverseTransformPoint(l.pointBone[1].TransformPoint(l.point[1])); }

    /// <summary>Height of the lowest point of a foot above the model's origin.</summary>
    float Low(Leg l)
    {
        float y = float.MaxValue;
        for (int i = 0; i < l.point.Length; i++) y = Mathf.Min(y, l.pointBone[i].TransformPoint(l.point[i]).y);
        return (y - model.position.y) / size;
    }

    static float KneeSide(Leg l) { return Mathf.Sign(Vector3.Dot(Vector3.Cross(l.lower.position - l.upper.position, l.mid.position - l.upper.position), l.mid.right)); }

    /// <summary>Moves the lower leg and foot by bending hip and knee. Both keep their angle.</summary>
    void Move(Leg l, Vector3 by, float fold = MinFold)
    {
        Vector3 h = l.upper.position, k = l.mid.position, t = l.lower.position, t2 = t + by;
        float a = Vector3.Distance(k, h), b = Vector3.Distance(t, k), d = Vector3.Distance(t2, h), d2 = Mathf.Min(Mathf.Max(d, fold * size), (a + b) * 0.999f);
        t2 = h + (t2 - h) * (d2 / d);
        Vector3 axis = (t2 - h) / d2, n = Vector3.Cross(t - h, k - h), hinge = l.mid.right * l.kneeSide;
        if (Vector3.Dot(n, hinge) <= 1e-3f) n = hinge;
        Vector3 side = Vector3.Cross(n, axis).normalized;
        float x = (a * a - b * b + d2 * d2) / (2f * d2);
        Vector3 k2 = h + axis * x + side * Mathf.Sqrt(Mathf.Max(a * a - x * x, 0f));
        Quaternion lowerRot = l.lower.rotation, midRot = l.mid.rotation;
        l.upper.rotation = Quaternion.FromToRotation(k - h, k2 - h) * l.upper.rotation;
        l.mid.rotation = Quaternion.FromToRotation(t - k, t2 - k2) * midRot;
        l.lower.rotation = lowerRot;
    }

    static Leg MakeLeg(Transform root, string s)
    {
        var l = new Leg { upper = Find(root, "UpperLeg_" + s), mid = Find(root, "MidLeg_" + s), lower = Find(root, "LowerLeg_" + s), foot = Find(root, "Foot_" + s) };
        l.pointBone = new[] { l.foot, l.foot, Find(root, "Claw_Outer_" + s), Find(root, "Claw_Middle_" + s), Find(root, "Claw_Inner_" + s) };
        l.point = s == "L" ? PointsL : PointsR;
        return l;
    }
    // lowest points of heel, ball and the three claw tips, each in its own bone
    static readonly Vector3[] PointsL = { new Vector3(-0.0365f, -0.0092f, 0.1946f), new Vector3(0.0430f, 0.1593f, 0.0386f), new Vector3(-0.0002f, 0.1199f, 0.0018f), new Vector3(-0.0002f, 0.1199f, 0.0018f), new Vector3(0.0002f, 0.1199f, 0.0018f) };
    static readonly Vector3[] PointsR = { new Vector3(0.0365f, -0.0092f, 0.1946f), new Vector3(-0.0430f, 0.1593f, 0.0386f), new Vector3(0.0002f, 0.1199f, 0.0018f), new Vector3(0.0002f, 0.1199f, 0.0018f), new Vector3(-0.0002f, 0.1199f, 0.0018f) };


    // ------------------------------------------------------------------ his lights

    // brightness over time for the eye, the core and the nozzle: second, brightness, second, brightness, ...
    static readonly Dictionary<string, float[][]> Lights = new Dictionary<string, float[][]>
    {
        { "Knockdown", new[] { new[] { 0f, 1f, 0.1f, 0.55f, 0.3f, 0.9f, 0.6f, 0.35f, 0.8f, 0.6f, 1.6f, 0.45f }, new[] { 0f, 1f, 0.6f, 0.7f, 0.75f, 0.3f, 1.6f, 0.25f }, new[] { 0f, 1f, 0.15f, 0.4f, 0.6f, 0f, 1.6f, 0f } } },
        { "Downed_Loop", new[] { new[] { 0f, 0.45f, 1.5f, 0.75f, 2.1f, 0.6f, 3.2f, 0.4f, 3.6f, 0.45f }, new[] { 0f, 0.25f, 1.5f, 0.45f, 3.2f, 0.22f, 3.6f, 0.25f }, new[] { 0f, 0f, 3.6f, 0f } } },
        { "GetUp", new[] { new[] { 0f, 0.45f, 0.25f, 0.3f, 0.55f, 0.9f, 0.8f, 1f, 2.7f, 1f }, new[] { 0f, 0.25f, 0.3f, 0.9f, 0.5f, 1f, 2.7f, 1f }, new[] { 0f, 0f, 0.5f, 0f, 0.75f, 1f, 2.7f, 1f } } },
        { "Death", new[] { new[] { 0f, 1f, 0.7f, 0.8f, 1f, 0.6f, 1.6f, 0.35f, 2.2f, 0.45f, 2.55f, 0.75f, 3f, 0.3f, 3.2f, 0.4f, 3.55f, 0f, 3.9f, 0f }, new[] { 0f, 1f, 0.75f, 0.7f, 1.1f, 0.4f, 1.6f, 0.25f, 2.2f, 0.25f, 2.7f, 0f, 3.9f, 0f }, new[] { 0f, 1f, 0.15f, 0.3f, 0.4f, 0f, 3.9f, 0f } } }
    };
    static readonly string[] LightNames = { "M_Spark_Eye", "M_Spark_Core", "M_Spark_Nozzle" };
    sealed class Lamp { public Renderer on; public int slot, kind; public Color full; }
    readonly List<Lamp> lamps = new List<Lamp>();
    readonly float[] level = { 1f, 1f, 1f };
    MaterialPropertyBlock block;
    bool dimmed;

    /// <summary>Head straight and all lights on at once, for a respawn.</summary>
    public void WakeUp() { aside = 0f; level[0] = level[1] = level[2] = 1f; }

    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++)
                for (int k = 0; k < 3; k++)
                    if (m[i] != null && m[i].name.StartsWith(LightNames[k]) && m[i].HasProperty("_EmissionColor"))
                        lamps.Add(new Lamp { on = r, slot = i, kind = k, full = m[i].GetColor("_EmissionColor") });
        }
    }

    /// <summary>False = leave the glow of his materials alone.</summary>
    public bool DimLights = true;
    public float LightLevel(int lamp) { return level[lamp]; }

    void UpdateLights(float dt)
    {
        float[][] curves; Lights.TryGetValue(Clip, out curves); bool all = true; float now = Loops(Clip) ? Mathf.Repeat(ClipTime, Length(Clip)) : ClipTime;
        for (int k = 0; k < 3; k++)
        {
            level[k] = Mathf.MoveTowards(level[k], curves == null ? 1f : Curve(curves[k], now), dt / 0.12f);
            if (level[k] < 1f) all = false;
        }
        if (!DimLights || all && !dimmed) return;
        foreach (Lamp l in lamps)
        {
            block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * level[l.kind]);
            l.on.SetPropertyBlock(all ? null : block, l.slot);
        }
        dimmed = !all;
    }

    static float Curve(float[] c, float t)
    {
        for (int i = 2; i < c.Length; i += 2)
            if (t < c[i]) { float k = Mathf.Clamp01((t - c[i - 2]) / (c[i] - c[i - 2])); return c[i - 1] + (c[i + 1] - c[i - 1]) * k * k * (3f - 2f * k); }
        return c[c.Length - 1];
    }

    static void Collect(Transform t, List<Transform> into) { into.Add(t); for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), into); }
    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        for (int i = 0; i < t.childCount; i++) { Transform r = Find(t.GetChild(i), name); if (r != null) return r; }
        return null;
    }
}
