using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying the Line Worker's clips. It is not the enemy: it fakes the states and the movement that the timing table asks for,
/// and hands them to the real LineWorkerAnimator. There is a flat floor, a slope to the right and a ledge to the left.
/// A / D or arrows walk (Left Shift: fast), 1 wait, 2 his old job, 3 look round, 4 check the wrench, 5 notice, 6 lose the player.
/// After 5 he has his guard up: A / D step forward and back while he keeps facing the player, with Left Shift he walks at them fast, T turns him.
/// Space is the heavy swing, R the rush. F = the next hit lands on Forge's plates. E = the player gets away while he runs. H hesitates, Q blinks the chip light.
/// Y jumps. Z hit from the front, X from behind, V a heavy hit, C stun (hits work then too), G breakout.
/// U launches, J hits him in the air, K knocks him away. B, N, M the three deaths. Any other key after a death brings him back. Tab is slow motion.
/// </summary>
public class LineWorkerClipTester : MonoBehaviour
{
    public LineWorkerAnimator worker;
    public Transform followCamera;
    [Tooltip("Where the slope starts, how steep it is and how long. The ledge is at -8, 1.5 m deep.")]
    public float slopeStart = 6f, slopeAngle = 20f, slopeLength = 6f;

    EnemyBase.State state = EnemyBase.State.Patrol; AirborneBody.AirState air; float time, airTime, squat = -1f; int facing = 1, hit; bool rush, plates, away; Vector2 velocity; string help = ""; Vector2 from;
    const string Keys = "123456 yzxvcgujrbnmtfehq";

    void Set(EnemyBase.State s) { state = s; time = 0f; }
    void SetAir(AirborneBody.AirState a) { air = a; airTime = 0f; squat = -1f; if (a != AirborneBody.AirState.None) state = EnemyBase.State.Airborne; }

