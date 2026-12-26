using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying Spark's clips on a flat floor. It is not the player controller and touches none of your scripts.
/// A / D or arrows run, Space jumps, Left Shift dashes (in the air: Air Dash), J light, K heavy, U launcher, Tab switches slow motion.
/// Air combos: U then J J J J, or jump and J. K in the air is the slam that fits the combo.
/// 1, 2 the extra idles, 3 (hold) Power Surge, 4 throw the sword, 5 catch it, 6 (hold) Cut Through, 7 Charged Fists, 8 hang on a wall in the air (Space jumps off). 3, 4 and 5 work in the air too.
/// 9 light hit, 0 heavy hit, O and P the same from behind, N falls (N again: gets up), M dies, standing or down (M again: back on his feet).
/// T drops him from 8 m: the hero landing. Hold a direction to run on out of it.
/// Put it on the model itself. Look at him with a camera that points along +Z.
/// </summary>
[RequireComponent(typeof(Animator))]
public class SparkClipTester : MonoBehaviour
{
    [Header("Stand-in movement (your own controller replaces this)")]
    public float runSpeed = 4.9f;
    public float acceleration = 40f;
    public float jumpSpeed = 9.2f;
    public float gravity = 26f;
    public float dashSpeed = 12f;
    public float dashTime = 0.20f;
    public float slamSpeed = 18f;
    public float launchHeight = 2.5f;
    public float launchTime = 0.40f;
    public float floorY = 0f;
    public Transform followCamera;

    const float F = 1f / 60f;
    SparkPoseBlender pose;
    float velocity, rise, dash;
    int facing = 1;
    bool grounded = true;

