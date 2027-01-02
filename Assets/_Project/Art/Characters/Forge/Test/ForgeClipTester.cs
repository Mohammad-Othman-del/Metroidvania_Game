using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying Forge's clips on a flat floor. It is not the player controller and touches none of your scripts.
/// A / D or arrows run, Space jumps, Left Shift dashes (in the air too, once per jump), J attacks, W + J (or U) is the launcher, Tab switches slow motion.
/// Press Left Shift and the other direction while he runs: the backward dash. Keep holding, let go, or press forward again to see its three endings.
/// J three times is the ground combo. U, then J three times, or jump and J: the air combo. Wait after the first or second air hit and he hangs there.
/// H stops time for 0.09 s, like a hit.
/// 1, 2 the extra idles. 3 (hold) Shield Brace, A / D walk forwards and backwards with it, 4 a blow on it. 5 (hold) holds a crusher up. 6 Ground Slam, also in the air.
/// 7 Heavy Throw: lifts, A / D walk, 7 again throws. 8 launches the partner. 9 (hold) Furnace Charge: brakes by itself after 0.35 s, Y for a wall.
/// 0 (hold) Heat Shield, A / D walk with it. R receives Spark's current, F the shock punch, G (hold) pushes.
/// Z small hit, X big hit, C and V the same from behind, N falls (N again: gets up), M dies, standing or down (M again: back on his feet).
/// T drops him from 8 m: the hero landing. Hold a direction to run on out of it.
/// Put it on the model itself. Look at him with a camera that points along +Z.
/// </summary>
[RequireComponent(typeof(Animator))]
public class ForgeClipTester : MonoBehaviour
{
    [Header("Stand-in movement (your own controller replaces this)")]
    public float runSpeed = 6.5f;
    public float acceleration = 50f, braking = 60f;
    [Tooltip("Braking while he turns round on the run. This is what lets him slide.")] public float turnBraking = 22f;
    public float jumpSpeed = 15.56f;
    public float gravity = 43.2f;
    public float dashSpeed = 12f;
    public float dashTime = 0.22f;
    [Tooltip("Seconds he is held in the air after an air hit, waiting for the next press.")] public float airWait = 0.55f;
    public float launchHeight = 2.5f;
    public float launchTime = 0.40f;
    public float floorY = 0f;
    public Transform followCamera;

    const float F = 1f / 60f;
    ForgePoseBlender pose;
    float velocity, rise, dash, pause, turning = 9f;
    bool dashesBack, airDashed;
    int facing = 1;
    bool grounded = true;

    void Start()
    {
        pose = new ForgePoseBlender(GetComponent<Animator>());
        transform.rotation = Quaternion.Euler(0f, 90f, 0f);     // facing right on screen
        pose.Play("Idle", 0f, 0.01f, false);
    }

