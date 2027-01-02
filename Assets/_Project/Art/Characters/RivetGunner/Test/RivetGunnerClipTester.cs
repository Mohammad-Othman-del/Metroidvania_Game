using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying the Rivet Gunner's clips. It is not the enemy: it fakes the states and the movement that the timing table asks for,
/// and hands them to the real RivetGunnerAnimator, the same way the network does. There is a flat floor, a slope to the right and a ledge to the left.
/// A / D or arrows walk (Left Shift: fast), 1 wait, 2 his old job, 3 look round, 4 check the gun, 5 notice, 6 lose the player.
/// After 5 he aims: A / D step forward and back while he keeps facing the player, T turns him, W / S aim higher and lower, Space fires.
/// Y jumps. Z hit from the front, X from behind, V a heavy hit, C stun (hits work then too), G breakout.
/// U launches, J hits him in the air, K knocks him away, L slams him. B, N, M the three deaths. Any other key after a death brings him back. Tab is slow motion.
/// </summary>
public class RivetGunnerClipTester : MonoBehaviour
{
    public RivetGunnerAnimator gunner;
    public Transform followCamera;
    [Tooltip("A small block that flies where the rivet would go.")]
    public Transform rivet;
    [Tooltip("Where the slope starts, how steep it is and how long. The ledge is at -8, 1.5 m deep.")]
    public float slopeStart = 6f, slopeAngle = 20f, slopeLength = 6f;

    EnemyBase.State state = EnemyBase.State.Patrol; AirborneBody.AirState air; float time, airTime, aim, squat = -1f, rivetTime = 9f; int facing = 1; bool heard; Vector2 velocity; string help = ""; Vector2 from; Vector3 rivetWay;
    const string Keys = "123456 yzxvcgujklbnmt";

    void Set(EnemyBase.State s) { state = s; time = 0f; }
    void SetAir(AirborneBody.AirState a) { air = a; airTime = 0f; squat = -1f; if (a != AirborneBody.AirState.None) state = EnemyBase.State.Airborne; }

