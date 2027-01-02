using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying the Inspection Drone's clips over a flat floor. It is not the enemy: it fakes the states and the movement that the timing table asks for,
/// and hands them to the real InspectionDroneAnimator, the same way the network does.
/// The mouse is the player: the beam and the dive aim at it.
/// A / D or arrows fly (Left Shift: fast), 1 searches, 2 rests (3 looks round), 4 its old job (4 again stops it), 5 spots the player, 6 loses them.
/// 7 the countdown from the start, 8 the alarm, 8 again ends it. Space dives, V blocks that dive. Z hit from the front, X from behind, C stun.
/// U launches, J hits it in the air, K knocks it away, L slams it. B, N, M the three deaths. Any other key after a death brings it back. Tab is slow motion.
/// </summary>
public class InspectionDroneClipTester : MonoBehaviour
{
    public InspectionDroneAnimator drone;
    public Transform followCamera;
    public float hoverHeight = 2.4f;

    EnemyBase.State state = EnemyBase.State.Patrol; AirborneBody.AirState air;
    float time, airTime, aim = -45f, count = -1f; int facing = 1; bool stunned; Vector2 velocity, dive; float diveLeft; string help = "";

    void Set(EnemyBase.State s) { state = s; time = 0f; }
    void SetAir(AirborneBody.AirState a) { air = a; airTime = 0f; if (a != AirborneBody.AirState.None) state = EnemyBase.State.Airborne; }
    bool Alert { get { return state != EnemyBase.State.Patrol; } }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f || drone == null) return;
        int d = 0; bool fast = false, slow = false; string key = ""; Vector2 mouse = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++; if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--; fast = k.leftShiftKey.isPressed; slow = k.tabKey.wasPressedThisFrame;
            var keys = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.digit7Key, k.digit8Key, k.spaceKey, k.zKey, k.xKey, k.cKey, k.uKey, k.jKey, k.kKey, k.lKey, k.bKey, k.nKey, k.mKey, k.vKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) key = Keys.Substring(i, 1);
        }
        if (Mouse.current != null) mouse = Mouse.current.position.ReadValue();
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++; if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--; fast = Input.GetKey(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab); mouse = Input.mousePosition;
        var codes = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Space, KeyCode.Z, KeyCode.X, KeyCode.C, KeyCode.U, KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.B, KeyCode.N, KeyCode.M, KeyCode.V };
        for (int i = 0; i < codes.Length; i++) if (Input.GetKeyDown(codes[i])) key = Keys.Substring(i, 1);
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(dt, d, fast, key, Target(mouse));
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-4f * dt)); followCamera.position = c; }
    }
    const string Keys = "12345678 zxcujklbnmv";

    Vector2 Target(Vector2 mouse)
    {
        Camera cam = Camera.main; if (cam == null) return new Vector2(transform.position.x + facing * 2f, 1f);
        Ray ray = cam.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f)); float t = Mathf.Abs(ray.direction.z) > 1e-4f ? -ray.origin.z / ray.direction.z : 0f; Vector3 p = ray.origin + ray.direction * t; return new Vector2(p.x, Mathf.Max(0.1f, p.y));
    }

    void Step(float dt, int d, bool fast, string key, Vector2 player)
    {
        time += dt; airTime += dt; Vector2 at = transform.position; Vector2 to = player - at;
        bool free = state == EnemyBase.State.Patrol || state == EnemyBase.State.Chase || state == EnemyBase.State.Notice;
        if (state == EnemyBase.State.Dead && key != "" && time > 1f) { Set(EnemyBase.State.Patrol); transform.position = new Vector3(at.x, hoverHeight, 0f); velocity = Vector2.zero; count = -1f; key = ""; }
        switch (key)
        {
            case "1": drone.SetCalm(InspectionDroneAnimator.Calm.Search); if (free) Set(EnemyBase.State.Patrol); break;
            case "2": drone.SetCalm(InspectionDroneAnimator.Calm.Rest); if (free) Set(EnemyBase.State.Patrol); break;
            case "3": drone.LookAround(); break;
            case "4": inspects = !inspects; drone.SetCalm(inspects ? InspectionDroneAnimator.Calm.Inspect : InspectionDroneAnimator.Calm.Rest); if (free) Set(EnemyBase.State.Patrol); break;
            case "5": if (state == EnemyBase.State.Patrol) Set(EnemyBase.State.Notice); break;
            case "6": if (state == EnemyBase.State.Chase) { Set(EnemyBase.State.Patrol); count = -1f; } break;
            case "7": count = 0f; if (state == EnemyBase.State.Patrol) Set(EnemyBase.State.Notice); break;
            case "8": if (state == InspectionDroneAnimator.AlarmState) Set(EnemyBase.State.Chase); else if (free) Set(InspectionDroneAnimator.AlarmState); break;
            case " ": if (free) { Set(EnemyBase.State.Telegraph); facing = to.x >= 0f ? 1 : -1; } break;
            case "v": guard = state == EnemyBase.State.Telegraph || state == EnemyBase.State.Attack; break;
            case "z": case "x": drone.Hit(key == "x"); if (free || state == EnemyBase.State.Recover || state == InspectionDroneAnimator.AlarmState || state == EnemyBase.State.Stagger) { Set(EnemyBase.State.Stagger); velocity = new Vector2((key == "x" ? 2.2f : -2.2f) * drone.Facing, 0f); } break;
            case "c": if (state != EnemyBase.State.Dead && air == AirborneBody.AirState.None) { Set(EnemyBase.State.Stunned); stunned = true; velocity = Vector2.zero; } break;
            case "u": if (state != EnemyBase.State.Dead) { drone.Hit(); SetAir(AirborneBody.AirState.Launched); velocity = new Vector2(0f, 3f); } break;
            case "j": if (state != EnemyBase.State.Dead) { drone.Hit(); if (air != AirborneBody.AirState.Held) SetAir(AirborneBody.AirState.Held); airTime = 0f; velocity = Vector2.zero; } break;
            case "k": if (air == AirborneBody.AirState.Held) { SetAir(AirborneBody.AirState.Launched); velocity = new Vector2(-4.5f * drone.Facing, 1f); } break;
            case "l": if (state != EnemyBase.State.Dead) SetAir(AirborneBody.AirState.Slammed); break;
            case "b": case "n": case "m": if (state != EnemyBase.State.Dead) { drone.SetDeath(key == "b" ? InspectionDroneAnimator.Death.CutInHalf : key == "n" ? InspectionDroneAnimator.Death.LostRotor : InspectionDroneAnimator.Death.Quick); air = AirborneBody.AirState.None; stunned = false; velocity = Vector2.zero; Set(EnemyBase.State.Dead); } break;
        }
        // ---- the states, one after the other
        if (state == EnemyBase.State.Notice && time > 0.63f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stagger && time > 0.25f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stunned && time > 2f) { stunned = false; Set(EnemyBase.State.Chase); }
        if (state == InspectionDroneAnimator.AlarmState && time > 6f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Recover && time > 1f) Set(EnemyBase.State.Chase);
        if (state != EnemyBase.State.Recover) thrown = false;
        if (count >= 0f && state != EnemyBase.State.Dead) { count = Mathf.Min(1f, count + dt / 10f); drone.SetCountdown(count); if (count >= 1f && state == EnemyBase.State.Chase) { Set(InspectionDroneAnimator.AlarmState); count = -1f; } }
        // ---- the movement of the timing table
        Vector2 wish = Vector2.zero; float grip = 9f;
        if (state == EnemyBase.State.Patrol || state == EnemyBase.State.Chase || state == EnemyBase.State.Notice)
        {
            if (state == EnemyBase.State.Patrol) { if (d != 0) facing = d; } else if (Mathf.Abs(to.x) > 0.2f) facing = to.x > 0f ? 1 : -1;
            wish = new Vector2(d * (fast ? 5f : 1.8f), Mathf.Clamp((hoverHeight - at.y) * 2.6f, -4f, 4f)); grip = fast ? 9f : 3.6f; if (Mathf.Abs(hoverHeight - at.y) > 0.4f) grip = 9f;
        }
        float below = Mathf.Atan2(at.y - player.y, to.x * facing) * 180f / Mathf.PI, sweep = 52.5f - 27.5f * Mathf.Cos(Time.time * 2f * Mathf.PI / 5f);
        if (state == EnemyBase.State.Patrol) below = sweep; if (state != EnemyBase.State.Attack && !(state == EnemyBase.State.Telegraph && time > 0.35f)) aim = facing > 0 ? -below : -180f + below;
        if (state == EnemyBase.State.Telegraph)
        {
            float t = Mathf.Clamp01(time / 0.35f), w = 30f * t * t * (1f - t) * (1f - t) / 0.35f; velocity = new Vector2(-facing * 0.35f * w, 0.25f * w);
            if (time > 0.6f) { Set(EnemyBase.State.Attack); float a = aim * Mathf.PI / 180f; dive = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); diveLeft = to.magnitude + 1.2f; }
        }
        else if (state == EnemyBase.State.Attack)
        {
            velocity = dive * (13f * Mathf.Min(1f, time / 0.08f)); diveLeft -= velocity.magnitude * dt; bool stopped = guard && diveLeft < 1.9f;
            if (stopped) { guard = false; drone.EndDive(InspectionDroneAnimator.DiveEnd.Blocked); carried = Vector2.zero; thrown = true; Set(EnemyBase.State.Recover); }
            else if (at.y <= 0.36f || diveLeft <= 0f || time > 0.8f) { bool floor = at.y <= 0.36f; drone.EndDive(floor ? InspectionDroneAnimator.DiveEnd.HitFloor : InspectionDroneAnimator.DiveEnd.Missed); if (floor) velocity = Vector2.zero; carried = velocity; Set(EnemyBase.State.Recover); }
        }
        else if (state == EnemyBase.State.Recover)
        {
            float m = 1f - Mathf.Min(1f, time / 0.5f); velocity = thrown ? new Vector2(-facing * 4.6f * m * m, 2.2f * m * m) : carried.magnitude > 0.1f ? new Vector2(carried.x * 0.55f * m * m, carried.y * 0.6f * Mathf.Pow(Mathf.Max(0f, 1f - time / 0.16f), 2f) + (time < 0.55f ? 2.3f * Mathf.Sin(Mathf.PI * time / 0.55f) : 0f)) : Vector2.zero;
        }
        else if (air == AirborneBody.AirState.Slammed) velocity = new Vector2(0f, -18f);
        else if (air == AirborneBody.AirState.Launched && airTime < 0.4f) { }
        else { float step = grip * dt; Vector2 gap = wish - velocity; velocity = gap.magnitude <= step ? wish : velocity + gap * (step / gap.magnitude); }
        // ---- in the air: launched, held, slammed, lying
        if (air == AirborneBody.AirState.Launched && airTime > 0.65f) { SetAir(AirborneBody.AirState.None); Set(EnemyBase.State.Chase); }
        else if (air == AirborneBody.AirState.Held && airTime > 1f) { SetAir(AirborneBody.AirState.None); Set(EnemyBase.State.Chase); }
        else if (air == AirborneBody.AirState.Slammed && at.y <= 0.36f) { SetAir(AirborneBody.AirState.Recover); velocity = Vector2.zero; }
        else if (air == AirborneBody.AirState.Recover && airTime > 0.9f) { SetAir(AirborneBody.AirState.None); Set(EnemyBase.State.Chase); }
        if (state == EnemyBase.State.Dead || air == AirborneBody.AirState.Held || air == AirborneBody.AirState.Recover) velocity = Vector2.zero;
        at += velocity * dt; at.y = Mathf.Max(0.35f, at.y); transform.position = new Vector3(at.x, at.y, 0f);
        drone.SetAim(aim); drone.Show(state, facing, stunned, air); help = state == InspectionDroneAnimator.AlarmState ? "Alarm" : state.ToString();
    }
    bool inspects, guard, thrown; Vector2 carried;

    void OnGUI()
    {
        GUI.Label(new Rect(12f, 8f, 1100f, 24f), "A/D fly (Shift fast)   1 search  2 rest  3 look  4 old job   5 spot  6 lose  7 countdown  8 alarm   Space dive at the mouse, V blocked   Z X hits  C stun");
        GUI.Label(new Rect(12f, 28f, 1100f, 24f), "U launch  J air hit  K knock away  L slam   B N M deaths   Tab slow motion        " + (drone != null ? help + "  >  " + drone.Clip : ""));
    }
}
