using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays Forge's clips and lets one flow into the next.
/// A new clip starts at once, on the frame it is asked for. What is left of the old pose, and the speed it was moving at, fades out on top of it.
/// Feet that stand on the floor stay where they stand until the new clip lifts them. No foot goes under the floor.
/// It never moves the game object. It only needs an Animator whose controller has one state per clip, named like the clip.
/// </summary>
public sealed class ForgePoseBlender
{
    sealed class Leg
    {
        public Transform upper, mid, lower, foot;
        public Transform[] pointBone;       // heel, ball, tip of the toes, inner edge
        public Vector3[] point;
        public float kneeSide;
        public Vector3 ball, oldBall;       // ball of the foot in the model's space: on screen now, and one frame ago
        public Vector3 off, offSpeed;       // distance from the new clip's foot, fading out
        public bool follow, hold, steer; public float time, hop;
        public float ground, tilt; public Vector3 last;          // height and slope of the ground under this foot
        public float drift, step = -1f, stepFrom, lift;      // attacks: how far the standing foot is from the clip's, because the game moved him
    }

    const float MinFold = 0.533f;           // hip to ankle distance: his knee bends 100 degrees and no more
    const float StepFold = 0.52f;           // a little closer for the moment of a quick step during an attack
    const float Limbs = 0.14f;              // arms and legs never blend faster than this, so they trail the body a little
    const float Carry = 0.6f;               // seconds his weight takes to settle over the planted feet
    const float HeadAside = 32f;            // degrees his head turns towards the camera while he lies on the floor
    const float Frame = 1f / 60f;
    readonly Animator animator;
    readonly Transform model, hips, head;
    readonly Vector3 face;                  // the way his eye points, in the head's own space
    float aside;
    readonly Transform[] bones;
    readonly bool[] limb;
    readonly Quaternion[] poseQ, oldQ;      // what was on screen in the last frame, and in the one before
    readonly Vector3[] poseP, oldP;
    readonly Vector3[] offR, offRSpeed, offP, offPSpeed;
    readonly Leg[] legs;
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    readonly int hipsIndex;
    Vector3 lastPosition; float still;
    bool fresh; float lastPace, carrySpeed, carryTime = 9f;       // his weight carrying on when he brakes into an attack
    float blendTime = 1f, blendLength = 1f, limbLength = 1f, lastDt = Frame, floor, size = 1f;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    public float Speed = 1f;
    /// <summary>World height of the ground at a point, or NaN if there is none. His feet follow it, up and down slopes. Null = the ground is as flat as the floor under his feet.</summary>
    public Func<Vector3, float> Ground;
    /// <summary>How far your code moves him forward during a wind-up, in metres, and by when, in seconds. The clips count on it, so the feet stay put.
    /// Other values work too: then he shuffles his feet once.</summary>
    static readonly Dictionary<string, Vector2> Travel = new Dictionary<string, Vector2>
    {
        { "Attack_1", new Vector2(0.32f, 0.27f) }, { "Attack_2", new Vector2(0.22f, 0.27f) }, { "Attack_3", new Vector2(0.55f, 0.54f) },
        { "Launcher", new Vector2(0.3f, 0.34f) }, { "Attack_1_Run", new Vector2(0.42f, 0.27f) }, { "Attack_1_Run_Mirror", new Vector2(0.42f, 0.27f) },
        { "Launcher_Run", new Vector2(0.42f, 0.34f) }, { "Launcher_Run_Mirror", new Vector2(0.42f, 0.34f) }, { "ChargedFists_Punch", new Vector2(0.8f, 0.6f) }
    };
    /// <summary>He is running, so an attack can take its planting step out of the stride.</summary>
    bool Runs { get { return Clip == "Run" || Clip == "Dash_ToRun" || Clip == "Land_ToRun" || (Clip == "Run_Start" || Clip == "Land_Hero_ToRun") && ClipTime > 0.3f || Clip != null && (Clip.StartsWith("Turn") || Clip.StartsWith("Dash_Back_T")) && ClipTime > 0.4f; } }
    /// <summary>Which frame of Run a clip that leads into it is on. The left foot lands at 0, the right one at 29. Those clips are made for 6.5 m/s, Run for 4.2: they go through it 1.55 times as fast.</summary>
    public float RunFrame() { float f = ClipTime / Frame; if (Clip == "Run") return Mathf.Repeat(f, 58f); f *= 1.5476f; return Mathf.Repeat(Clip == "Run_Start" ? f - 0.9f : Clip == "Turn_RightToLeft" ? f + 1f : Clip == "Turn_LeftToRight" ? f + 30f : Clip == "Land_ToRun" ? f + 0.6f : Clip == "Dash_ToRun" ? f + 27.4f : Clip == "Dash_Back_ToRun" ? f + 26.04f : Clip == "Dash_Back_Turn" ? f + 32.94f : Clip == "Dash_Back_Turn_Mirror" ? f + 30.62f : Clip == "Land_Hero_ToRun" ? f - 5f : f, 58f); }
    /// <summary>The clip that fits his legs: out of the run, the foot that is in front or coming down is the planting step.</summary>
    public string Variant(string clip)
    {
        float f = RunFrame(); bool right = f > 13f && f < 42f; string v;          // right = his right foot is in front
        if (clip == "Dash_Back")
        {
            bool strides = Clip == "Run" || Clip != null && (Clip.EndsWith("ToRun") || Clip == "Run_Start" || Clip.StartsWith("Dash_Back_T"));
            if (Clip != null && Clip.StartsWith("Turn")) right = ClipTime < 0.25f ? Clip == "Turn_LeftToRight" : right; else if (!strides) right = false;
            v = right ? "Dash_Back_Mirror" : clip; return clips.ContainsKey(v) ? v : clip;
        }
        if (!Runs || clip != "Attack_1" && clip != "Launcher") return clip;
        v = clip + (right ? "_Run_Mirror" : "_Run");
        return clips.ContainsKey(v) ? v : clip;
    }
    /// <summary>When the next attack may start: seconds into the recovery. Attacks that are not in this list end the combo.</summary>
    static readonly Dictionary<string, float> NextFrom = new Dictionary<string, float>
    {
        { "Attack_1", 0.15f }, { "Attack_2", 0.15f }, { "Attack_3", 0.48f }, { "Air_1", 0.14f }, { "Air_2", 0.14f }, { "Attack_1_Run", 0.15f },
        { "Attack_1_Run_Mirror", 0.15f }
    };
    public static bool NextAfter(string clip, out float recovery) { return NextFrom.TryGetValue(clip, out recovery); }
    static readonly string[] Grounded = { "Attack_", "Launcher", "ShieldBrace", "GroundSlam", "HeavyThrow", "HeatShield", "ChargedFists", "FurnaceCharge_Start", "Hit_" };