    /// <summary>Height of the test floor.</summary>
    public float Floor(float x)
    {
        if (x < -8f) return -1.5f; float up = Mathf.Tan(slopeAngle * Mathf.PI / 180f); return Mathf.Clamp(x - slopeStart, 0f, slopeLength * Mathf.Cos(slopeAngle * Mathf.PI / 180f)) * up;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f || gunner == null) return;
        int d = 0, w = 0; bool fast = false, slow = false; string key = "";
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++; if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--; if (k.wKey.isPressed) w++; if (k.sKey.isPressed) w--; fast = k.leftShiftKey.isPressed; slow = k.tabKey.wasPressedThisFrame;
            var keys = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.spaceKey, k.yKey, k.zKey, k.xKey, k.vKey, k.cKey, k.gKey, k.uKey, k.jKey, k.kKey, k.lKey, k.bKey, k.nKey, k.mKey, k.tKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) key = Keys.Substring(i, 1);
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++; if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--; if (Input.GetKey(KeyCode.W)) w++; if (Input.GetKey(KeyCode.S)) w--; fast = Input.GetKey(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab);
        var codes = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Space, KeyCode.Y, KeyCode.Z, KeyCode.X, KeyCode.V, KeyCode.C, KeyCode.G, KeyCode.U, KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.B, KeyCode.N, KeyCode.M, KeyCode.T };
        for (int i = 0; i < codes.Length; i++) if (Input.GetKeyDown(codes[i])) key = Keys.Substring(i, 1);
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(dt, d, w, fast, key);
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-4f * dt)); followCamera.position = c; }
    }

    void OnRivet(Vector3 at, float angle) { rivetTime = 0f; float a = angle * Mathf.PI / 180f; rivetWay = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f); if (rivet != null) { rivet.position = at; rivet.rotation = Quaternion.Euler(0f, 0f, angle); } }

    void Step(float dt, int d, int w, bool fast, string key)
    {
        if (!heard) { heard = true; gunner.RivetLeaves += OnRivet; }
        time += dt; airTime += dt; rivetTime += dt; Vector2 at = transform.position; float ground = Floor(at.x); bool stands = at.y <= ground + 0.02f && velocity.y <= 0f;
        bool alert = state == EnemyBase.State.Chase, free = state == EnemyBase.State.Patrol || alert || state == EnemyBase.State.Notice, dead = state == EnemyBase.State.Dead;
        if (dead) { if (key != "" && time > 2.2f) { Set(EnemyBase.State.Patrol); velocity = Vector2.zero; } key = ""; }
        aim = Mathf.Clamp(aim + w * 40f * dt, -30f, 30f);
        switch (key)
        {
            case "1": case "2": gunner.SetCalm(key == "1" ? WorkerAnimator.Calm.Wait : WorkerAnimator.Calm.Work); if (free) Set(EnemyBase.State.Patrol); break;
            case "3": gunner.LookAround(); break;
            case "4": gunner.CheckGun(); break;
            case "5": if (state == EnemyBase.State.Patrol) Set(EnemyBase.State.Notice); break;
            case "6": if (alert) Set(EnemyBase.State.Patrol); break;
            case "t": if (free) facing = -facing; break;
            case " ": if (free && stands && squat < 0f) Set(EnemyBase.State.Telegraph); break;
            case "y": if (free && stands && squat < 0f) { squat = 0f; gunner.JumpWindup(); } break;
            case "z": case "x": case "v":
                gunner.Hit(new Vector2((key == "x" ? 1f : -1f) * gunner.Facing, 0f), key == "v");
                if (squat < 0f && stands && (free || state == EnemyBase.State.Recover || state == EnemyBase.State.Stagger)) { Set(EnemyBase.State.Stagger); velocity = new Vector2((key == "x" ? 1f : -1f) * (key == "v" ? 2.4f : 1.4f) * gunner.Facing, 0f); } break;
            case "c": if (air == AirborneBody.AirState.None) { squat = -1f; Set(EnemyBase.State.Stunned); velocity = new Vector2(0f, velocity.y); } break;
            case "g": if (air == AirborneBody.AirState.None && stands) { squat = -1f; velocity = Vector2.zero; Set(EnemyBase.State.Chase); gunner.Breakout(); } break;
            case "u": if (air == AirborneBody.AirState.None && stands) { gunner.Hit(new Vector2(-gunner.Facing, 0f)); SetAir(AirborneBody.AirState.Launched); from = at; velocity = Vector2.zero; } break;
            case "j": if (air == AirborneBody.AirState.Held) { gunner.Hit(new Vector2(-gunner.Facing, 0f)); airTime = 0f; } break;
            case "k": if (air == AirborneBody.AirState.Held) { SetAir(AirborneBody.AirState.Launched); velocity = new Vector2(-4.5f * gunner.Facing, 4f); airTime = 1f; } break;
            case "l": if (air != AirborneBody.AirState.None && air != AirborneBody.AirState.Recover) SetAir(AirborneBody.AirState.Slammed); break;
            case "b": case "n": case "m": gunner.SetDeath(key == "b" ? WorkerAnimator.Death.CutInHalf : key == "n" ? WorkerAnimator.Death.FallApart : WorkerAnimator.Death.Quick); air = AirborneBody.AirState.None; squat = -1f; velocity = Vector2.zero; Set(EnemyBase.State.Dead); break;
        }
        // ---- the states, one after the other
        if (state == EnemyBase.State.Notice && time > 0.5f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stagger && time > 0.25f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Stunned && time > 2f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Recover && time > 1.6f) Set(EnemyBase.State.Chase);
        if (state == EnemyBase.State.Attack && time > 0.15f) Set(EnemyBase.State.Recover);
        if (state == EnemyBase.State.Telegraph && time > 0.8f) { Set(EnemyBase.State.Attack); gunner.Shot(); }
        // ---- the movement of the timing table
        float wish = 0f; free = state == EnemyBase.State.Patrol || state == EnemyBase.State.Chase;
        bool busy = gunner.Clip != null && (gunner.Clip.StartsWith("Turn_") && gunner.ClipTime < 0.45f || gunner.Clip.StartsWith("Breakout") || gunner.Clip == "Jump_Land" && gunner.ClipTime < 0.4f);
        if (free && squat < 0f) { if (state == EnemyBase.State.Patrol && d != 0) facing = d; wish = busy ? 0f : state == EnemyBase.State.Chase ? (fast && d == facing ? 3.2f : d == facing ? 1.2f : 1.4f) * d : d * (fast ? 3.2f : 2f); }
        if (state != EnemyBase.State.Airborne && stands) velocity.x = Mathf.MoveTowards(velocity.x, wish, 8f * dt);
        if (squat >= 0f) { squat += dt; velocity.x = 0f; if (squat > 1.25f) { squat = -1f; velocity = new Vector2(3f * facing, 11f); gunner.JumpLaunch(); } }
        // ---- in the air: launched, held, slammed, lying
        if (air == AirborneBody.AirState.Launched && airTime < 0.4f) { float u = airTime / 0.4f; at.y = from.y + 2f * (2f * u - u * u); }
        else if (air == AirborneBody.AirState.Launched && airTime < 0.9f && velocity.x == 0f && velocity.y == 0f) { SetAir(AirborneBody.AirState.Held); }
        else if (air == AirborneBody.AirState.Held) { if (airTime > 0.9f) { SetAir(AirborneBody.AirState.Launched); airTime = 1f; velocity = new Vector2(0f, -0.1f); } }
        else if (air == AirborneBody.AirState.Slammed) { velocity = Vector2.zero; at.y = Mathf.Max(ground, at.y - 18f * dt); if (at.y <= ground) SetAir(AirborneBody.AirState.Recover); }
        else if (air == AirborneBody.AirState.Recover) { velocity = Vector2.zero; if (airTime > 0.9f) { SetAir(AirborneBody.AirState.None); Set(EnemyBase.State.Chase); } }
        else if (!dead)
        {
            at.x += velocity.x * dt; ground = Floor(at.x); if (air == AirborneBody.AirState.Launched) velocity.x = Mathf.MoveTowards(velocity.x, 0f, 6f * dt);
            if (at.y > ground + 0.12f || velocity.y > 0f) { velocity.y = Mathf.Max(-25f, velocity.y - 35f * dt); at.y = Mathf.Max(ground, at.y + velocity.y * dt); }
            else { at.y = ground; velocity.y = 0f; }
            if (at.y <= ground && velocity.y <= 0f) { velocity.y = 0f; if (air == AirborneBody.AirState.Launched) SetAir(AirborneBody.AirState.Recover); }
        }
        at.x = Mathf.Clamp(at.x, -12f, 16f); transform.position = new Vector3(at.x, at.y, 0f);
        gunner.SetAim(facing > 0 ? aim : 180f - aim); gunner.Show(state, facing, state == EnemyBase.State.Stunned, air); help = state + "   aim " + Mathf.Sign(aim) * (int)Mathf.Abs(aim);
        if (rivet != null) rivet.position = rivetTime < 0.8f ? rivet.position + rivetWay * (14f * dt) : new Vector3(0f, -50f, 0f);
    }

    void OnGUI()
    {
        GUI.Label(new Rect(12f, 8f, 1400f, 24f), "A/D walk (Shift fast)   1 wait  2 old job  3 look  4 check gun   5 notice  6 lose   then: A/D step, W/S aim, T turn, Space fire   Y jump");
        GUI.Label(new Rect(12f, 28f, 1400f, 24f), "Z front  X back  V heavy  C stun  G breakout   U launch  J air hit  K knock away  L slam   B N M deaths   Tab slow motion        " + help + "  >  " + (gunner != null ? gunner.Clip : ""));
    }
}
