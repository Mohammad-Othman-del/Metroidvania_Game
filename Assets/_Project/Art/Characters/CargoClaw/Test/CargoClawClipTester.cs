using Metroidvania.Enemies;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying the Cargo Claw's clips. It is not the enemy: it fakes the states and the movement that the timing table asks for,
/// and hands them to the real CargoClawAnimator, the same way the network does. There is a rail, a floor, a crate, and a stand-in for Spark and one for Forge.
/// A / D or arrows roll (Left Shift: fast), 1 wait, 2 its old job (it stops above the crate), 3 check its fingers, 4 notice, 5 lose the player.
/// G hunts Spark, H hunts Forge: the whole grab. T: the same, but the player steps away (a miss). Space: grab whatever is underneath.
/// R lets go of the player. Z hit from the left, X from the right, C from below, V stun. B cables cut, N broken apart. Any key after a death brings it back. Tab is slow motion.
/// </summary>
[DefaultExecutionOrder(200)]        // after the claw has moved, so the caught player hangs exactly in it
public class CargoClawClipTester : MonoBehaviour
{
    public CargoClawAnimator claw;
    public Transform followCamera, spark, forge, crate, rail;
    [Range(4f, 8f)] public float ceiling = 5f;
    [Tooltip("The same numbers as in your EnemyData.")]
    public float patrolSpeed = 1.2f, chaseSpeed = 3f, warning = 1f, stuck = 1.5f;

    EnemyBase.State state = EnemyBase.State.Patrol; float time, speed, sparkHome = -3f, forgeHome = 3f, sparkFall, forgeFall, away; int side = 1; bool dodge, stun, landed, heard, work; Transform prey; CargoClawAnimator.Caught caught; string help = "";
    const string Keys = "12345ghtrzxcvbn ";

