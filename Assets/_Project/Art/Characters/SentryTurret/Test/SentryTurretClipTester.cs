using System;
using Metroidvania.Enemies;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying the Sentry Turret's clips. It is not the enemy: it fakes the states, the aim and the shots that the timing table asks for,
/// and hands them to the real SentryTurretAnimator, the same way the network does. The mouse is the player.
/// Q left wall, W right wall, E ceiling, R all three. 1 guard, 2 rest, 3 its old job, 4 self check. 5 spots the player, 6 loses them.
/// Space burst. Z hit from the front, X from behind, C from below, V heavy. B stun (hits work then too), N breakout. J, K, L the three deaths. Any key after a death brings it back. Tab is slow motion.
/// </summary>
public class SentryTurretClipTester : MonoBehaviour
{
    [Serializable] public class One { public SentryTurretAnimator turret; public SentryTurretAnimator.Mount mount; [NonSerialized] public EnemyBase.State state; [NonSerialized] public float time, aim; [NonSerialized] public int shots; [NonSerialized] public bool ready; }
    public One[] turrets = new One[0];
    int chosen = 3; Vector2 steam; float steamTime;
    const string Keys = "qwer123456 zxcvbnjkl";

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
        bool slow = false; string key = ""; Vector2 mouse = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            slow = k.tabKey.wasPressedThisFrame;
            var keys = new[] { k.qKey, k.wKey, k.eKey, k.rKey, k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.spaceKey, k.zKey, k.xKey, k.cKey, k.vKey, k.bKey, k.nKey, k.jKey, k.kKey, k.lKey };
            for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) key = Keys.Substring(i, 1);
        }
        if (Mouse.current != null) mouse = Mouse.current.position.ReadValue();