    void LateUpdate()
    {
        int d = 0, ability = 0; bool jump = false, dashKey = false, slow = false, hold = false; string key = "";
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--;
            jump = k.spaceKey.wasPressedThisFrame; dashKey = k.leftShiftKey.wasPressedThisFrame; slow = k.tabKey.wasPressedThisFrame; hold = k.digit3Key.isPressed || k.digit5Key.isPressed || k.digit9Key.isPressed || k.digit0Key.isPressed || k.gKey.isPressed;
            key = k.uKey.wasPressedThisFrame || k.jKey.wasPressedThisFrame && k.wKey.isPressed ? "U" : k.jKey.wasPressedThisFrame ? "A" : ""; if (k.hKey.wasPressedThisFrame) pause = 0.09f;
            var keys = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.digit7Key, k.digit8Key, k.digit9Key, k.digit0Key, k.rKey, k.fKey, k.gKey, k.yKey, k.zKey, k.xKey, k.cKey, k.vKey, k.nKey, k.mKey, k.tKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) ability = i + 1;
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--;
        jump = Input.GetKeyDown(KeyCode.Space); dashKey = Input.GetKeyDown(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab); hold = Input.GetKey(KeyCode.Alpha3) || Input.GetKey(KeyCode.Alpha5) || Input.GetKey(KeyCode.Alpha9) || Input.GetKey(KeyCode.Alpha0) || Input.GetKey(KeyCode.G);
        key = Input.GetKeyDown(KeyCode.U) || Input.GetKeyDown(KeyCode.J) && Input.GetKey(KeyCode.W) ? "U" : Input.GetKeyDown(KeyCode.J) ? "A" : ""; if (Input.GetKeyDown(KeyCode.H)) pause = 0.09f;
        var keys = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0, KeyCode.R, KeyCode.F, KeyCode.G, KeyCode.Y, KeyCode.Z, KeyCode.X, KeyCode.C, KeyCode.V, KeyCode.N, KeyCode.M, KeyCode.T };
        for (int i = 0; i < keys.Length; i++) if (Input.GetKeyDown(keys[i])) ability = i + 1;
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        if (dashKey && !grounded && airDashed) dashKey = false;
        if (pause > 0f) { pause -= Time.unscaledDeltaTime; return; }
        if (!Ability(Time.deltaTime, ability, hold, jump || dashKey, d)) Step(Time.deltaTime, d, jump, dashKey, key);
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-6f * Time.deltaTime)); followCamera.position = c; }
    }

    // ---- abilities: each one just plays; only the movement that goes with it is faked here
    string special = ""; float specialTime, top = float.NegativeInfinity;

    void Begin(string clip) { special = clip; specialTime = 0f; attack = ""; wanted = 0f; Go(clip); pose.Speed = 1f; }

    /// <summary>Behind his guard he never turns: forwards or backwards, whichever way he moves.</summary>
    void Guard(int d, float dt, ref Vector3 p)
    {
        velocity = Mathf.MoveTowards(velocity, d * 1.95f, 60f * dt); p.x += velocity * dt; string want = Mathf.Abs(velocity) < 0.25f ? d != 0 ? special : "ShieldBrace_Loop" : velocity * facing > 0f ? "ShieldBrace_Walk" : "ShieldBrace_Walk_Back";
        if (special != want) { float from = want == "ShieldBrace_Loop" ? 0f : pose.GuardStep(want); special = want; specialTime = 0f; pose.Play(want, from, 0.24f, false); }
        pose.Speed = special == "ShieldBrace_Loop" ? 1f : Mathf.Clamp(Mathf.Abs(velocity) / 1.95f, 0.5f, 1.7f);
    }

    /// <summary>Standing or walking inside an ability.</summary>
    void Carry(string stand, string walk, float walkSpeed, int d, float dt, ref Vector3 p)
    {
        if (d != 0 && d != facing) { facing = d; pose.Play(pose.Clip, pose.ClipTime, 0.34f, true); }
        velocity = Mathf.MoveTowards(velocity, d * walkSpeed, 5f * dt); p.x += velocity * dt; string want = Mathf.Abs(velocity) > 0.25f ? walk : stand;
        if (special != want) Begin(want);
        if (special == walk) pose.Speed = Mathf.Clamp(Mathf.Abs(velocity) / walkSpeed, 0.5f, 1.7f);
    }

    /// <summary>True while an ability plays.</summary>
    bool Ability(float dt, int key, bool hold, bool leave, int d)
    {
        bool down = special == "Knockdown" || special == "Downed_Loop", dead = special == "Death";
        if (key == 21) { if (special == "" && grounded) { Vector3 up = transform.position; up.y = floorY + 8f; transform.position = up; grounded = false; rise = 0f; top = up.y; attack = ""; dash = 0f; Go("Jump_Fall"); } key = 0; }
        if (key == 19 && down) Begin("GetUp");
        else if (key == 20 && dead) { special = ""; Go("Idle"); }
        else if (key == 20 && special == "Downed_Loop") { Begin("Death"); pose.Play("Death", 2.60f); }
        else if (key >= 15 && grounded && !down && !dead) { dash = 0f; velocity = 0f; Begin(key == 15 ? "Hit_Light" : key == 16 ? "Hit_Heavy" : key == 17 ? "Hit_Light_Back" : key == 18 ? "Hit_Heavy_Back" : key == 19 ? "Knockdown" : "Death"); }
        else if (key >= 15) key = 0;
        if (special == "")
        {
            if (pose.Clip == "Idle" && key == 1) { Go("Idle_Scan"); return false; }
            if (pose.Clip == "Idle" && key == 2) { Go("Idle_SelfCheck"); return false; }
            if (key == 0 || attack != "" || dash > 0f) return false;
            if (key == 6) Begin(grounded ? "GroundSlam" : "GroundSlam_Air_Start");
            else if (!grounded) return false;
            else if (key == 3) Begin("ShieldBrace_Start");
            else if (key == 5) Begin("ShieldBrace_HoldUp");
            else if (key == 7) Begin("HeavyThrow_Lift");
            else if (key == 8) Begin("HeavyThrow_LaunchPartner");
            else if (key == 9) Begin("FurnaceCharge_Start");
            else if (key == 10) Begin("HeatShield_Start");
            else if (key == 11) Begin("ChargedFists_Receive");
            else if (key == 12) Begin("ChargedFists_Punch");
            else if (key == 13) Begin("Push");
            else return false;
            velocity = 0f;
        }
        specialTime += dt; Vector3 p = transform.position; bool done = pose.Done, over = false; string s = special;
        if (s == "ShieldBrace_Block" && specialTime < 0.15f) p.x -= facing * 0.25f / 0.15f * dt;
        else if (s == "ChargedFists_Punch" && specialTime < 0.60f) p.x += facing * 0.80f / 0.60f * dt;
        if (s.StartsWith("ShieldBrace") && s != "ShieldBrace_End" && s != "ShieldBrace_HoldUp")
        {
            if (key == 4) Begin("ShieldBrace_Block");
            else if (s == "ShieldBrace_Start" || s == "ShieldBrace_Block") { if (done || s == "ShieldBrace_Block" && d != 0 && specialTime > 0.24f) Begin("ShieldBrace_Loop"); }
            else if (!hold) Begin("ShieldBrace_End");
            else Guard(d, dt, ref p);
        }
        else if (s == "ShieldBrace_HoldUp") { if (!hold) Begin("ShieldBrace_End"); }
        else if (s == "HeavyThrow_Lift") { if (done) Begin("HeavyThrow_Hold"); }
        else if (s == "HeavyThrow_Hold" || s == "HeavyThrow_Walk") { if (key == 7) Begin("HeavyThrow_Throw"); else Carry("HeavyThrow_Hold", "HeavyThrow_Walk", 1.1f, d, dt, ref p); }
        else if (s == "HeatShield_Start") { if (done) Begin("HeatShield_Loop"); }
        else if (s == "HeatShield_Loop" || s == "HeatShield_Walk") { if (!hold) Begin("HeatShield_End"); else Carry("HeatShield_Loop", "HeatShield_Walk", 1.35f, d, dt, ref p); }
        else if (s == "FurnaceCharge_Start") { if (done) { Begin("FurnaceCharge_Loop"); velocity = facing * 18f; } }
        else if (s == "FurnaceCharge_Loop") { p.x += velocity * dt; if (key == 14) Begin("FurnaceCharge_Smash"); else if (!hold || specialTime > 0.35f) Begin("FurnaceCharge_Stop"); if (special != s) velocity = facing * runSpeed; }
        else if (s == "FurnaceCharge_Smash" || s == "FurnaceCharge_Stop") { p.x += velocity * dt; velocity = Mathf.MoveTowards(velocity, 0f, braking * dt); }
        else if (s == "Push") { velocity = facing * 0.95f; p.x += velocity * dt; over = !hold; }
        else if (s.StartsWith("GroundSlam_Air") && !s.EndsWith("Land"))
        {
            if (s.EndsWith("Start") && done) Begin("GroundSlam_Air_Loop");
            if (special.EndsWith("Loop")) p.y -= 24f * dt;
            if (p.y <= floorY) { p.y = floorY; grounded = true; rise = 0f; velocity = 0f; top = float.NegativeInfinity; Begin("GroundSlam_Air_Land"); }
        }
        if (special.StartsWith("Hit") && (d != 0 || leave) && specialTime > (special.StartsWith("Hit_Light") ? 0.22f : 0.60f)) over = true;
        if (special == "GetUp" && (d != 0 || leave) && specialTime > 2.35f) over = true;
        if (special == "Knockdown" && done) Begin("Downed_Loop");
        if (leave && !special.StartsWith("GroundSlam_Air") && !special.StartsWith("Hit") && !special.StartsWith("Down") && special != "Knockdown" && special != "GetUp" && special != "Death") { special = ""; return false; }       // dash and jump get him out
        transform.position = p;
        if (over || done && special == s && !pose.Loops(s) && special != "Death" && special != "Knockdown") { special = ""; if (d != 0) Go("Run_Start"); else Go("Idle"); }
        pose.Tick(dt, floorY); return true;
    }

    // ---- stand-in combos. Your ComboRunner replaces this.
    // clip -> wind-up, swing, recovery in seconds, and how far it steps forward in metres
    /// <summary>Wind-up, swing, recovery, step forward.</summary>
    static readonly Dictionary<string, Vector4> Moves = new Dictionary<string, Vector4>
    {
        { "Attack_1", new Vector4(0.27f, 0.15f, 0.45f, 0.32f) }, { "Attack_2", new Vector4(0.27f, 0.16f, 0.45f, 0.22f) }, { "Attack_3", new Vector4(0.54f, 0.18f, 0.96f, 0.55f) },
        { "Launcher", new Vector4(0.34f, 0.19f, 0.6f, 0.3f) }, { "Air_1", new Vector4(0.27f, 0.15f, 0.38f, 0f) }, { "Air_2", new Vector4(0.27f, 0.16f, 0.38f, 0f) },
        { "Air_3", new Vector4(0.43f, 0.18f, 0.46f, 0f) }, { "Attack_1_Run", new Vector4(0.27f, 0.15f, 0.45f, 0.42f) }, { "Attack_1_Run_Mirror", new Vector4(0.27f, 0.15f, 0.45f, 0.42f) },
        { "Launcher_Run", new Vector4(0.34f, 0.19f, 0.6f, 0.42f) }, { "Launcher_Run_Mirror", new Vector4(0.34f, 0.19f, 0.6f, 0.42f) }
    };
    string attack = "", wantedKey = ""; float attackTime, wanted, launchedFrom; bool airSpent;
    static float Total(string a) { Vector4 m = Moves[a]; return m.x + m.y + m.z; }
    /// <summary>When the next move may start.</summary>
    float Chain(string a) { Vector4 m = Moves[a]; return m.x + m.y + (a == "Launcher" ? launchTime : ForgePoseBlender.NextAfter(a, out float next) ? next : m.z); }
    enum Fight { None, New, On, End }

    /// <summary>The move this press leads to from move a ("" = none).</summary>
    string Next(string a, string key)
    {
        switch (a)
        {
            case "": return !grounded ? airSpent || key != "A" ? "" : "Air_1" : key == "U" ? "Launcher" : "Attack_1";
            case "Attack_1": return key == "U" ? "Launcher" : "Attack_2";
            case "Attack_2": return key == "U" ? "Launcher" : "Attack_3";
            case "Attack_3": return key == "U" ? "" : "Attack_1";
            case "Launcher": return grounded || key != "A" ? "" : "Air_1";
            case "Air_1": return key == "A" ? "Air_2" : "";
            case "Air_2": return key == "A" ? "Air_3" : "";
        }
        return "";
    }

    Fight Attack(float dt, string key)
    {
        if (key != "") { wanted = 0.345f; wantedKey = key; } else wanted = Mathf.Max(0f, wanted - dt);
        attackTime += dt; string n = attack;
        if (n != "")
        {
            string m = wanted > 0f ? Next(n, wantedKey) : "";
            if (m != "" && attackTime >= Chain(n) - 1e-5f) n = m;
            else if (attackTime >= Total(n) + (n == "Air_1" || n == "Air_2" ? airWait : 0f) - 1e-5f) { if (n == "Air_3") airSpent = true; attack = ""; return Fight.End; }
            else return Fight.On;
        }
        else if (wanted > 0f && dash <= 0f) n = Next("", wantedKey);
        if (n == "") return Fight.None;
        wanted = 0f; attack = n; attackTime = 0f; return Fight.New;
    }

    /// <summary>One frame: move, pick the clip, draw the pose.</summary>
    public void Step(float dt, int d, bool jump, bool dashKey, string key = "")
    {
        if (dash > 0f) dashKey = false;
        if (pose.Clip == "Land_Hero" && pose.ClipTime < 0.40f) { d = 0; jump = dashKey = false; key = ""; }          // the first moment belongs to the landing
        Fight fight = Attack(dt, key); int pressed = d; bool attacks = fight == Fight.On;
        if (jump && attacks && Moves.ContainsKey(attack) && attackTime >= Moves[attack].x && attackTime < Moves[attack].x + Moves[attack].y) jump = false;      // no jump out of the swing itself
        if (fight == Fight.On && (dashKey || jump && grounded)) { attack = ""; fight = Fight.None; }
        bool attacking = fight == Fight.New || fight == Fight.On, planted = attacking && grounded && !attack.StartsWith("Air");
        int look = fight == Fight.New && pressed != 0 ? pressed : facing;       // he may turn between attacks, never during one
        if (attacking) d = 0;
        // ---- stand-in movement
        Vector3 p = transform.position; bool wasGrounded = grounded; int dashFacing = facing; turning = grounded && d * velocity < -0.01f ? turning + dt : 0f;
        if (dashKey && dash <= 0f)
        {
            // against the way he runs, or in the first 0.15 s of the slide when he turns round: backwards, and he keeps facing the way he ran
            if (!grounded) airDashed = true;
            dashesBack = grounded && d * velocity < -2f && turning <= 0.15f + dt; dash = dashTime; if (d != 0) dashFacing = dashesBack ? -d : d;
        }
        else dashKey = false;
        bool dashing = dash > 0f;
        if (dashing) { velocity = (dashesBack ? -1 : 1) * dashFacing * dashSpeed; dash -= dt; if (dash <= 1e-5f) { dash = 0f; velocity = (d != 0 && !dashesBack ? d : velocity > 0f ? 1 : -1) * runSpeed; } }
        else if (attacking) velocity = planted && attackTime < Moves[attack].x - 1e-5f ? look * Moves[attack].w / Moves[attack].x : 0f;      // planted: only the attack's own step forward
        else velocity = Mathf.MoveTowards(velocity, d * runSpeed, (grounded && d * velocity < -0.01f ? turnBraking : d == 0 ? braking : acceleration) * dt);
        bool jumped = jump && grounded;
        if (attack == "Launcher" && fight == Fight.On && grounded && attackTime >= Moves[attack].x + 0.06f) { grounded = false; launchedFrom = p.y; rise = 0f; }
        if (jumped) { rise = jumpSpeed; grounded = false; }
        if (!grounded)
        {
            if (dash > 1e-5f) rise = 0f;
            float up = attacking && attack == "Launcher" ? attackTime - (Moves[attack].x + 0.06f) : -1f;
            if (up >= 0f && up < launchTime) { float q = 1f - up / launchTime; rise = 0f; p.y = Mathf.Max(p.y, launchedFrom + launchHeight * (1f - q * q)); }       // the hit lifts both of them
            else if (attacking && ((attack == "Air_1" || attack == "Air_2" || attack == "Air_3" && attackTime < Moves[attack].x + Moves[attack].y) || up >= launchTime && up < launchTime + 0.45f)) rise = 0f;        // held in the air
            else { rise -= gravity * dt; p.y += rise * dt; }
            if (p.y <= floorY) { p.y = floorY; rise = 0f; grounded = true; }
        }
        p.x += velocity * dt; transform.position = p;

        // ---- which clip
        string now = pose.Clip; float speed = Mathf.Abs(velocity);
        int want = attacking ? look : d != 0 ? d : facing; bool turn;
        if (dashKey) { turn = dashFacing != facing; facing = dashFacing; }
        else { turn = want != facing && dash <= 1e-5f; if (turn) facing = want; }
        bool landed = grounded && !wasGrounded, still = pose.Done;
        if (landed)
        {
            airSpent = airDashed = false;
            if (attacking && (attack.StartsWith("Air_") || attack == "Launcher")) { attack = ""; fight = Fight.None; attacking = false; }
        }
        pose.Speed = 1f;

        if (attacking)
        {
            if (fight == Fight.New) Go(attack, 0f, turn);
            else if (attack == "Launcher" && !grounded && now.StartsWith(attack) && now != "Launcher_Rise" && pose.ClipTime > 0.60f) Go("Launcher_Rise");       // carried up: no landing in the air
            else if (now == attack && pose.Done && pose.Has(now + "_Hang")) Go(now + "_Hang");       // he hangs there and waits for the next press
        }
        else if (fight == Fight.End && !dashKey && !jumped && grounded) Go(d != 0 ? "Run_Start" : "Idle", 0f, turn);
        else if (dashKey) Go(dashesBack ? "Dash_Back" : grounded ? "Dash" : "Dash_Air", 0f, turn);
        else if ((now == "Dash" || now == "Dash_Air" || now == "Dash_Back" || now == "Dash_Back_Mirror") && dash > 1e-5f) { }
        else if (jumped) Go("Jump_Takeoff", 0f, turn);
        else if (landed) { bool hero = top - p.y > 6f; top = float.NegativeInfinity; if (hero) velocity = 0f; Go(hero ? "Land_Hero" : d != 0 && speed > 2f ? "Land_ToRun" : "Land", 0f, turn); }
        else if (!grounded)
        {
            float fast = 0.33f * jumpSpeed; string air = rise > fast ? "Jump_Rise" : rise > -fast ? "Jump_Apex" : "Jump_Fall";
            if (turn) pose.Play(air, 0f, 0.24f, true);
            else if (now == "Dash_Air") Go("Dash_Air_End");
            else if ((now.StartsWith("Jump_Takeoff") && rise > fast || now == "Launcher_Rise" || now == "Dash_Air_End") && !still) { }
            else if (now != air) Go(air);
        }
        else if (now == "Dash_Back" || now == "Dash_Back_Mirror") Go(turn ? facing < 0 ? "Dash_Back_Turn" : "Dash_Back_Turn_Mirror" : d != 0 ? "Dash_Back_ToRun" : "Dash_Back_End", 0f, turn);
        else if (turn)
        {
            if (speed > 2f || now.StartsWith("Run")) Go(facing > 0 ? "Turn_LeftToRight" : "Turn_RightToLeft", 0f, true);
            else pose.Play("Run_Start", 0f, 0.24f, true);
        }
        else if (now == "Dash") Go(d != 0 ? "Dash_ToRun" : "Dash_End");
        else if (d != 0)
        {
            // each of these ends on a known frame of Run, so the legs never lose the beat
            if (now == "Land_Hero" && pose.ClipTime < 0.55f && !turn) Go("Land_Hero_ToRun");
            else if (now == "Run_Start" || now == "Land_ToRun" || now == "Land_Hero_ToRun" || now == "Dash_ToRun" || now.StartsWith("Dash_Back_T") || now.StartsWith("Turn")) { if (still) pose.Play("Run", pose.RunFrame() * F, 0.14f, false); }
            else if (now != "Run") Go("Run_Start");
            if (pose.Clip == "Run") pose.Speed = Mathf.Clamp(speed / 4.2f, 0.5f, 1.8f);
        }
        else if (now == "Run" || now == "Run_Start" || now == "Land_ToRun" || now == "Land_Hero_ToRun" || now == "Dash_ToRun" || now.StartsWith("Dash_Back_T") || now.StartsWith("Turn"))
        {
            float f = pose.RunFrame();
            Go(f > 26f && f < 55f ? "Run_Stop" : "Run_Stop_Mirror");
        }
        else if (now != "Idle" && still) Go("Idle");

        pose.Tick(dt, floorY);
    }

    void Go(string clip, float time = 0f, bool turn = false) { pose.Play(turn && clip != "Dash_Back" ? clip : pose.Variant(clip), time, turn); }

    public ForgePoseBlender Pose { get { return pose; } }
}