    void Set(EnemyBase.State s) { state = s; time = 0f; }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f || claw == null) return;
        int d = 0; bool fast = false, slow = false; string key = "";
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++; if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--; fast = k.leftShiftKey.isPressed; slow = k.tabKey.wasPressedThisFrame;
            var keys = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.gKey, k.hKey, k.tKey, k.rKey, k.zKey, k.xKey, k.cKey, k.vKey, k.bKey, k.nKey, k.spaceKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) key = Keys.Substring(i, 1);
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++; if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--; fast = Input.GetKey(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab);
        var codes = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.G, KeyCode.H, KeyCode.T, KeyCode.R, KeyCode.Z, KeyCode.X, KeyCode.C, KeyCode.V, KeyCode.B, KeyCode.N, KeyCode.Space };
        for (int i = 0; i < codes.Length; i++) if (Input.GetKeyDown(codes[i])) key = Keys.Substring(i, 1);
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(dt, d, fast, key);
        if (followCamera != null) followCamera.position = new Vector3(0f, ceiling * 0.5f, -5.5f - ceiling * 1.35f);
    }

    void Step(float dt, int d, bool fast, string key)
    {
        if (!heard) { heard = true; claw.ReachedFloor += p => landed = true; }
        time += dt; float x = transform.position.x, wish = 0f; bool dead = state == EnemyBase.State.Dead, free = !claw.IsBusy && (state == EnemyBase.State.Patrol || state == EnemyBase.State.Chase || state == EnemyBase.State.Notice);
        if (dead) { if (key != "" && time > 3f) { Set(EnemyBase.State.Patrol); stun = false; prey = null; } key = ""; }
        switch (key)
        {
            case "1": work = false; claw.SetCalm(CargoClawAnimator.Calm.Wait); break;
            case "2": if (free) { work = true; prey = null; if (state != EnemyBase.State.Patrol) Set(EnemyBase.State.Patrol); } break;
            case "3": claw.Check(); break;
            case "4": if (free && state == EnemyBase.State.Patrol) { work = false; Set(EnemyBase.State.Notice); } break;
            case "5": if (free) { prey = null; if (state != EnemyBase.State.Patrol) Set(EnemyBase.State.Patrol); } break;
            case "g": case "h": case "t": if (free) { work = false; dodge = key == "t"; prey = key == "h" ? forge : key == "g" ? spark : Mathf.Abs(spark.position.x - x) < Mathf.Abs(forge.position.x - x) ? spark : forge; if (state == EnemyBase.State.Patrol) Set(EnemyBase.State.Notice); } break;
            case " ": if (free) { work = false; dodge = false; prey = null; Set(EnemyBase.State.Telegraph); } break;
            case "r": if (caught != CargoClawAnimator.Caught.None) { caught = CargoClawAnimator.Caught.None; Set(EnemyBase.State.Recover); } break;
            case "z": case "x": case "c":
                claw.Hit(key == "c" ? Vector2.up : key == "z" ? Vector2.right : new Vector2(-1f, 0f)); if (free) Set(EnemyBase.State.Stagger); break;
            case "v": if (free) { stun = true; Set(EnemyBase.State.Stunned); } break;
            case "b": case "n": claw.SetDeath(key == "b" ? CargoClawAnimator.Death.CutCables : CargoClawAnimator.Death.BreakApart); caught = CargoClawAnimator.Caught.None; Set(EnemyBase.State.Dead); break;
        }
        if (work && free && state == EnemyBase.State.Patrol && crate != null) { float to = crate.position.x - x; wish = Mathf.Clamp(to * 2.5f, -patrolSpeed, patrolSpeed); if (Mathf.Abs(to) < 0.02f && Mathf.Abs(speed) < 0.1f) { wish = 0f; speed = 0f; x = crate.position.x; claw.SetCalm(CargoClawAnimator.Calm.Cargo); } if (claw.Clip == "Idle_Cargo") wish = 0f; if (d != 0) work = false; }
        if (!work) claw.SetCalm(CargoClawAnimator.Calm.Wait);

        // ---- the states, one after the other
        switch (state)
        {
            case EnemyBase.State.Patrol: if (d != 0) wish = d * (fast ? chaseSpeed : patrolSpeed); break;
            case EnemyBase.State.Notice: if (time > 0.5f) Set(EnemyBase.State.Chase); break;
            case EnemyBase.State.Chase:
                if (prey != null) { float to = prey.position.x - x; wish = Mathf.Sign(to) * Mathf.Min(chaseSpeed, Mathf.Sqrt(8f * Mathf.Abs(to))); if (Mathf.Abs(to) < 0.04f) { speed = wish = 0f; x = prey.position.x; Set(EnemyBase.State.Telegraph); } }
                else if (d != 0) wish = d * chaseSpeed; break;
            case EnemyBase.State.Stagger: if (time > 0.25f) Set(EnemyBase.State.Chase); break;
            case EnemyBase.State.Stunned: if (time > 2f) { stun = false; Set(EnemyBase.State.Chase); } break;
            case EnemyBase.State.Telegraph: speed = 0f; if (time > warning) { landed = false; Set(EnemyBase.State.Attack); } break;
            case EnemyBase.State.Attack:
                if (caught == CargoClawAnimator.Caught.None && !landed) { TryCatch(spark, CargoClawAnimator.Caught.Spark, x); TryCatch(forge, CargoClawAnimator.Caught.Forge, x); }
                if (landed) Set(EnemyBase.State.Recover); break;
            case EnemyBase.State.Recover: if (time > (claw.Now == CargoClawAnimator.Stage.Release ? 0.5f : 0.4f + stuck)) { prey = null; Set(EnemyBase.State.Patrol); } break;
        }
        if (d != 0 && prey != null && state == EnemyBase.State.Chase) prey = null;
        if (claw.IsBusy) { wish = 0f; if (state != EnemyBase.State.Patrol) speed = 0f; }
        speed = Mathf.MoveTowards(speed, wish, (state == EnemyBase.State.Chase ? 6f : 4f) * dt); x = Mathf.Clamp(x + speed * dt, -7f, 7f); if (Mathf.Abs(x) >= 7f) speed = 0f; if (speed != 0f) side = speed > 0f ? 1 : -1; else if (prey != null && Mathf.Abs(prey.position.x - x) > 0.1f) side = prey.position.x > x ? 1 : -1;
        transform.position = new Vector3(x, ceiling, 0f); if (rail != null) rail.position = new Vector3(0f, ceiling, 0f);

        claw.SetSide(side); claw.SetCaught(caught, 1); claw.Show(state, stun);
        away = Mathf.MoveTowards(away, dodge && (state == EnemyBase.State.Telegraph && time > 0.45f || state == EnemyBase.State.Attack || state == EnemyBase.State.Recover) ? 1.6f : 0f, 5f * dt);
        help = state + "   hoist " + claw.Hoist.ToString("0.00") + (claw.Holding != CargoClawAnimator.Caught.None ? "   holds " + claw.Holding : "");
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f || claw == null) return;
        Player(spark, CargoClawAnimator.Caught.Spark, sparkHome, ref sparkFall, dt); Player(forge, CargoClawAnimator.Caught.Forge, forgeHome, ref forgeFall, dt);
    }

    /// <summary>What your code decides in the game: the player is under the open claw when it comes down.</summary>
    void TryCatch(Transform who, CargoClawAnimator.Caught name_, float x) { if (who != null && caught == CargoClawAnimator.Caught.None && Mathf.Abs(who.position.x - x) < 0.45f && claw.Grab.position.y < who.position.y + CargoClawAnimator.CatchHeight(name_) + 0.15f) caught = name_; }

    /// <summary>The stand-in hangs in the claw, or falls down and stands where it is.</summary>
    void Player(Transform who, CargoClawAnimator.Caught name_, float home, ref float fall, float dt)
    {
        if (who == null) return; Vector3 at = who.position; float lean;
        if (claw.Holding == name_ && (caught == name_ || claw.Clip == "Grab_Release" && claw.ClipTime < 0.15f)) { fall = 0f; Vector3 to = claw.PlayerPoint(name_, 1, out lean); float k = claw.Now == CargoClawAnimator.Stage.Catch ? 1f - Mathf.Exp(-18f * dt) : 1f; at += (to - at) * k; at.y = Mathf.Max(0f, at.y); who.position = at; who.rotation = Quaternion.AngleAxis(claw.Now == CargoClawAnimator.Stage.Catch ? 0f : lean, new Vector3(0f, 0f, 1f)); return; }
        fall += 25f * dt; at.y = Mathf.Max(0f, at.y - fall * dt); if (at.y <= 0f) fall = 0f; float wish = home + (prey == who ? away : 0f); if (!claw.IsBusy || prey == who) at.x = Mathf.MoveTowards(at.x, wish, 5f * dt); at.z = 0f; who.position = at; who.rotation = Quaternion.identity;
    }

    void OnGUI()
    {
        GUI.Label(new Rect(12f, 8f, 1400f, 24f), "A/D roll (Shift fast)   1 wait  2 old job  3 check fingers  4 notice  5 lose   G grab Spark  H grab Forge  T he steps away (miss)  Space grab here  R let go");
        GUI.Label(new Rect(12f, 28f, 1400f, 24f), "Z hit from left  X from right  C from below  V stun   B cables cut  N broken apart   Tab slow motion        " + help + "  >  " + (claw != null ? claw.Clip : ""));
        GUI.Label(new Rect(12f, 52f, 160f, 24f), "Ceiling " + ceiling.ToString("0.0") + " m"); if (claw == null || !claw.IsBusy) ceiling = GUI.HorizontalSlider(new Rect(120f, 57f, 260f, 20f), ceiling, 4f, 8f); else GUI.HorizontalSlider(new Rect(120f, 57f, 260f, 20f), ceiling, 4f, 8f);
    }
}