#else
        slow = Input.GetKeyDown(KeyCode.Tab); mouse = Input.mousePosition;
        var codes = new[] { KeyCode.Q, KeyCode.W, KeyCode.E, KeyCode.R, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Space, KeyCode.Z, KeyCode.X, KeyCode.C, KeyCode.V, KeyCode.B, KeyCode.N, KeyCode.J, KeyCode.K, KeyCode.L };
        for (int i = 0; i < codes.Length; i++) if (Input.GetKeyDown(codes[i])) key = Keys.Substring(i, 1);
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(dt, key, Target(mouse));
    }

    Vector2 Target(Vector2 mouse)
    {
        Camera cam = Camera.main; if (cam == null) return new Vector2(0f, 1f);
        Ray ray = cam.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f)); float t = Mathf.Abs(ray.direction.z) > 1e-4f ? -ray.origin.z / ray.direction.z : 0f; Vector3 p = ray.origin + ray.direction * t; return new Vector2(p.x, p.y);
    }

    void Step(float dt, string key, Vector2 player)
    {
        int pick = key == "" ? -1 : "qwer".IndexOf(key, StringComparison.Ordinal); if (pick >= 0) { chosen = pick; key = ""; }
        for (int i = 0; i < turrets.Length; i++) if (turrets[i].turret != null) StepOne(turrets[i], dt, chosen == 3 || chosen == i ? key : "", player);
    }

    static void Set(One o, EnemyBase.State s) { o.state = s; o.time = 0f; o.shots = 0; }

    void StepOne(One o, float dt, string key, Vector2 player)
    {
        SentryTurretAnimator t = o.turret; if (!o.ready) { o.ready = true; o.aim = o.mount == SentryTurretAnimator.Mount.RightWall ? 180f : o.mount == SentryTurretAnimator.Mount.Ceiling ? -60f : 0f; t.SetAim(o.aim); t.SetMount(o.mount); }
        o.time += dt; bool dead = o.state == EnemyBase.State.Dead, free = o.state == EnemyBase.State.Patrol || o.state == EnemyBase.State.Notice || o.state == EnemyBase.State.Chase, calm = o.state == EnemyBase.State.Patrol;
        if (dead) { if (key != "" && o.time > 2f) Set(o, EnemyBase.State.Patrol); key = ""; }
        switch (key)
        {
            case "1": case "2": case "3": t.SetCalm(key == "1" ? SentryTurretAnimator.Calm.Guard : key == "2" ? SentryTurretAnimator.Calm.Rest : SentryTurretAnimator.Calm.ScanCargo); if (free) Set(o, EnemyBase.State.Patrol); break;
            case "4": if (calm) t.SelfCheck(); break;
            case "5": if (calm) Set(o, EnemyBase.State.Notice); break;
            case "6": if (o.state == EnemyBase.State.Chase) Set(o, EnemyBase.State.Patrol); break;
            case " ": if (calm) Set(o, EnemyBase.State.Notice); else if (o.state == EnemyBase.State.Chase && !t.IsTurning) Set(o, EnemyBase.State.Telegraph); break;
            case "z": case "x": case "c": case "v":
                float r = t.ShownAngle * Mathf.PI / 180f; Vector2 d = new Vector2(Mathf.Cos(r), Mathf.Sin(r)); t.Hit(key == "c" ? new Vector2(0f, 1f) : key == "x" ? d : new Vector2(-d.x, Mathf.Min(0.5f, -d.y)), key == "v");
                if (o.state != EnemyBase.State.Telegraph && o.state != EnemyBase.State.Attack && o.state != EnemyBase.State.Stunned && o.state != SentryTurretAnimator.BreakoutState) Set(o, EnemyBase.State.Stagger); break;
            case "b": Set(o, EnemyBase.State.Stunned); break;
            case "n": Set(o, SentryTurretAnimator.BreakoutState); break;
            case "j": case "k": case "l": t.SetDeath(key == "j" ? SentryTurretAnimator.Death.HeadCut : key == "k" ? SentryTurretAnimator.Death.TornOff : SentryTurretAnimator.Death.Quick); Set(o, EnemyBase.State.Dead); break;
        }
        // ---- the states, one after the other
        if (o.state == EnemyBase.State.Notice && o.time > 0.55f) Set(o, EnemyBase.State.Chase);
        if (o.state == EnemyBase.State.Stagger && o.time > 0.25f) Set(o, EnemyBase.State.Chase);
        if (o.state == EnemyBase.State.Stunned && o.time > 2f) Set(o, EnemyBase.State.Chase);
        if (o.state == SentryTurretAnimator.BreakoutState && o.time > 0.85f) Set(o, EnemyBase.State.Chase);
        if (o.state == EnemyBase.State.Recover && o.time > 1.4f) Set(o, EnemyBase.State.Chase);
        if (o.state == EnemyBase.State.Telegraph && o.time > 0.6f) Set(o, EnemyBase.State.Attack);
        // ---- the aim: 110 degrees a second, locked for the last quarter second of the warning
        bool locked = o.state == EnemyBase.State.Attack || o.state == EnemyBase.State.Stunned || o.state == EnemyBase.State.Dead || o.state == EnemyBase.State.Telegraph && o.time > 0.35f;
        if (!locked) { float to = t.AngleTo(player); if (o.mount != SentryTurretAnimator.Mount.Ceiling || o.state == EnemyBase.State.Telegraph) to = t.ClampAim(to); o.aim += Mathf.Clamp(Mathf.Repeat(to - o.aim + 180f, 360f) - 180f, -110f * dt, 110f * dt); }
        t.SetAim(o.aim); t.Show(o.state, o.state == EnemyBase.State.Stunned);
        if (o.state == EnemyBase.State.Attack) { if (o.shots < 3 && o.time >= o.shots * 0.25f) { o.shots++; t.Shot(); Vector2 from = t.ShotPoint(o.aim); float a = o.aim * Mathf.PI / 180f; Debug.DrawLine(new Vector3(from.x, from.y, 0f), new Vector3(from.x + 16f * Mathf.Cos(a), from.y + 16f * Mathf.Sin(a), 0f), Color.white, 0.25f); } else if (o.time > 0.75f) Set(o, EnemyBase.State.Recover); }
    }

    void OnGUI()
    {
        string now = ""; foreach (One o in turrets) if (o.turret != null) now += "   " + o.mount + ": " + o.turret.Clip;
        GUI.Label(new Rect(12f, 8f, 1200f, 24f), "The mouse is the player.   Q left wall  W right wall  E ceiling  R all     1 guard  2 rest  3 old job  4 self check     5 spot  6 lose     Space burst");
        GUI.Label(new Rect(12f, 28f, 1200f, 24f), "Z front  X back  C below  V heavy hit     B stun  N breakout     J K L deaths     Tab slow motion        " + now);
    }
}