    /// <summary>Height of the test floor.</summary>
    public float Floor(float x)
    {
        if (x < -8f) return -1.5f; float up = Mathf.Tan(slopeAngle * Mathf.PI / 180f); return Mathf.Clamp(x - slopeStart, 0f, slopeLength * Mathf.Cos(slopeAngle * Mathf.PI / 180f)) * up;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f || worker == null) return;
        int d = 0; bool fast = false, slow = false; string key = "";
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++; if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--; fast = k.leftShiftKey.isPressed; slow = k.tabKey.wasPressedThisFrame;
            var keys = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.spaceKey, k.yKey, k.zKey, k.xKey, k.vKey, k.cKey, k.gKey, k.uKey, k.jKey, k.kKey, k.rKey, k.bKey, k.nKey, k.mKey, k.tKey, k.fKey, k.eKey, k.hKey, k.qKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) key = Keys.Substring(i, 1);
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++; if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--; fast = Input.GetKey(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab);
        var codes = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Space, KeyCode.Y, KeyCode.Z, KeyCode.X, KeyCode.V, KeyCode.C, KeyCode.G, KeyCode.U, KeyCode.J, KeyCode.K, KeyCode.R, KeyCode.B, KeyCode.N, KeyCode.M, KeyCode.T, KeyCode.F, KeyCode.E, KeyCode.H, KeyCode.Q };
        for (int i = 0; i < codes.Length; i++) if (Input.GetKeyDown(codes[i])) key = Keys.Substring(i, 1);
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(dt, d, fast, key);
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-4f * dt)); followCamera.position = c; }
    }

    void Step(float dt, int d, bool fast, string key)
    {
        time += dt; airTime += dt; Vector2 at = transform.position; float ground = Floor(at.x); bool stands = at.y <= ground + 0.02f && velocity.y <= 0f;
        bool alert = state == EnemyBase.State.Chase, free = state == EnemyBase.State.Patrol || alert || state == EnemyBase.State.Notice, dead = state == EnemyBase.State.Dead;
        if (dead) { if (key != "" && time > 2.2f) { Set(EnemyBase.State.Patrol); velocity = Vector2.zero; } key = ""; }
        switch (key)
        {
            case "1": case "2": worker.SetCalm(key == "1" ? WorkerAnimator.Calm.Wait : WorkerAnimator.Calm.Work); if (free) Set(EnemyBase.State.Patrol); break;
            case "3": worker.LookAround(); break;
            case "4": worker.CheckWrench(); break;
            case "5": if (state == EnemyBase.State.Patrol) Set(EnemyBase.State.Notice); break;
            case "6": if (alert) Set(EnemyBase.State.Patrol); break;
            case "t": if (free) facing = -facing; break;
            case " ": case "r": if (free && stands && squat < 0f) { rush = key == "r"; away = plates = false; hit = 0; worker.SetAttack(rush ? LineWorkerAnimator.AttackKind.Rush : LineWorkerAnimator.AttackKind.Swing); Set(EnemyBase.State.Telegraph); } break;
            case "f": plates = true; break;
            case "e": away = true; break;
            case "h": worker.Hesitate(); break;
            case "q": worker.BlinkLight(); break;
            case "y": if (free && stands && squat < 0f) { squat = 0f; worker.JumpWindup(); } break;
            case "z": case "x": case "v":
                worker.Hit(new Vector2((key == "x" ? 1f : -1f) * worker.Facing, 0f), key == "v");
                if (squat < 0f && stands && (free || state == EnemyBase.State.Recover || state == EnemyBase.State.Stagger)) { Set(EnemyBase.State.Stagger); velocity = new Vector2((key == "x" ? 1f : -1f) * (key == "v" ? 2.4f : 1.4f) * worker.Facing, 0f); } break;
            case "c": if (air == AirborneBody.AirState.None) { squat = -1f; Set(EnemyBase.State.Stunned); velocity = new Vector2(0f, velocity.y); } break;
            case "g": if (air == AirborneBody.AirState.None && stands) { squat = -1f; velocity = Vector2.zero; Set(EnemyBase.State.Chase); worker.Breakout(); } break;
            case "u": if (air == AirborneBody.AirState.None && stands) { worker.Hit(new Vector2(-worker.Facing, 0f)); SetAir(AirborneBody.AirState.Launched); from = at; velocity = Vector2.zero; } break;
            case "j": if (air == AirborneBody.AirState.Held) { worker.Hit(new Vector2(-worker.Facing, 0f)); airTime = 0f; } break;
            case "k": if (air == AirborneBody.AirState.Held) { SetAir(AirborneBody.AirState.Launched); velocity = new Vector2(-4.5f * worker.Facing, 4f); airTime = 1f; } break;
            case "b": case "n": case "m": worker.SetDeath(key == "b" ? WorkerAnimator.Death.CutInHalf : key == "n" ? WorkerAnimator.Death.FallApart : WorkerAnimator.Death.Quick); air = AirborneBody.AirState.None; squat = -1f; velocity = Vector2.zero; Set(EnemyBase.State.Dead); break;
        }
        // ---- the states, one after the other
        if (state == EnemyBase.State.Notice && time > 0.5f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stagger && time > 0.25f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stunned && time > 2f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Recover && time > recover) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Telegraph && time > (rush ? LineWorkerAnimator.RushWarning : LineWorkerAnimator.SwingWarning)) Set(EnemyBase.State.Attack);
        float push = 0f;            // the speed of an attack, in the way he faces
        if (state == EnemyBase.State.Telegraph && !rush && time > 0.45f) push = 3f;                                             // the planting step: 0.6 m in the last 0.2 s
        if (state == EnemyBase.State.Attack && !rush) { if (plates && time > 0.1f) Bounce(); else if (time > LineWorkerAnimator.SwingTime) { recover = LineWorkerAnimator.SwingRecover; Set(EnemyBase.State.Recover); } }
        if (state == EnemyBase.State.Attack && rush)
        {
            if (hit == 0) { push = 6f; if (away && time > 0.3f) { recover = 0.5f; Set(EnemyBase.State.Recover); } else if (time > 0.7f) { hit = 1; time = 0f; worker.RushHit(1); } }
            if (hit > 0)
            {
                if (hit == 1 && time >= LineWorkerAnimator.SecondHitAt) { hit = 2; worker.RushHit(2); } if (hit == 2 && time >= LineWorkerAnimator.ThirdHitAt) { hit = 3; worker.RushHit(3); }
                float t = time - (hit == 1 ? 0f : hit == 2 ? LineWorkerAnimator.SecondHitAt : LineWorkerAnimator.ThirdHitAt);
                push = hit == 1 ? (t < 0.2f ? 2f : 0f) : hit == 2 ? (t > 0.033f && t < 0.233f ? 2f : 0f) : t > 0.1f && t < 0.3f ? 3.5f : 0f;      // 0.4, 0.4 and 0.7 m, each in the step before the hit
                if (plates && t > LineWorkerAnimator.LiveFrom(hit) + 0.07f) Bounce(); else if (time >= LineWorkerAnimator.RecoverAt) { recover = LineWorkerAnimator.RushRecover; Set(EnemyBase.State.Recover); }
            }
        }
        // ---- the movement of the timing table
        float wish = 0f; free = state == EnemyBase.State.Patrol || state == EnemyBase.State.Chase;
        bool busy = worker.Clip != null && (worker.Clip.StartsWith("Turn_") && worker.ClipTime < 0.45f || worker.Clip.StartsWith("Breakout") || worker.Clip == "Jump_Land" && worker.ClipTime < 0.4f);
        if (free && squat < 0f) { if (state == EnemyBase.State.Patrol && d != 0) facing = d; wish = busy ? 0f : state == EnemyBase.State.Chase ? (fast && d == facing ? 3.2f : 1.4f) * d : d * (fast ? 3.2f : 2f); }
        if (state != EnemyBase.State.Airborne && stands) { if (push != 0f) velocity.x = push < 6f ? push * facing : Mathf.MoveTowards(velocity.x, push * facing, 40f * dt); else velocity.x = Mathf.MoveTowards(velocity.x, wish, (state == EnemyBase.State.Attack || state == EnemyBase.State.Recover && away ? state == EnemyBase.State.Attack ? 99f : 20f : state == EnemyBase.State.Recover ? 99f : 12f) * dt); }
        if (squat >= 0f) { squat += dt; velocity.x = 0f; if (squat > 1.25f) { squat = -1f; velocity = new Vector2(3f * facing, 11f); worker.JumpLaunch(); } }
        // ---- in the air: launched, held, slammed, lying
        if (air == AirborneBody.AirState.Launched && airTime < 0.4f) { float u = airTime / 0.4f; at.y = from.y + 2f * (2f * u - u * u); }
        else if (air == AirborneBody.AirState.Launched && airTime < 0.9f && velocity.x == 0f && velocity.y == 0f) { SetAir(AirborneBody.AirState.Held); }
        else if (air == AirborneBody.AirState.Held) { if (airTime > 0.9f) { SetAir(AirborneBody.AirState.Launched); airTime = 1f; velocity = new Vector2(0f, -0.1f); } }
        else if (air == AirborneBody.AirState.Recover) { velocity = Vector2.zero; if (airTime > 0.9f) { SetAir(AirborneBody.AirState.None); Set(EnemyBase.State.Chase); } }
        else if (!dead)
        {
            at.x += velocity.x * dt; ground = Floor(at.x); if (air == AirborneBody.AirState.Launched) velocity.x = Mathf.MoveTowards(velocity.x, 0f, 6f * dt);
            if (at.y > ground + 0.12f || velocity.y > 0f) { velocity.y = Mathf.Max(-25f, velocity.y - 35f * dt); at.y = Mathf.Max(ground, at.y + velocity.y * dt); }
            else { at.y = ground; velocity.y = 0f; }
            if (at.y <= ground && velocity.y <= 0f) { velocity.y = 0f; if (air == AirborneBody.AirState.Launched) SetAir(AirborneBody.AirState.Recover); }
        }
        at.x = Mathf.Clamp(at.x, -12f, 16f); transform.position = new Vector3(at.x, at.y, 0f);
        worker.SetWaiting(state == EnemyBase.State.Chase && !fast); worker.Show(state, facing, state == EnemyBase.State.Stunned, air); help = state + (plates ? "   (on the plates)" : "");
    }

    float recover;
    void Bounce() { plates = false; recover = 0.53f; worker.Blocked(); Set(EnemyBase.State.Recover); }

    void OnGUI()
    {
        GUI.Label(new Rect(12f, 8f, 1400f, 24f), "A/D walk (Shift fast)   1 wait  2 old job  3 look  4 check wrench   5 notice  6 lose   then: A/D step, Shift fast, T turn, Space swing, R rush, F blocked, E got away, H hesitate   Q blink");
        GUI.Label(new Rect(12f, 28f, 1400f, 24f), "Y jump   Z front  X back  V heavy  C stun  G breakout   U launch  J air hit  K knock away   B N M deaths   Tab slow motion        " + help + "  >  " + (worker != null ? worker.Clip : ""));
    }
}