    static bool Aloft(string clip) { return clip.StartsWith("Air_") || clip.Contains("_Air") || clip == "Launcher_Rise"; }
    /// <summary>Moves that plant his feet.</summary>
    static bool Plants(string clip) { if (Aloft(clip) || clip.EndsWith("_Walk") || clip.EndsWith("_Walk_Back")) return false; foreach (string g in Grounded) if (clip.StartsWith(g)) return true; return false; }
    static float Moved(string clip, float time) { Vector2 t; return Travel.TryGetValue(clip, out t) ? t.x * Mathf.Clamp01(time / t.y) : 0f; }
    public Transform Bone(string name) { return Find(model, name); }
    public float Length(string clip) { return clips[clip].length; }
    public bool Has(string clip) { return clips.ContainsKey(clip); }
    public bool Loops(string clip) { return clips[clip].isLooping; }
    public bool Done { get { return !Loops(Clip) && ClipTime >= clips[Clip].length - 1e-4f; } }

    /// <summary>How long the old pose takes to fade when this clip starts, in seconds.</summary>
    public float BlendInto(string clip)
    {
        if (clip.StartsWith("Idle")) return 0.28f;
        if (clip.StartsWith("GroundSlam_Air")) return clip.EndsWith("_Land") ? 0.05f : 0.08f;
        switch (clip)
        {
            case "Dash": return 0.11f;
            case "Dash_Air": return 0.09f;
            case "Dash_Air_End": return 0.08f;
            case "Dash_Back": case "Dash_Back_Mirror": return 0.09f;
            case "Dash_Back_End": case "Dash_Back_ToRun": case "Dash_Back_Turn": case "Dash_Back_Turn_Mirror": return 0.08f;
            case "Launcher_Rise": return 0.14f;
            case "Launcher": return Clip != null && Clip.StartsWith("Attack_") ? 0.22f : 0.16f;
            case "Jump_Takeoff": return Clip != null && Plants(Clip) ? 0.15f : 0.10f;
            case "Hit_Light": case "Hit_Heavy": case "Hit_Light_Back": case "Hit_Heavy_Back": case "Knockdown": case "ShieldBrace_Block": return 0.08f;
            case "Land_Hero": return 0.09f;
            case "Land_Hero_ToRun": return 0.14f;
            case "FurnaceCharge_Loop": return 0.08f;
            case "FurnaceCharge_Smash": case "FurnaceCharge_Stop": return 0.12f;
            case "GetUp": return Clip == "Death" ? 0.45f : 0.16f;
            case "Land": case "Land_ToRun": case "Run": return 0.14f;
            case "Jump_Apex": case "Jump_Fall": return 0.20f;
            case "ShieldBrace_HoldUp": return 0.30f;
            case "ShieldBrace_Loop": return Clip == "ShieldBrace_HoldUp" ? 0.30f : 0.20f;
            case "ShieldBrace_Walk": case "ShieldBrace_Walk_Back": case "HeavyThrow_Walk": case "HeatShield_Walk": case "HeavyThrow_Hold": case "HeatShield_Loop": return 0.24f;
            case "Push": return 0.26f;
        }
        if (Plants(clip) || Aloft(clip)) return Clip != null && (Plants(Clip) || Aloft(Clip)) ? 0.12f : 0.16f;      // out of the move before it the poses match already
        return 0.18f;
    }