    void Start()
    {
        pose = new SparkPoseBlender(GetComponent<Animator>());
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
            jump = k.spaceKey.wasPressedThisFrame; dashKey = k.leftShiftKey.wasPressedThisFrame; slow = k.tabKey.wasPressedThisFrame; hold = k.digit6Key.isPressed || k.digit3Key.isPressed;
            key = k.jKey.wasPressedThisFrame ? "L" : k.kKey.wasPressedThisFrame ? "H" : k.uKey.wasPressedThisFrame ? "U" : "";
            ability = k.digit1Key.wasPressedThisFrame ? 1 : k.digit2Key.wasPressedThisFrame ? 2 : k.digit3Key.wasPressedThisFrame ? 3 : k.digit4Key.wasPressedThisFrame ? 4 : k.digit5Key.wasPressedThisFrame ? 5 : k.digit6Key.wasPressedThisFrame ? 6 : k.digit7Key.wasPressedThisFrame ? 7 : k.digit8Key.wasPressedThisFrame ? 8 : k.digit9Key.wasPressedThisFrame ? 11 : k.digit0Key.wasPressedThisFrame ? 12 : k.nKey.wasPressedThisFrame ? 13 : k.mKey.wasPressedThisFrame ? 14 : k.oKey.wasPressedThisFrame ? 15 : k.pKey.wasPressedThisFrame ? 16 : k.tKey.wasPressedThisFrame ? 17 : 0;
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--;
        jump = Input.GetKeyDown(KeyCode.Space); dashKey = Input.GetKeyDown(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab); hold = Input.GetKey(KeyCode.Alpha6) || Input.GetKey(KeyCode.Alpha3);
        key = Input.GetKeyDown(KeyCode.J) ? "L" : Input.GetKeyDown(KeyCode.K) ? "H" : Input.GetKeyDown(KeyCode.U) ? "U" : "";
        for (int i = 1; i <= 8; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) ability = i;
        if (Input.GetKeyDown(KeyCode.Alpha9)) ability = 11; if (Input.GetKeyDown(KeyCode.Alpha0)) ability = 12; if (Input.GetKeyDown(KeyCode.N)) ability = 13; if (Input.GetKeyDown(KeyCode.M)) ability = 14; if (Input.GetKeyDown(KeyCode.O)) ability = 15; if (Input.GetKeyDown(KeyCode.P)) ability = 16; if (Input.GetKeyDown(KeyCode.T)) ability = 17;
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        if (dashKey && !grounded) { dashKey = false; ability = 9; }
        if (!Ability(Time.deltaTime, ability, hold, jump, d)) Step(Time.deltaTime, d, jump, dashKey, key);
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-6f * Time.deltaTime)); followCamera.position = c; }
    }

    // ---- abilities: each one just plays; only the movement that goes with it is faked here
    string special = ""; float specialTime; Renderer spike;

    void Begin(string clip) { special = clip; specialTime = 0f; attack = ""; wanted = 0f; Go(clip); pose.Speed = 1f; }

    /// <summary>True while an ability plays.</summary>
    bool Ability(float dt, int key, bool hold, bool jump, int d)
    {
        bool down = special == "Knockdown" || special == "Downed_Loop", dead = special == "Death";
        if (key == 17) { if (special == "" && grounded) { Vector3 up = transform.position; up.y = floorY + 8f; transform.position = up; grounded = false; rise = 0f; top = up.y; attack = ""; dash = 0f; Go("Jump_Fall"); } key = 0; }
        if (special.StartsWith("PowerSurge_")) return Surge(dt, hold);
        if (key == 13 && down) Begin("GetUp");
        else if (key == 14 && dead) { special = ""; Go("Idle"); }
        else if (key == 14 && special == "Downed_Loop") { Begin("Death"); pose.Play("Death", 2.20f); }
        else if (key >= 11 && grounded && !down && !dead) { dash = 0f; Begin(key == 11 ? "Hit_Light" : key == 12 ? "Hit_Heavy" : key == 15 ? "Hit_Light_Back" : key == 16 ? "Hit_Heavy_Back" : key == 13 ? "Knockdown" : "Death"); }
        else if (key >= 11) key = 0;
        if (special == "")
        {
            if (pose.Clip == "Idle" && key == 1) { Go("Idle_Scan"); return false; }
            if (pose.Clip == "Idle" && key == 2) { Go("Idle_SelfCheck"); return false; }
            if (key == 0 || attack != "" || dash > 0f) return false;
            if (key == 3) { held = 0f; phase = 0; Begin(grounded ? "PowerSurge_Charge" : "PowerSurge_Air_Charge"); return Surge(dt, hold); }
            else if (key == 4 && pose.EmptyHand < 0.5f) Begin(grounded ? "SpikeThrow" : "SpikeThrow_Air");
            else if (key == 5 && pose.EmptyHand > 0.5f) Begin(grounded ? "SpikeCatch" : "SpikeCatch_Air");
            else if (grounded && key == 6 && pose.EmptyHand < 0.5f) Begin("CutThrough_Charge");
            else if (grounded && key == 7) Begin("ChargedFists");
            else if (!grounded && key == 8) Begin("WallCling_Grab");
            else if (!grounded && key == 9) { if (d != 0 && d != facing) { facing = d; Go("AirDash", 0f, true); special = "AirDash"; specialTime = 0f; } else Begin("AirDash"); }
            else return false;
        }
        specialTime += dt; velocity = 0f; Vector3 p = transform.position; bool done = pose.Done;
        if (spike == null) foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) if (r.name == "Spike_Mesh") spike = r;
        if (special.StartsWith("SpikeThrow") && specialTime >= 0.38f && spike != null) { spike.enabled = false; pose.EmptyHand = 1f; }
        if (special.StartsWith("SpikeCatch") && specialTime >= 0.25f && spike != null) { spike.enabled = true; pose.EmptyHand = 0f; }
        if (special == "CutThrough_Charge" && done) Begin(hold ? "CutThrough_Hold" : "CutThrough_Slash");
        else if (special == "CutThrough_Hold" && !hold) Begin("CutThrough_Slash");
        else if (special == "WallCling_Grab" && done) Begin("WallCling_Loop");
        else if (special.StartsWith("WallCling") && jump) { Begin("WallJump"); rise = 0f; }
        else if (special == "AirDash" && specialTime > 0.10f && specialTime < 0.34f) p.x += facing * 14f * dt;
        else if (special == "WallJump" && specialTime > 0.20f) { if (rise == 0f) rise = 7f; p.x += facing * 6f * dt; rise -= gravity * dt; p.y = Mathf.Max(floorY, p.y + rise * dt); }
        if (special.StartsWith("Hit") && (d != 0 || jump) && specialTime > (special.StartsWith("Hit_Light") ? 0.20f : 0.50f)) done = true;
        if (special == "Knockdown" && done) Begin("Downed_Loop");
        transform.position = p;
        if (done && special != "Downed_Loop" && special != "Death" && !special.StartsWith("CutThrough_C") && !special.StartsWith("WallCling")) { special = ""; if (grounded) Go("Idle"); else Go("Jump_Fall"); }
        pose.Tick(dt, floorY); return true;
    }

    // ---- Power Surge: hold the key. The same steps as in SparkAnimator
    float held, top = float.NegativeInfinity; int phase;
    bool Surge(float dt, bool hold)
    {
        held += dt; specialTime += dt; velocity = 0f; Vector3 p = transform.position; bool fires = special.Contains("Fire");
        if (!grounded && fires) { rise -= gravity * dt; p.x -= facing * new[] { 0f, 1.5f, 3.5f, 6f }[phase] * dt; }          // hangs while he charges; the shot pushes him back
        else if (fires && phase == 3 && specialTime > 0.10f && specialTime < 0.40f) p.x -= facing * 0.5f / 0.3f * dt;            // the third shot slides him half a metre
        if (!grounded && fires) { p.y += rise * dt; if (p.y <= floorY) { p.y = floorY; rise = 0f; grounded = true; special = ""; transform.position = p; Go("Land"); pose.Tick(dt, floorY); return true; } } else rise = 0f;
        transform.position = p;
        if (!fires)
        {
            if (!hold && phase == 0) phase = held >= 1.4f ? 3 : held >= 0.6f ? 2 : 1;
            if (phase > 0 && held >= 0.28f) Begin((grounded ? "PowerSurge_Fire" : "PowerSurge_Air_Fire") + phase);
            else
            {
                string c = !grounded ? (held < 0.35f ? "PowerSurge_Air_Charge" : "PowerSurge_Air_Hold") : held < 0.35f ? "PowerSurge_Charge" : held < 0.45f ? "PowerSurge_Hold1" : held < 0.75f ? "PowerSurge_To2" : held < 1.05f ? "PowerSurge_Hold2" : held < 1.5f ? "PowerSurge_To3" : "PowerSurge_Hold3";
                if (c != special) Begin(c);
            }
        }
        else if (pose.Done) { special = ""; Go(grounded ? "Idle" : "Jump_Fall"); }
        pose.Tick(dt, floorY); return true;
    }

    // ---- stand-in combos. Your ComboRunner replaces this.
    // clip -> wind-up, swing, recovery in seconds, and how far it steps forward in metres
    static readonly Dictionary<string, Vector4> Moves = new Dictionary<string, Vector4>
    {
        { "Atk_L", new Vector4(0.15f, 0.13f, 0.36f, 0.42f) }, { "Atk_L_Run", new Vector4(0.15f, 0.13f, 0.36f, 0.42f) }, { "Atk_LL", new Vector4(0.15f, 0.13f, 0.36f, 0.45f) },
        { "Atk_LLL", new Vector4(0.15f, 0.13f, 0.36f, 0.42f) }, { "Atk_LLLL", new Vector4(0.52f, 0.2f, 0.7f, 0.8f) }, { "Atk_H", new Vector4(0.26f, 0.16f, 0.5f, 0.65f) },
        { "Atk_HH", new Vector4(0.26f, 0.16f, 0.5f, 0.45f) }, { "Atk_LH", new Vector4(0.26f, 0.16f, 0.5f, 0.6f) }, { "Atk_LLH", new Vector4(0.26f, 0.16f, 0.5f, 0.65f) },
        { "Atk_HHL", new Vector4(0.15f, 0.13f, 0.36f, 0.45f) }, { "Atk_HHLL", new Vector4(0.15f, 0.13f, 0.36f, 0.45f) }, { "Atk_LLHL", new Vector4(0.34f, 0.2f, 0.7f, 0.5f) },
        { "Atk_LHL", new Vector4(0.34f, 0.2f, 0.7f, 0.5f) }, { "Atk_LHLL", new Vector4(0.54f, 0.22f, 0.7f, 0.7f) }, { "Atk_HHLLL", new Vector4(0.54f, 0.2f, 0.7f, 0.55f) },
        { "Atk_LLLH", new Vector4(0.42f, 0.22f, 0.8f, 0.6f) }, { "Atk_LHH", new Vector4(0.42f, 0.22f, 0.8f, 0.45f) }, { "Atk_HHH", new Vector4(0.52f, 0.28f, 0.8f, 0f) },
        { "Atk_HHLLH", new Vector4(0.62f, 0.22f, 0.8f, 0f) }, { "Atk_Launcher", new Vector4(0.26f, 0.16f, 0.5f, 0.25f) }, { "AirAtk_L", new Vector4(0.15f, 0.13f, 0.32f, 0f) },
        { "AirAtk_LL", new Vector4(0.23f, 0.17f, 0.32f, 0f) }, { "AirAtk_LLL", new Vector4(0.25f, 0.15f, 0.32f, 0f) }, { "AirAtk_LLLL", new Vector4(0.48f, 0.2f, 0.7f, 0f) },
        { "AirSlam_H_Start", new Vector4(0.28f, 0f, 0f, 0f) }, { "AirSlam_H_Loop", new Vector4(0.4f, 0f, 0f, 0f) }, { "AirSlam_H_Land", new Vector4(0f, 0f, 0.55f, 0f) },
        { "AirSlam_LH_Start", new Vector4(0.38f, 0f, 0f, 0f) }, { "AirSlam_LH_Loop", new Vector4(0.4f, 0f, 0f, 0f) }, { "AirSlam_LH_Land", new Vector4(0f, 0f, 0.55f, 0f) },
        { "AirSlam_LLH_Start", new Vector4(0.36f, 0f, 0f, 0f) }, { "AirSlam_LLH_Loop", new Vector4(0.4f, 0f, 0f, 0f) }, { "AirSlam_LLH_Land", new Vector4(0f, 0f, 0.6f, 0f) },
        { "AirSlam_LLLH_Start", new Vector4(0.42f, 0f, 0f, 0f) }, { "AirSlam_LLLH_Loop", new Vector4(0.4f, 0f, 0f, 0f) }, { "AirSlam_LLLH_Land", new Vector4(0f, 0f, 0.65f, 0f) }
    };
    static readonly HashSet<string> Finishers = new HashSet<string> { "Atk_LLLL", "Atk_LLHL", "Atk_LHLL", "Atk_HHLLL", "Atk_LLLH", "Atk_LHH", "Atk_HHH", "Atk_HHLLH", "AirAtk_LLLL" };
    string attack = "", wantedKey = ""; float attackTime, wanted, launchedFrom; bool airSpent;
    static float Total(string a) { Vector4 m = Moves[a]; return m.x + m.y + m.z; }
    /// <summary>When the next move may start.</summary>
    float Chain(string a) { Vector4 m = Moves[a]; return m.x + m.y + (a == "Atk_Launcher" ? launchTime : SparkPoseBlender.NextAfter(a, out float next) ? next : 0.5f * m.z); }
    enum Fight { None, New, On, End }

    /// <summary>The move this press leads to from move a ("" = none).</summary>
    string Next(string a, string key)
    {
        string n = "";
        if (a == "") { if (!grounded) n = airSpent ? "" : key == "L" ? "AirAtk_L" : key == "H" ? "AirSlam_H" : ""; else n = key == "U" ? "Atk_Launcher" : "Atk_" + key; return n; }
        if (a == "Atk_Launcher") return grounded ? "" : key == "L" ? "AirAtk_L" : key == "H" ? "AirSlam_H" : "";
        if (a.StartsWith("AirAtk")) { n = key == "L" ? a + key : key == "H" ? "AirSlam_" + a.Substring(7) + "H" : ""; return Moves.ContainsKey(n) || Moves.ContainsKey(n + "_Start") ? n : ""; }
        if (a.StartsWith("Atk")) return key == "U" && !Finishers.Contains(a) ? "Atk_Launcher" : Moves.ContainsKey(a + key) ? a + key : "";
        return "";
    }

    Fight Attack(float dt, string key)
    {
        if (key != "") { wanted = 0.345f; wantedKey = key; } else wanted = Mathf.Max(0f, wanted - dt);
        attackTime += dt; string n = attack;
        if (n.StartsWith("AirSlam"))
        {
            if (n.EndsWith("_Start") && attackTime >= Moves[n].x - 1e-5f) { attack = n.Replace("_Start", "_Loop"); attackTime = 0f; return Fight.New; }
            if (n.EndsWith("_Land") && attackTime >= Moves[n].z - 1e-5f) { attack = ""; return Fight.End; }
            return Fight.On;
        }
        if (n != "")
        {
            string m = wanted > 0f ? Next(n, wantedKey) : "";
            if (m != "" && attackTime >= Chain(n) - 1e-5f) n = m;
            else if (attackTime >= Total(n) - 1e-5f) { if (n == "AirAtk_LLLL") airSpent = true; attack = ""; return Fight.End; }
            else return Fight.On;
        }
        else if (wanted > 0f && dash <= 0f) n = Next("", wantedKey);
        if (n == "") return Fight.None;
        wanted = 0f; attack = n.StartsWith("AirSlam") ? n + "_Start" : n; attackTime = 0f; return Fight.New;
    }

    /// <summary>One frame: move, pick the clip, draw the pose.</summary>
    public void Step(float dt, int d, bool jump, bool dashKey, string key = "")
    {
        if (dash > 0f) dashKey = false;
        if (pose.Clip == "Land_Hero" && pose.ClipTime < 0.35f) { d = 0; jump = dashKey = false; key = ""; }          // the first moment belongs to the landing
        Fight fight = Attack(dt, key); int pressed = d; bool attacks = fight == Fight.On;
        if (jump && attacks && Moves.ContainsKey(attack) && attackTime >= Moves[attack].x && attackTime < Moves[attack].x + Moves[attack].y) jump = false;      // no jump out of the swing itself
        if (fight == Fight.On && (dashKey || jump) && grounded) { attack = ""; fight = Fight.None; }
        bool attacking = fight == Fight.New || fight == Fight.On, planted = attacking && grounded && !attack.StartsWith("Air");
        int look = fight == Fight.New && pressed != 0 ? pressed : facing;       // he may turn between attacks, never during one
        if (attacking) d = 0;
        // ---- stand-in movement
        Vector3 p = transform.position; bool wasGrounded = grounded; int dashFacing = facing;
        if (dashKey && dash <= 0f) { dash = dashTime; if (d != 0) dashFacing = d; } else dashKey = false;
        bool dashing = dash > 0f;
        if (dashing) { velocity = dashFacing * dashSpeed; dash -= dt; if (dash <= 1e-5f) { dash = 0f; velocity = d * runSpeed; } }
        else if (attacking) velocity = planted && attackTime < Moves[attack].x - 1e-5f ? look * Moves[attack].w / Moves[attack].x : 0f;      // planted: only the attack's own step forward
        else velocity = Mathf.MoveTowards(velocity, d * runSpeed, acceleration * dt);
        bool jumped = jump && grounded;
        if (attack == "Atk_Launcher" && fight == Fight.On && grounded && attackTime >= Moves[attack].x + 0.06f) { grounded = false; launchedFrom = p.y; rise = 0f; }
        if (jumped) { rise = jumpSpeed; grounded = false; }
        if (!grounded)
        {
            if (dash > 1e-5f) rise = 0f;
            float up = attacking && attack == "Atk_Launcher" ? attackTime - (Moves[attack].x + 0.06f) : -1f;
            if (up >= 0f && up < launchTime) { float q = 1f - up / launchTime; rise = 0f; p.y = Mathf.Max(p.y, launchedFrom + launchHeight * (1f - q * q)); }       // the hit lifts both of them
            else if (attacking && attack.EndsWith("_Loop")) { rise = -slamSpeed; p.y += rise * dt; }
            else if (attacking && (attack.StartsWith("AirAtk") && attackTime < Chain(attack) + 0.105f || attack.EndsWith("_Start") || up >= launchTime && up < launchTime + 0.45f)) rise = 0f;        // held in the air
            else { rise -= gravity * dt; p.y += rise * dt; }
            if (p.y <= floorY) { p.y = floorY; rise = 0f; grounded = true; }
        }
        p.x += velocity * dt; transform.position = p;

        // ---- which clip
        string now = pose.Clip; float frame = pose.ClipTime / F, speed = Mathf.Abs(velocity);
        int want = attacking ? look : d != 0 ? d : facing; bool turn;
        if (dashKey) { turn = dashFacing != facing; facing = dashFacing; }
        else { turn = want != facing && dash <= 1e-5f; if (turn) facing = want; }
        bool landed = grounded && !wasGrounded, still = pose.Done;
        if (landed)
        {
            airSpent = false;
            if (attack.EndsWith("_Loop")) { attack = attack.Replace("_Loop", "_Land"); attackTime = 0f; fight = Fight.New; landed = false; }
            else if (attacking && (attack.StartsWith("AirAtk") || attack == "Atk_Launcher")) { attack = ""; fight = Fight.None; attacking = false; }
        }
        pose.Speed = 1f;

        if (attacking)
        {
            if (fight == Fight.New) Go(attack, 0f, turn);
            else if (attack == "Atk_Launcher" && !grounded && now == attack && attackTime > Moves[attack].x + Moves[attack].y + 0.105f) pose.Play("Jump_Rise", 0f, 0.2f, false);       // carried up: no landing in the air
        }
        else if (fight == Fight.End && !dashKey && !jumped && grounded) Go(d != 0 ? "Run_Start" : "Idle", 0f, turn);
        else if (dashKey) Go("Dash", 0f, turn);
        else if (now == "Dash" && dash > 1e-5f) { }
        else if (jumped) Go("Jump_Takeoff", 0f, turn);
        else if (landed) { bool hero = top - p.y > 6f; top = float.NegativeInfinity; if (hero) velocity = 0f; Go(hero ? "Land_Hero" : d != 0 && speed > 2f ? "Land_ToRun" : "Land", 0f, turn); }
        else if (!grounded)
        {
            string air = rise > 3f ? "Jump_Rise" : rise > -3f ? "Jump_Apex" : "Jump_Fall";
            if (turn) pose.Play(air, 0f, 0.18f, true);
            else if (now.StartsWith("Jump_Takeoff") && !still && rise > 3f) { }
            else if (now != air) Go(air);
        }
        else if (turn)
        {
            if (speed > 2f || now.StartsWith("Run")) Go(facing > 0 ? "Turn_LeftToRight" : "Turn_RightToLeft", 0f, true);
            else pose.Play("Run_Start", 0f, 0.18f, true);
        }
        else if (now == "Dash") Go(d != 0 ? "Dash_ToRun" : "Dash_End");
        else if (d != 0)
        {
            // each of these ends on a known frame of Run, so the legs never lose the beat
            if (now == "Run_Start") { if (still) pose.Play("Run", 21 * F, 0.12f, false); }
            else if (now.StartsWith("Turn")) { if (still) pose.Play("Run", 27 * F, 0.12f, false); }
            else if (now == "Land_Hero" && pose.ClipTime < 0.62f && !turn) Go("Land_Hero_ToRun");
            else if (now == "Land_Hero_ToRun") { if (still) pose.Play("Run", 28 * F, 0.12f, false); }
            else if (now == "Land_ToRun") { if (still) pose.Play("Run", 22 * F, 0.12f, false); }
            else if (now == "Dash_ToRun") { if (still) pose.Play("Run", 48 * F, 0.12f, false); }
            else if (now != "Run") Go("Run_Start");
            if (pose.Clip == "Run") pose.Speed = Mathf.Clamp(speed / 4.9f, 0.5f, 1.6f);
        }
        else if (now == "Run" || now == "Run_Start" || now == "Land_ToRun" || now == "Land_Hero_ToRun" || now == "Dash_ToRun" || now.StartsWith("Turn"))
        {
            float f = Mathf.Repeat(now == "Run_Start" ? frame - 1f : now == "Dash_ToRun" ? frame + 26f : now == "Land_Hero_ToRun" ? frame - 5f : frame, 54f);
            Go(f > 24f && f < 51f ? "Run_Stop" : "Run_Stop_Mirror");
        }
        else if (now != "Idle" && still) Go("Idle");

        pose.Tick(dt, floorY);
    }

    void Go(string clip, float time = 0f, bool turn = false) { pose.Play(pose.Variant(clip), time, turn); }

    public SparkPoseBlender Pose { get { return pose; } }
}