    public ForgePoseBlender(Animator animator)
    {
        this.animator = animator;
        model = animator.transform;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = false;       // evaluated by hand in Tick, so the order is always clip, blend, legs
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;

        Transform root = Find(model, "Root");
        if (root == null) throw new Exception("Forge: no bone called Root under " + model.name);
        var list = new List<Transform>();
        Collect(root, list);
        bones = list.ToArray(); int n = bones.Length;
        poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n];
        offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n]; limb = new bool[n];
        for (int i = 0; i < n; i++) for (Transform t = bones[i]; t != null && t != root; t = t.parent) if (t.name.StartsWith("Shoulder") || t.name.StartsWith("UpperArm") || t.name.StartsWith("UpperLeg")) limb[i] = true;
        hips = Find(root, "Hips");
        hipsIndex = Array.IndexOf(bones, hips);
        head = Find(root, "Head"); Evaluate("Idle", 0f); face = Quaternion.Inverse(head.rotation) * model.forward;
        FindLights();
        lastPosition = model.position;
        legs = new[] { MakeLeg(root, "L"), MakeLeg(root, "R") };
    }

    public void Play(string clip, float time = 0f, bool turn = false) { Play(clip, time, BlendInto(clip), turn); }

    /// <summary>Where a walk behind the guard has to start so that its feet are closest to where his feet are now.</summary>
    public float GuardStep(string clip)
    {
        if (!clips.ContainsKey(clip)) return 0f;
        float best = float.MaxValue, at = 0f, length = Length(clip);
        for (float t = 0f; t < length - 0.01f; t += 2f * Frame)
        {
            Evaluate(clip, t); float cost = 0f;
            var low = new[] { Low(legs[0]), Low(legs[1]) }; foreach (Leg l in legs) { Vector3 off = Ball(l) - l.ball; off.y *= 1.5f; cost += off.sqrMagnitude; }
            Evaluate(clip, t + 0.05f); for (int j = 0; j < 2; j++) if (low[j] > 0.008f && Low(legs[j]) < low[j]) cost += 0.06f;      // a foot that stands now may lift, but it cannot be on its way down
            if (cost < best) { best = cost; at = t; }
        }
        for (int i = 0; i < bones.Length; i++) { bones[i].localRotation = poseQ[i]; bones[i].localPosition = poseP[i]; }
        return at;
    }

    /// <summary>Start a clip. turn = the caller wants the model to face the other way from now on.</summary>
    public void Play(string clip, float time, float blend, bool turn) { Play(clip, time, blend, turn ? Quaternion.AngleAxis(180f, Vector3.up) * model.rotation : model.rotation, turn); }

    /// <summary>Start a clip and set the model's rotation. His body stays as it is in the world and turns to the new rotation during the blend.</summary>
    public void Play(string clip, float time, float blend, Quaternion rotation, bool turn)
    {
        if (!clips.ContainsKey(clip)) { Debug.LogWarning("Forge has no clip called " + clip); return; }
        if (Clip == null)
        {
            Clip = clip; ClipTime = time; model.rotation = rotation; lastPosition = model.position; Evaluate(clip, time); blendTime = blendLength = limbLength = 1f;
            foreach (Leg l in legs) { l.kneeSide = KneeSide(l); l.ball = l.oldBall = Ball(l); }
            for (int i = 0; i < bones.Length; i++) { poseQ[i] = oldQ[i] = bones[i].localRotation; poseP[i] = oldP[i] = bones[i].localPosition; }
            return;
        }
        if (turn && !clip.StartsWith("Turn") && !clip.StartsWith("Dash_Back")) blend = Mathf.Max(blend, clip == "Dash_Air" ? 0.20f : 0.26f);          // all that weight does not spin round in an instant
            else if (!clip.StartsWith("Turn") && !clip.StartsWith("Dash_Back") && !clip.StartsWith("Run") && (Clip.StartsWith("Turn") && ClipTime < 0.35f || Clip.StartsWith("Dash_Back_Turn") && ClipTime < 0.25f)) blend = Mathf.Max(blend, 0.24f);          // the same when something stops him halfway round
            else if (Clip == "Dash" && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.22f);
            else if (Clip == "Dash_Air" && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.18f);
            else if ((Clip == "Dash_Back" || Clip == "Dash_Back_Mirror") && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.18f);
            int count = bones.Length; float T = Mathf.Max(0.001f, blend), TL = Mathf.Max(T, Limbs), g = Frame / Mathf.Max(lastDt, 1e-4f);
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
            float t = limb[i] ? TL : T;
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
                l.follow = !(far > 0.30f && later[j, 1] > 0.01f);               // far away and about to lift: swing it round with the leg instead
                if (!l.follow) l.hop = 0.08f;
                else if (stood && down && far < 0.5f) { l.drift = l.off.z; l.off.y = l.off.z = 0f; l.offSpeed = Vector3.zero; }
                else if (far > 0.04f) l.hop = Mathf.Min(0.08f, 0.012f + far * 0.3f);
            }
            else if (clip == "Dash") l.hop = stood ? 0.06f : 0f;                     // he shoots off: both feet leave the ground
            else if (stood && down && lifts && far < 0.34f) { l.follow = l.hold = true; l.offSpeed = Vector3.zero; l.off.y = 0f; }
            else if (far <= 0.04f || (landing && down))                         // already in the right place: follow the clip's foot exactly
            {
                l.follow = true;
                if (down || later[j, 1] < 0.01f) l.offSpeed = Vector3.zero;
                if (landing && down) l.off.y = 0f;
            }
            else l.hop = Mathf.Min(0.11f, 0.012f + far * 0.4f);                 // too far away: a small step
        }
        for (int i = 0; i < count; i++) { bones[i].localRotation = nowQ[i]; bones[i].localPosition = nowP[i]; }          // on screen nothing has changed yet; that matters while time stands still
        Clip = clip; ClipTime = time; blendTime = 0f; blendLength = T; limbLength = TL;
    }

    /// <summary>Call once a frame, after the movement. floorY = world height of the ground under him.</summary>
    public void Tick(float dt, float floorY)
    {
        if (dt <= 0f) return;
        UpdateLights(dt);
        size = model.lossyScale.y; float moved = Vector3.Dot(model.position - lastPosition, model.forward) / size; lastPosition = model.position;
        if (Mathf.Abs(moved) > 1f) moved = 0f;                      // teleported
        floor = (floorY - model.position.y) / size; bool onGround = Mathf.Abs(floor) < 0.01f;
        float expected = Clip == "ShieldBrace_Block" ? moved : Moved(Clip, ClipTime + dt * Speed) - Moved(Clip, ClipTime);        // a blow on the brace shoves him back: there his feet plough over the floor with him
        ClipTime += dt * Speed; blendTime += dt; lastDt = dt;
        if (fresh)          // he was running: his weight carries on for a moment over the planted feet
        {
            fresh = false; float brake = lastPace - moved / dt;
            if (Mathf.Abs(brake) > 0.8f && onGround) { carrySpeed = Mathf.Clamp(brake, -4.5f, 4.5f); carryTime = 0f; }
        }
        lastPace = moved / dt; carryTime += dt;
        float carry = carryTime < Carry ? carrySpeed * carryTime * Mathf.Pow(1f - carryTime / Carry, 3f) : 0f;
        Evaluate(Clip, ClipTime);
        bool act = Plants(Clip), stand = act && onGround;
        still = Mathf.Abs(moved) < 0.1f * dt ? still + dt : 0f;
        for (int j = 0; j < 2; j++)
        {
            Leg l = legs[j]; l.oldBall = l.ball; l.lift = 0f; float low = Low(l); Vector3 ball = Ball(l);
            // the game moves him while he attacks (the step forward): a foot on the floor stays there, and steps up again once he has stopped
            if (!stand) { l.drift = 0f; l.step = -1f; }
            else if (l.step >= 0f)
            {
                l.step += dt / 0.20f; float part = Mathf.Min(1f, l.step), m = Mathf.Clamp01((part - 0.12f) / 0.72f), s = Mathf.Sin(Mathf.PI * part);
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
        float bodyA, bodyB, limbA, limbB; Fade(blendTime, blendLength, out bodyA, out bodyB); Fade(blendTime, limbLength, out limbA, out limbB);
        for (int i = 0; i < bones.Length; i++)
        {
            oldQ[i] = poseQ[i]; oldP[i] = poseP[i];
            float a = limb[i] ? limbA : bodyA, b = limb[i] ? limbB : bodyB;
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

        for (int i = 0; i < bones.Length; i++) { poseQ[i] = bones[i].localRotation; poseP[i] = bones[i].localPosition; }
        foreach (Leg l in legs) l.ball = Ball(l);
        if (even) Slope(onGround && Ground != null && !Lies(Clip, ClipTime), dt, floorY);          // after the pose is remembered: the next move starts from the level pose
        // lying down he lets his head fall towards the camera (it looks along +Z), whichever way he faces: that is where his eye goes out
        bool lies = Lies(Clip, ClipTime);
        aside = Mathf.MoveTowards(aside, lies ? 1f : 0f, dt / 0.7f);
        if (aside > 0f)
        {
            Vector3 up = head.rotation * Vector3.up; float to = Vector3.Dot(Vector3.Cross(up, head.rotation * face), new Vector3(0f, 0f, -1f)) > 0f ? 1f : -1f;
            head.rotation = Quaternion.AngleAxis(to * HeadAside * aside * aside * (3f - 2f * aside), up) * head.rotation;
        }
    }

    static bool Lies(string clip, float t) { return clip == "Downed_Loop" || clip == "Knockdown" && t > 0.7f || clip == "Death" && t > 1.8f || clip == "GetUp" && t < 0.5f; }

    /// <summary>Puts each foot on the ground that is really under it and lays its sole along the slope. His body sinks a little, so the lower foot still gets there.</summary>
    void Slope(bool walks, float dt, float floorY)
    {
        float want = 0f; Vector3 ahead = model.forward * (0.16f * size);
        foreach (Leg l in legs)
        {
            float y = 0f, tilt = 0f;
            if (walks)
            {
                Vector3 at = l.pointBone[1].TransformPoint(l.point[1]); y = (At(at, floorY) - floorY) / size;
                float a = At(at + ahead, floorY), b = At(at - ahead, floorY); tilt = Mathf.Abs(a - b) > 0.32f * size ? 0f : Mathf.Atan2(a - b, 0.32f * size) * 180f / Mathf.PI;       // a step is not a slope
            }
            Vector3 here = l.pointBone[1].TransformPoint(l.point[1]); float quick = (here - l.last).magnitude / size / dt; l.last = here; float rate = quick > 60f ? 1000f : 1.5f + 0.7f * quick; l.ground = Mathf.MoveTowards(l.ground, y, rate * dt); l.tilt = Mathf.MoveTowards(l.tilt, tilt, 300f * dt); want = Mathf.Min(want, l.ground);
        }
        sink = Mathf.MoveTowards(sink, want, (0.8f + 0.5f * Mathf.Abs(lastPace)) * dt);
        if (sink > -1e-4f && legs[0].ground < 1e-4f && legs[1].ground < 1e-4f && Mathf.Abs(legs[0].tilt) + Mathf.Abs(legs[1].tilt) < 0.05f) return;
        var spot = new Vector3[2]; var down = new float[2];
        for (int j = 0; j < 2; j++) { Leg l = legs[j]; down[j] = 1f - Mathf.Clamp01((Low(l) - floor) / 0.14f); spot[j] = l.pointBone[1].TransformPoint(l.point[1]) + Vector3.up * (l.ground * size); }
        hips.position += Vector3.up * (sink * size);
        for (int pass = 0; pass < 3; pass++)
        {
            float up = 0f;
            for (int j = 0; j < 2; j++)
            {
                Leg l = legs[j]; if (pass == 0) l.lower.rotation = Quaternion.AngleAxis(-l.tilt * down[j], model.right) * l.lower.rotation;
                Move(l, spot[j] - l.pointBone[1].TransformPoint(l.point[1]), StepFold); up = Mathf.Max(up, spot[j].y - l.pointBone[1].TransformPoint(l.point[1]).y);
            }
            if (up < 0.002f * size) break;
            hips.position += Vector3.up * up;           // uphill a knee cannot fold any further: his body gives way upward
        }
    }
    float sink;

    float At(Vector3 point, float floorY)
    {
        float y = Ground != null ? Ground(point) : floorY;
        return float.IsNaN(y) || Mathf.Abs(y - floorY) > 0.45f * size ? floorY : y;             // over a ledge: he holds the foot level
    }

    void Evaluate(string clip, float time)
    {
        AnimationClip c = clips[clip]; float t = c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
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
        var l = new Leg { upper = Find(root, "UpperLeg_" + s), mid = Find(root, "LowerLeg_" + s), lower = Find(root, "Foot_" + s), foot = Find(root, "Foot_" + s) }; Transform toe = Find(root, "Toe_" + s);
        l.pointBone = new[] { l.foot, toe, toe, l.foot };
        l.point = s == "L" ? PointsL : PointsR;
        return l;
    }
    // lowest points of heel, ball, toes and the inner edge, each in its own bone
    static readonly Vector3[] PointsL = { new Vector3(-0.0634f, 0.0705f, 0.2388f), new Vector3(-0.0250f, 0.0449f, 0.0727f), new Vector3(0.0696f, 0.3542f, 0.0667f), new Vector3(0.1012f, 0.1579f, 0.0714f) };
    static readonly Vector3[] PointsR = { new Vector3(0.0634f, 0.0705f, 0.2388f), new Vector3(0.0250f, 0.0449f, 0.0727f), new Vector3(-0.0696f, 0.3542f, 0.0667f), new Vector3(-0.1012f, 0.1579f, 0.0714f) };

    // ------------------------------------------------------------------ his eyes

    // brightness over time: second, brightness, second, brightness, ...
    static readonly Dictionary<string, float[]> Lights = new Dictionary<string, float[]>
    {
        { "Knockdown", new[] { 0f, 1f, 0.1f, 0.5f, 0.35f, 0.85f, 0.65f, 0.3f, 0.95f, 0.55f, 1.87f, 0.4f } },
        { "Downed_Loop", new[] { 0f, 0.4f, 1.7f, 0.65f, 2.4f, 0.5f, 3.5f, 0.35f, 4f, 0.4f } },
        { "GetUp", new[] { 0f, 0.4f, 0.2f, 0.15f, 0.35f, 0.7f, 0.5f, 0.45f, 0.8f, 1f, 3.1f, 1f } },
        { "Death", new[] { 0f, 1f, 0.6f, 0.85f, 1.2f, 0.7f, 1.9f, 0.4f, 2.6f, 0.5f, 3.0f, 0.35f, 3.35f, 0.55f, 3.6f, 0.3f, 4.0f, 0f, 4.2f, 0f } }
    };
    const string EyeMaterial = "M_Forge_Eye";
    sealed class Lamp { public Renderer on; public int slot; public Color full; }
    readonly List<Lamp> lamps = new List<Lamp>();
    float level = 1f;
    MaterialPropertyBlock block;
    bool dimmed;

    /// <summary>Head straight and eyes on at once, for a respawn.</summary>
    public void WakeUp() { aside = 0f; level = 1f; }

    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++)
                if (m[i] != null && m[i].name.StartsWith(EyeMaterial) && m[i].HasProperty("_EmissionColor"))
                        lamps.Add(new Lamp { on = r, slot = i, full = m[i].GetColor("_EmissionColor") });
        }
    }

    /// <summary>False = leave the glow of his materials alone.</summary>
    public bool DimLights = true;
    public float EyeLevel { get { return level; } }

    void UpdateLights(float dt)
    {
        float[] curve; Lights.TryGetValue(Clip, out curve); float now = Loops(Clip) ? Mathf.Repeat(ClipTime, Length(Clip)) : ClipTime;
        level = Mathf.MoveTowards(level, curve == null ? 1f : Curve(curve, now), dt / 0.12f); bool all = level >= 1f;
        if (!DimLights || all && !dimmed) return;
        foreach (Lamp l in lamps)
        {
            block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * level);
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
