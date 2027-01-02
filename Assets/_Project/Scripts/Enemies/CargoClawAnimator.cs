using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// Shows the Cargo Claw: its rail, its cables, its one attack (the grab), hits, stun and both deaths.
///
/// Put it on the model. Put the model directly under the enemy prefab (next to "Visual", not inside it), at the height of the ceiling. Your code moves the whole enemy along the rail.
/// It follows the enemy by itself: state, movement along the rail, and hits. The only thing you have to pass is who is caught: SetCaught(...), on every machine.
/// Without an EnemyBase above it (the test scene) you drive it with Show(...).
///
/// It only shows. It never moves the game object, never decides who is caught and never does damage.
/// On top of the clips it does this: raises and lowers the claw to the real floor, swings it on its cables, turns wheels, drum and sheave, keeps the pistons joined, puts the ring on the floor.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(100)]        // after the enemy has moved this frame
[DisallowMultipleComponent]
public class CargoClawAnimator : MonoBehaviour
{
    public enum Caught { None, Spark, Forge }
    /// <summary>The two deaths: Spark's sword or Forge's fists.</summary>
    public enum Death { CutCables, BreakApart }
    /// <summary>What it does while it stands still and is calm: just hang there, or its old job.</summary>
    public enum Calm { Wait, Cargo }
    /// <summary>Where it is in its attack.</summary>
    public enum Stage { Free, Windup, Drop, Catch, Lift, Hold, Release, Miss, Stuck, Return, Dead }

    [Header("Hoist (metres, metres per second)")]
    [Tooltip("How high it hangs while it rolls: 0 = as in the model, 0.6 = pulled up all the way.")]
    [SerializeField, Range(-3f, 0.5f)] float travelHoist = 0f;
    [Tooltip("In low rooms it pulls itself up until the middle of the claw is this high above the floor (at most 0.48 up).")]
    [SerializeField] float keepAbove = 2.58f;
    [SerializeField] float dropSpeed = 12f;
    [SerializeField] float dropAcceleration = 24f;
    [SerializeField] float riseSpeed = 5f;
    [Tooltip("How far the feet of the caught player hang above the floor.")]
    [SerializeField] float liftHeight = 0.4f;
    [Tooltip("Your warning time (EnemyData: Telegraph Time). The wind-up is fitted to it.")]
    [SerializeField, Min(0.6f)] float warningTime = 1f;

    [Header("Swing")]
    [Tooltip("How much it swings when the trolley starts and stops. 1 = as real cables would.")]
    [SerializeField, Range(0f, 1f)] float swing = 0.55f;

    [Header("Looks")]
    [Tooltip("Show the ring and the light on the floor during the warning and the drop. They need purple materials: this attack cannot be blocked.")]
    [SerializeField] bool showTarget = true;
    [Tooltip("Hide the claw on the frame it explodes. The trolley stays on the rail as a wreck. The claw comes back when the enemy respawns.")]
    [SerializeField] bool hideWhenExploded = true;
    [Tooltip("Optional: the crate of its old job, 1 m wide, standing on the floor below. It is carried and set down again.")]
    [SerializeField] Transform crate;
    [Tooltip("Turn the front of the claw to the camera of a side view that looks along +Z.")]
    [SerializeField] bool faceTheCamera = true;
    [Tooltip("The layers of the floor (Default, Ground, OneWayPlatform).")]
    [SerializeField] LayerMask floorLayers = 1 | 1 << 6 | 1 << 7;

    // ------------------------------------------------------------------ what it tells you

    /// <summary>The claw has hit the floor without a player: the point on the floor.</summary>
    public event Action<Vector3> ReachedFloor;
    /// <summary>The fingers have closed round the player.</summary>
    public event Action<Caught, Vector3> PlayerCaught;
    /// <summary>The fingers press in, once per squeeze: the moment for your damage.</summary>
    public event Action<Caught, Vector3> Crush;
    /// <summary>The fingers let go: the player falls from here on.</summary>
    public event Action<Caught, Vector3> PlayerReleased;
    /// <summary>Put the explosion here, now.</summary>
    public event Action<Vector3> ExplodeNow;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    public Stage Now { get; private set; }
    public Caught Holding { get; private set; }
    public bool HasExploded { get; private set; }
    /// <summary>The centre of the closed claw. The caught player hangs from it: see PlayerPoint.</summary>
    public Transform Grab { get; private set; }
    /// <summary>How far the claw is up (+) or down (-) from its place in the model. This is the number to send to the partner's screen: see SetHoist.</summary>
    public float Hoist { get { return hoist; } }
    /// <summary>It is attacking, holding someone or on its way back up: do not move it along the rail and do not start another attack.</summary>
    public bool IsBusy { get { return Now != Stage.Free; } }
    /// <summary>1 = normal, 0 = out: the red chip light. It dims in a stun and goes out when it dies.</summary>
    public float LightLevel { get { return light_; } }

    /// <summary>Where the pivot of the caught player belongs now (the point between the feet when standing), and how far the player leans (degrees, turn round Z). facing: 1 = the player looks right.</summary>
    public Vector3 PlayerPoint(Caught who, int facing, out float lean)
    {
        Vector3 up = claw.up; lean = Mathf.Atan2(-up.x, up.y) * Deg; Vector2 h = Hang(who); return Grab.position + up * h.y + new Vector3(up.y, -up.x, 0f) * (h.x * (facing >= 0 ? 1f : -1f));
    }
    /// <summary>How high the middle of the claw is above the floor when it closes round a standing player.</summary>
    public static float CatchHeight(Caught who) { return -Hang(who).y; }
    /// <summary>The player's pivot seen from Grab: (forward, up) in metres.</summary>
    static Vector2 Hang(Caught who) { return who == Caught.Forge ? new Vector2(0.04f, -1.7f) : new Vector2(-0.07f, -1.44f); }

    // ------------------------------------------------------------------ calls

    /// <summary>Who is caught, and which way that player looks (1 = right). Call it on every machine as soon as you know it, also with None when the player gets free.</summary>
    public void SetCaught(Caught who, int playerFacing = 1) { if (who != Caught.None && who != caught) caughtFacing = playerFacing >= 0 ? 1 : -1; caught = who; }
    /// <summary>For the partner's screen: the Hoist of the host, as often as it arrives. Without it, it is worked out here from the same states.</summary>
    public void SetHoist(float value) { hoistSent = value; hoistAge = 0f; }
    /// <summary>The speed along the rail, right = +. Only needed when the game object itself does not move.</summary>
    public void SetRailSpeed(float speed) { railGiven = speed; railAge = 0f; }
    /// <summary>What it does while it stands still and is calm.</summary>
    public void SetCalm(Calm what) { calm = what; }
    /// <summary>It opens and closes its fingers once and turns round. Only while it hangs still.</summary>
    public void Check() { if (Clip == "Idle") Play("Idle_Check"); }
    /// <summary>Which death to show next. Call it before or in the same frame as it dies. If you do not: BreakApart when Forge kills it, otherwise CutCables.</summary>
    public void SetDeath(Death how) { death = how; }
    /// <summary>A hit. push = the way it is pushed, in the world: sideways or up. The script hears hits by itself; this is for the test scene.</summary>
    public void Hit(Vector2 push) { hit = push.y > 0.6f && push.y > Mathf.Abs(push.x) ? 3 : push.x >= 0f ? 1 : 2; }

    // The attack by hand. You only need these if you do not use the states of EnemyBase for it.
    /// <summary>The warning: stops, pulls up, opens wide.</summary>
    public void Warn() { if (Now == Stage.Free) { Set(Stage.Windup); Play("Grab_Windup"); rate = 1f / warningTime; } }
    /// <summary>Straight down. When it reaches the floor without SetCaught, it is a miss by itself.</summary>
    public void Drop() { if (Now == Stage.Windup || Now == Stage.Free) { Set(Stage.Drop); fallSpeed = 0f; Play("Drop"); } }
    /// <summary>It closes on nothing and gets stuck where it is.</summary>
    public void Miss() { if (Now == Stage.Drop) { mirror = WantedSide < 0; Set(Stage.Miss); Play("Miss"); } }
    /// <summary>It comes free and rises back to its rail.</summary>
    public void Return() { if (Now == Stage.Stuck || Now == Stage.Miss) { Set(Stage.Return); Play("Return"); } }
    /// <summary>It opens and drops the player.</summary>
    public void Release() { if (Now == Stage.Catch || Now == Stage.Lift || Now == Stage.Hold) { Set(Stage.Release); hoistFrom = hoist + lastExtra; carryOn = hoistPace; released = false; Play("Grab_Release"); } }

    /// <summary>Drives it without an EnemyBase: the same things that arrive over the network. Call it every frame.</summary>
    public void Show(EnemyBase.State state, bool stunned = false)
    {
        EnemyBase.State now = state; if (now == EnemyBase.State.TurnPause) now = EnemyBase.State.Patrol; if (now == EnemyBase.State.Airborne) now = EnemyBase.State.Chase; if (stunned && now != EnemyBase.State.Dead) now = EnemyBase.State.Stunned;
        int h = hit; hit = 0; if (now != mood) { EnemyBase.State before = mood; mood = now; if (Enter(before, now, h)) h = 0; }
        if (caught != Caught.None && (Now == Stage.Windup || Now == Stage.Drop || Now == Stage.Miss || Now == Stage.Stuck)) Catch(); else if (caught == Caught.None && (Now == Stage.Catch || Now == Stage.Lift || Now == Stage.Hold)) Release();
        if (h != 0) TakeHit(h);
    }

    // ------------------------------------------------------------------ following the enemy

    EnemyBase enemy; Health health; EnemyBase.State mood = EnemyBase.State.Patrol; Caught caught; int hit, caughtFacing = 1, crushes; Calm calm; Death? death; bool deathChosen, byForge, released, told, dying, dieNow, mirror, cut; Death how;
    float stageTime, holdTime, resting, light_ = 1f, clock, railGiven, railAge = 9f, sinceStill, floorY; bool floorKnown; Vector3 lastPosition;
    static readonly Vector3 Out = new Vector3(0f, 0f, 1f);

    void Awake()
    {
        enemy = GetComponentInParent<EnemyBase>(); if (enemy != null) { health = enemy.GetComponent<Health>(); if (transform.parent != enemy.transform) Debug.LogWarning("[CargoClawAnimator] Put the model directly under " + enemy.name + ", next to Visual. Inside Visual it is mirrored, squashed and switched off when the enemy dies.", this); }
        Prepare();
    }
    void OnEnable() { if (health != null) health.Damaged += OnDamaged; lastPosition = transform.position; if (Clip == null) Restore(); }
    void OnDisable() { if (health != null) health.Damaged -= OnDamaged; }

    void OnDamaged(DamageInfo info)
    {
        if (info.Source != null) byForge = info.Source.name.IndexOf("Forge", StringComparison.OrdinalIgnoreCase) >= 0;
        if (mood == EnemyBase.State.Dead) { if (dying && !deathChosen && dieNow && ClipTime < 0.1f) StartDeath(); return; }      // online the state can arrive before the hit that killed it
        Hit(info.Direction);
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
        float moved = transform.position.x - lastPosition.x; lastPosition = transform.position; if (Mathf.Abs(moved) > 2f) { moved = 0f; rail = 0f; }
        railAge += dt; hoistAge += dt; if (railAge < 0.2f) moved = railGiven * dt;
        if (enemy != null) Show(enemy.CurrentState, enemy.IsStunned);
        Tick(dt, moved);
    }

    void Set(Stage s) { Now = s; stageTime = 0f; told = false; }
    int WantedSide { get { return Mathf.Abs(rail) > 0.25f ? (rail > 0f ? 1 : -1) : enemy != null ? (enemy.Facing >= 0 ? 1 : -1) : side; } }
    int side = 1;
    /// <summary>The way it looks when it stands still, 1 = right. With an EnemyBase it takes its Facing.</summary>
    public void SetSide(int s) { side = s >= 0 ? 1 : -1; }

    /// <summary>A new state. Returns true if it already shows the hit that came with it.</summary>
    bool Enter(EnemyBase.State from, EnemyBase.State to, int h)
    {
        if (from == EnemyBase.State.Dead) { Restore(); if (to == EnemyBase.State.Patrol) return false; }
        if (to == EnemyBase.State.Dead) { Die(); return true; }
        switch (to)
        {
            case EnemyBase.State.Telegraph: if (Now == Stage.Return || Now == Stage.Release) Set(Stage.Free); Warn(); return false;
            case EnemyBase.State.Attack: Drop(); return false;
            case EnemyBase.State.Recover: if (Now == Stage.Catch || Now == Stage.Lift || Now == Stage.Hold) Release(); return false;
            case EnemyBase.State.Stunned: if (Now == Stage.Free || Now == Stage.Windup || Now == Stage.Return) { Set(Stage.Free); Play("Stun_Start"); } return true;
            case EnemyBase.State.Stagger: if (Now == Stage.Free) { Play(HitClip(h == 0 ? 1 : h)); return true; } return false;
        }
        // back to rolling: Patrol, Notice, Chase
        if (Now == Stage.Miss || Now == Stage.Stuck) { if (Now == Stage.Stuck) Return(); return false; }
        if (Now == Stage.Windup || Now == Stage.Drop) { Set(Stage.Free); Play("Idle"); }
        if (Now != Stage.Free) return false;
        if (from == EnemyBase.State.Stunned) Play("Stun_End");
        else if (from == EnemyBase.State.Stagger) { }                   // the hit ends by itself
        else if (from == EnemyBase.State.Patrol) Notice_();
        else if (to == EnemyBase.State.Patrol && (from == EnemyBase.State.Notice || from == EnemyBase.State.Chase)) Play("Lost");
        return false;
    }

    void Notice_() { mirror = WantedSide < 0; if (enemy != null) mirror = enemy.Facing < 0; else mirror = side < 0; Play(Clip == "Idle_Cargo" && ClipTime > 0.3f && ClipTime < 6.6f ? "Idle_Cargo_Interrupted" : "Notice"); }
    static string HitClip(int h) { return h == 3 ? "Hit_Below" : h == 2 ? "Hit_Right" : "Hit_Left"; }

    void TakeHit(int h)
    {
        if (Now == Stage.Dead) return;
        if (Now != Stage.Free) { rockTime = 0f; rock = h == 2 ? "Grab_Hold_Hit_B" : "Grab_Hold_Hit_A"; rockSize = Now == Stage.Hold || Now == Stage.Lift ? 1f : 0.6f; return; }       // it holds on: it only rocks
        if (mood == EnemyBase.State.Stunned) { if (Clip == "Stun_Start" && ClipTime < 0.1f) return; Play(h == 2 ? "Stun_Hit_B" : "Stun_Hit_A"); return; }
        if (mood != EnemyBase.State.Notice) Play(HitClip(h)); else { rockTime = 0f; rock = h == 2 ? "Grab_Hold_Hit_B" : "Grab_Hold_Hit_A"; rockSize = 0.6f; }
    }

    void Catch() { Holding = caught; mirror = caughtFacing < 0; Set(Stage.Catch); crushes = 0; holdTime = 0f; Play("Grab_Catch_" + Holding); }

    void Die()
    {
        how = death ?? (byForge ? Death.BreakApart : Death.CutCables); deathChosen = death != null; death = null; dying = true; dieNow = false;
        if (Now == Stage.Catch || Now == Stage.Lift || Now == Stage.Hold) Release();
        if (Now != Stage.Release) StartDeath();
    }
    void StartDeath()
    {
        if (!deathChosen) how = byForge ? Death.BreakApart : Death.CutCables; dieNow = true; bool lies = Now == Stage.Miss || Now == Stage.Stuck; Set(Stage.Dead); fallSpeed = 0f; hoistSpeed = hoistPace; cut = false; cutAt = hoist; foreach (Loose l in loose) l.off = false;
        if (how == Death.CutCables && lies) { cut = true; cutTime = 0f; Play("Death_CutCables_Crash"); } else Play(how == Death.CutCables ? "Death_CutCables_Start" : "Death_BreakApart");
    }

    void Explode()
    {
        if (HasExploded) return; HasExploded = true; Vector3 at = hub.position; if (hideWhenExploded) (how == Death.CutCables ? hoistBone : claw).localScale = new Vector3(0.0001f, 0.0001f, 0.0001f); ExplodeNow?.Invoke(at);
    }

    void Restore()
    {
        soon = null; HasExploded = dying = dieNow = deathChosen = byForge = cut = mirror = false; death = null; caught = Holding = Caught.None; Set(Stage.Free); hoistBone.localScale = claw.localScale = new Vector3(1f, 1f, 1f); foreach (Loose l in loose) l.off = false;
        light_ = 1f; angle = angleSpeed = tilt = tiltSpeed = rail = 0f; rockTime = 9f; carry = Carry.No; Clip = null; floorKnown = false; FindFloor(9f); hoist = hoistGoal = Travel(); hoistSpeed = 0f; Play("Idle");
    }

    /// <summary>One clip is over: what follows by itself.</summary>
    void Over()
    {
        switch (Now)
        {
            case Stage.Windup: Play("Drop"); rate = 0.5f; return;                        // holds the pose until the drop
            case Stage.Catch: Set(Stage.Lift); Play("Grab_Lift_" + Holding); return;
            case Stage.Lift: Set(Stage.Hold); holdTime = 0f; Play("Grab_Hold_" + Holding); return;
            case Stage.Miss: Set(Stage.Stuck); Play("Miss_Stuck"); if (mood != EnemyBase.State.Attack && mood != EnemyBase.State.Recover) Return(); return;
            case Stage.Release: Holding = Caught.None; if (dying) StartDeath(); else { Set(Stage.Free); Play("Lost"); } return;
            case Stage.Return: Set(Stage.Free); Play("Idle"); return;
            case Stage.Dead: if (Clip == "Death_CutCables_Start") Play("Death_CutCables_Fall"); else Explode(); return;
        }
        if (mood == EnemyBase.State.Stunned) { Play("Stun_Loop"); return; }
        if (Clip == "Move_Start") { Play(Mathf.Abs(rail) > FastFrom ? "Move_Fast" : "Move"); return; }
        if (Clip == "Notice" && mood != EnemyBase.State.Patrol) { Play("Move_Fast"); return; }
        if (Clip == "Idle_Cargo") resting = -1.5f;
        if (Mathf.Abs(rail) > 0.5f) { mirror = rail < 0f; Play(mood == EnemyBase.State.Chase || Mathf.Abs(rail) > FastFrom ? "Move_Fast" : "Move"); } else Play("Idle");
    }

    const float FastFrom = 1.9f;
    void Settle(float dt)
    {
        float v = Mathf.Abs(rail); bool alert = mood == EnemyBase.State.Chase || mood == EnemyBase.State.Notice; bool other = v > 0.4f && rail > 0f == mirror; sinceStill = v < 0.12f ? sinceStill + dt : 0f;
        switch (Clip)
        {
            case "Idle": case "Lost": case "Idle_Check": case "Idle_Cargo": case "Move_Stop":
                if (v > 0.25f && (Clip != "Move_Stop" || other || ClipTime > 0.3f) && (Clip != "Lost" || ClipTime > 0.35f)) { if (Clip == "Idle_Cargo" && ClipTime > 0.3f && ClipTime < 6.6f) { Play("Idle_Cargo_Interrupted"); return; } mirror = rail < 0f; Play(alert ? "Move_Fast" : "Move_Start"); return; }
                break;
            case "Move_Start": if (other) { mirror = rail < 0f; Play("Move_Start"); } else if (v < 0.12f && ClipTime > 0.15f) Play("Move_Stop"); return;
            case "Move": case "Move_Fast":
                if (other) { mirror = rail < 0f; Play(alert || v > FastFrom ? "Move_Fast" : "Move_Start"); return; }
                if (Clip == "Move_Fast") { rate = Mathf.Clamp(v / 3f, 0.6f, 1.3f); if (sinceStill > 0.05f && !alert) Play("Move_Stop"); else if (!alert && v < FastFrom * 0.8f && v > 0.25f) Play("Move"); return; }
                if (alert || v > FastFrom) Play("Move_Fast"); else if (slowing && v < 0.75f || sinceStill > 0.05f) Play("Move_Stop"); return;
        }
        if (Clip != "Idle" || alert) { if (Clip != "Idle") resting = Mathf.Min(resting, 0f); return; }
        resting += dt; if (calm == Calm.Cargo) { if (resting > 0.6f && floorKnown) { resting = 0f; Play("Idle_Cargo"); } } else if (resting > 8f) { resting = 0f; Play("Idle_Check"); }
    }

    // ==================================================================
    // From here on: how the poses are mixed and what the script adds to them. Nothing in it needs changing.
    // ==================================================================
    const float Frame = 1f / 60f, Deg = 57.29578f, Rest = 1.677f, GrabRest = 2.814f, Up = 0.6f, CargoClip = 1.386f, WheelRadius = 0.139f, DrumRadius = 0.15f, Gravity = 9.81f;
    Animator animator; Transform hoistBone, claw, spin, hub, swingBone, drum, sheave, target, beam, up1, up2, low1, low2; Transform[] wheels = new Transform[4], bone; int iHoist, iSwing, iTilt, iSpin, iU1, iU2, iL1, iL2; int[] arm = new int[3], finger = new int[3];
    Quaternion[] poseQ, oldQ, q, rest, rockA, rockB; Vector3[] poseP, oldP, p, restP, offR, offRSpeed, offP, offPSpeed; readonly Transform[] piston = new Transform[3], rod = new Transform[3]; static readonly string[] Side = { "L", "R", "B" };
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(); float blendTime = 1f, blendLength = 1f, lastDt = Frame, rate = 1f, rockTime = 9f, rockSize = 1f; string rock; bool inTick, poseMirror; float[] drumRest = new float[1];
    float hoist, hoistGoal, hoistSpeed, hoistSent, hoistAge = 9f, fallSpeed, cutAt, cutTime, rail, railWas, angle, angleSpeed, tilt, tiltSpeed, wheelTurn; bool slowing; Quaternion drumQ, sheaveQ; Quaternion[] wheelQ = new Quaternion[4]; Vector3 targetScale, beamScale;

    /// <summary>A part that has broken off: it flies, falls, lands and lies on whatever floor is there.</summary>
    sealed class Loose { public int side; public float at, spin, lie; public Vector3 speed; public bool off, landed; public float time, hit, hitAngle, endAngle; public Vector3 from; public Quaternion turn; }
    readonly Loose[] loose = { new Loose { side = 0, at = 0.15f, speed = new Vector3(1.15f, 1.2f, 0.25f), spin = 112f, lie = 97f }, new Loose { side = 1, at = 0.55f, speed = new Vector3(-1f, 0.7f, 0.3f), spin = -118f, lie = -97f } };

    static readonly Dictionary<string, float[]> Touch = new Dictionary<string, float[]>
    {
        { "Finger", new[] { 0.119f, 0.053f, 0.081f, -0.057f, -0.681f, -0.159f, -0.149f, 0.031f, -0.031f, -0.111f, -0.399f, 0.084f, 0.111f, -0.399f, 0.084f, 0.077f, -0.602f, -0.212f, 0.130f, 0.018f, -0.068f, -0.119f, 0.011f, 0.111f, 0.057f, -0.679f, -0.148f, -0.070f, -0.606f, -0.218f, -0.119f, 0.072f, 0.019f, 0.119f, 0.072f, -0.019f, -0.119f, 0.019f, -0.072f, 0.119f, -0.030f, 0.112f, 0.060f, -0.663f, -0.199f, 0.151f, 0.028f, 0.007f, -0.119f, 0.065f, -0.038f, -0.060f, -0.663f, -0.199f, -0.119f, 0.053f, 0.081f, -0.080f, -0.546f, -0.018f, 0.080f, -0.546f, -0.018f, 0.119f, 0.023f, 0.107f } },
        { "Arm", new[] { 0.086f, 0.042f, 0.029f, -0.086f, -0.234f, 0.353f, -0.091f, 0.000f, -0.046f, 0.091f, -0.206f, 0.362f, 0.086f, -0.042f, -0.029f, -0.086f, -0.140f, 0.342f, 0.086f, -0.251f, 0.284f, -0.086f, 0.048f, 0.018f, 0.086f, 0.024f, -0.045f, -0.086f, -0.244f, 0.270f, 0.086f, -0.140f, 0.342f, -0.086f, 0.042f, -0.029f, 0.086f, -0.244f, 0.342f, -0.086f, -0.177f, 0.367f, -0.086f, -0.042f, -0.029f, 0.086f, 0.051f, -0.006f, -0.086f, -0.255f, 0.314f, 0.086f, -0.012f, -0.050f, 0.086f, -0.177f, 0.367f, -0.086f, 0.024f, -0.045f, -0.086f, -0.012f, -0.050f, -0.086f, -0.207f, 0.367f } },
        { "Claw_Spin", new[] { -0.125f, -0.004f, 0.205f, 0.119f, -0.466f, -0.297f, 0.198f, -0.466f, 0.251f, -0.317f, -0.466f, 0.046f, 0.358f, -0.099f, 0.089f, -0.102f, -0.099f, -0.355f, -0.363f, -0.108f, 0.092f, -0.211f, -0.436f, 0.258f, 0.253f, -0.106f, 0.271f, -0.119f, -0.466f, -0.297f, 0.102f, -0.108f, -0.360f, 0.317f, -0.466f, 0.046f, -0.261f, -0.108f, 0.268f, 0.116f, 0.002f, -0.200f, -0.068f, -0.543f, 0.118f, -0.231f, 0.002f, -0.000f, 0.116f, 0.002f, 0.200f, 0.068f, -0.543f, -0.118f, -0.116f, 0.002f, -0.200f, 0.231f, 0.002f, 0.000f, -0.068f, -0.543f, -0.118f, -0.176f, -0.486f, 0.239f, 0.068f, -0.543f, 0.118f, 0.136f, -0.543f, 0.000f } },
        { "Claw_Tilt", new[] { -0.019f, 0.065f, 0.108f, 0.051f, -0.267f, -0.191f, 0.000f, -0.267f, 0.198f, -0.191f, -0.267f, -0.051f, 0.191f, -0.267f, 0.051f, -0.017f, 0.059f, -0.114f, -0.171f, -0.267f, 0.099f, 0.171f, -0.267f, -0.099f } },
        { "Hoist", new[] { -0.178f, 0.052f, 0.079f, 0.183f, -0.043f, -0.079f, -0.109f, -0.128f, -0.079f, 0.178f, 0.047f, 0.084f, 0.100f, -0.132f, 0.079f, -0.178f, 0.047f, -0.084f, -0.109f, -0.128f, 0.079f, 0.178f, 0.052f, -0.079f } },
        { "Sheave", new[] { -0.051f, 0.157f, 0.054f, 0.051f, -0.157f, -0.054f, -0.161f, -0.034f, -0.054f, 0.151f, 0.067f, -0.054f, 0.146f, -0.065f, 0.059f, -0.080f, -0.139f, 0.059f, -0.050f, 0.152f, -0.059f, -0.161f, 0.034f, 0.054f, 0.110f, 0.123f, 0.054f, 0.051f, -0.157f, 0.054f } }
    };
    struct Feeler { public Transform t; public Vector3 p; public int part; }
    readonly List<Feeler> feelers = new List<Feeler>();

    Transform Bone(string n) { Transform t = Find(transform, n); if (t == null) throw new Exception("CargoClawAnimator: no bone called " + n + " under " + name); return t; }
    static Transform Find(Transform t, string n) { if (t.name == n) return t; for (int i = 0; i < t.childCount; i++) { Transform f = Find(t.GetChild(i), n); if (f != null) return f; } return null; }

    void Prepare()
    {
        animator = GetComponent<Animator>(); animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = false;       // evaluated by hand, so the order is always clip, blend, extras
        if (animator.runtimeAnimatorController == null) throw new Exception("CargoClawAnimator: no controller on the Animator. Build it with Tools > Cargo Claw > 1. Build clip controller, and assign it.");
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;
        Behaviour old = GetComponent("CargoClawPistons") as Behaviour; if (old != null) old.enabled = false;                       // this script joins them itself, and lets them tear when it breaks
        var names = new List<string> { "Swing", "Hoist", "Claw_Tilt", "Claw_Spin", "Cable_Up_A", "Cable_Up_B", "Cable_Low_A", "Cable_Low_B" }; foreach (string s in Side) { names.Add("Arm_" + s); names.Add("Finger_" + s); }
        int n = names.Count; bone = new Transform[n]; for (int i = 0; i < n; i++) bone[i] = Bone(names[i]);
        iSwing = 0; iHoist = 1; iTilt = 2; iSpin = 3; iU1 = 4; iU2 = 5; iL1 = 6; iL2 = 7; for (int s = 0; s < 3; s++) { arm[s] = 8 + 2 * s; finger[s] = 9 + 2 * s; piston[s] = Bone("Piston_" + Side[s]); rod[s] = Bone("Rod_" + Side[s]); }
        swingBone = bone[0]; hoistBone = bone[1]; claw = bone[2]; spin = hub = bone[3]; up1 = bone[4]; up2 = bone[5]; low1 = bone[6]; low2 = bone[7]; Grab = Bone("Grab"); drum = Bone("Drum"); sheave = Bone("Sheave"); target = Bone("Target"); beam = Bone("Target_Beam");
        string[] w = { "Wheel_FR", "Wheel_FL", "Wheel_KR", "Wheel_KL" }; for (int i = 0; i < 4; i++) { wheels[i] = Bone(w[i]); wheelQ[i] = wheels[i].localRotation; } drumQ = drum.localRotation; sheaveQ = sheave.localRotation; targetScale = target.localScale; beamScale = beam.localScale;
        poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; q = new Quaternion[n]; rest = new Quaternion[n]; rockA = new Quaternion[n]; rockB = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n]; p = new Vector3[n]; restP = new Vector3[n]; offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n];
        for (int i = 0; i < n; i++) { rest[i] = bone[i].localRotation; restP[i] = bone[i].localPosition; }
        foreach (KeyValuePair<string, float[]> k in Touch) for (int s = 0; s < 3; s++)
        {
            bool three = k.Key == "Finger" || k.Key == "Arm"; if (!three && s > 0) break; Transform t = Bone(three ? k.Key + "_" + Side[s] : k.Key); for (int i = 0; i < k.Value.Length; i += 3) feelers.Add(new Feeler { t = t, p = new Vector3(k.Value[i], k.Value[i + 1], k.Value[i + 2]), part = three ? s : k.Key == "Hoist" || k.Key == "Sheave" ? 4 : 3 });
        }
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) { SkinnedMeshRenderer m = r as SkinnedMeshRenderer; if (m != null) m.updateWhenOffscreen = true; if (r.name.StartsWith("Target")) targets.Add(r); else body.Add(r); }
        FindLights();
    }

    /// <summary>Clips made for one side look the other way when it does.</summary>
    static readonly string[] Sided = { "Move", "Move_Fast", "Move_Start", "Move_Stop", "Notice", "Lost", "Miss", "Miss_Stuck", "Return" };
    static bool IsSided(string c) { return Array.IndexOf(Sided, c) >= 0 || c.StartsWith("Grab_Catch") || c.StartsWith("Grab_Lift") || c.StartsWith("Grab_Hold") || c == "Grab_Release"; }

    static readonly Dictionary<string, float> Blend = new Dictionary<string, float>
    {
        { "Idle", 0.35f }, { "Idle_Check", 0.25f }, { "Idle_Cargo", 0.30f }, { "Idle_Cargo_Interrupted", 0.12f }, { "Move", 0.30f }, { "Move_Fast", 0.32f }, { "Move_Start", 0.20f }, { "Move_Stop", 0.18f }, { "Notice", 0.18f }, { "Lost", 0.25f }, { "Grab_Windup", 0.20f }, { "Drop", 0.10f }, { "Grab_Release", 0.10f }, { "Miss", 0.08f }, { "Miss_Stuck", 0.10f }, { "Return", 0.12f },
        { "Hit_Left", 0.08f }, { "Hit_Right", 0.08f }, { "Hit_Below", 0.08f }, { "Stun_Start", 0.12f }, { "Stun_Loop", 0.18f }, { "Stun_End", 0.15f }, { "Stun_Hit_A", 0.09f }, { "Stun_Hit_B", 0.09f }, { "Death_CutCables_Start", 0.14f }, { "Death_CutCables_Fall", 0.12f }, { "Death_CutCables_Crash", 0.18f }, { "Death_BreakApart", 0.12f }
    };

    void Play(string clip)
    {
        if (!clips.ContainsKey(clip)) { Debug.LogWarning("CargoClawAnimator has no clip called " + clip, this); return; }
        rate = 1f; string from = Clip; int n = bone.Length; if (clip == "Idle_Cargo") { cargoDepth = Mathf.Max(0.3f, transform.position.y - floorY - GrabRest - 0.80f + Travel()); carry = Carry.No; if (crate != null) crateFloor = crate.position.y; } else if (carry != Carry.No && clip != "Idle_Cargo") LetGo();
        if (clip != "Idle_Cargo" && from == "Idle_Cargo") { hoist += cargoY; hoistSpeed = Mathf.Clamp(cargoPace, -riseSpeed, riseSpeed); for (int i = 0; i < n; i++) if (i == iHoist) { poseP[i].y -= cargoY; oldP[i].y -= cargoY; } cargoY = 0f; }
        if (from == null)
        {
            Clip = clip; ClipTime = 0f; Read(clip, 0f); for (int i = 0; i < n; i++) { poseQ[i] = oldQ[i] = q[i]; poseP[i] = oldP[i] = p[i]; offR[i] = offRSpeed[i] = offP[i] = offPSpeed[i] = Vector3.zero; } blendTime = blendLength = 1f; return;
        }
        float T; if (!Blend.TryGetValue(clip, out T)) T = 0.08f; float g = Frame / Mathf.Max(lastDt, 1e-4f); var nowQ = (Quaternion[])poseQ.Clone(); var wasQ = (Quaternion[])oldQ.Clone(); var nowP = (Vector3[])poseP.Clone(); var wasP = (Vector3[])oldP.Clone();
        if (inTick) for (int i = 0; i < n; i++) { Quaternion a0 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i])))) * nowQ[i]; wasQ[i] = nowQ[i]; nowQ[i] = a0; Vector3 b0 = nowP[i] * 2f - wasP[i]; wasP[i] = nowP[i]; nowP[i] = b0; }       // one clip ran out during this frame: the next one starts where the old one would be now
        Clip = clip; ClipTime = 0f; Read(clip, Frame); var nextQ = (Quaternion[])q.Clone(); var nextP = (Vector3[])p.Clone(); Read(clip, 0f); float far = 0f;
        for (int i = 0; i < n; i++) far = Mathf.Max(far, Log(Short(nowQ[i] * Quaternion.Inverse(q[i]))).magnitude * Deg); T = Mathf.Max(T, Mathf.Min(0.4f, far / 260f)); if (clip.StartsWith("Grab_Catch")) T = 0.08f; if (clip == "Death_CutCables_Crash" && from != "Death_CutCables_Fall") T = 0.35f;        // out of a pose that is far away it takes a little longer
        for (int i = 0; i < n; i++)
        {
            Quaternion d = Short(nowQ[i] * Quaternion.Inverse(q[i])), d2 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i]))) * g) * nowQ[i] * Quaternion.Inverse(nextQ[i]); if (d.x * d2.x + d.y * d2.y + d.z * d2.z + d.w * d2.w < 0f) d2 = Minus(d2);
            offR[i] = Log(d); offRSpeed[i] = Calm_(offR[i], (Log(d2) - offR[i]) * (1f / Frame), T, 0.5f); offP[i] = nowP[i] - p[i]; offPSpeed[i] = Calm_(offP[i], (nowP[i] + (nowP[i] - wasP[i]) * g - nextP[i] - offP[i]) * (1f / Frame), T, 0.06f);
        }
        blendTime = 0f; blendLength = T;
    }

    void Read(string clip, float time)
    {
        AnimationClip c = clips[clip]; float t = c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length); animator.Play(clip, 0, Mathf.Min(t / c.length, 0.99999f)); animator.Update(0f);
        for (int i = 0; i < bone.Length; i++) { q[i] = Short(bone[i].localRotation); p[i] = bone[i].localPosition; }
        // the clip's own up and down of the hoist is an extra on top of the script's; the cables follow it at the end
        bool torn = clip.StartsWith("Death_CutCables"); float h = p[iHoist].y - restP[iHoist].y; if (!torn) { p[iU1].y -= 0.25f * h; p[iU2].y -= 0.5f * h; p[iL1].y += 0.25f * h; p[iL2].y += 0.5f * h; }
        if (torn) h = 0f; else if (clip == "Idle_Cargo") h *= cargoDepth / CargoClip; p[iHoist] = new Vector3(p[iHoist].x, restP[iHoist].y + h, p[iHoist].z);
        if (mirror && IsSided(clip)) Mirror();
    }

    void Mirror()
    {
        for (int i = 0; i < 8; i++) { Quaternion d = Quaternion.Inverse(rest[i]) * q[i]; q[i] = rest[i] * new Quaternion(d.x, -d.y, -d.z, d.w); p[i] = new Vector3(2f * restP[i].x - p[i].x, p[i].y, p[i].z); }
        foreach (int[] b in new[] { arm, finger }) { Quaternion l = Quaternion.Inverse(rest[b[0]]) * q[b[0]], r = Quaternion.Inverse(rest[b[1]]) * q[b[1]]; q[b[0]] = Short(rest[b[0]] * r); q[b[1]] = Short(rest[b[1]] * l); }
    }

    // ------------------------------------------------------------------ every frame

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * t * (10f - 15f * t + 6f * t * t); }
    static float Follow(float x, float to, float k, float dt) { return to + (x - to) * Mathf.Exp(-k * dt); }

    void Tick(float dt, float moved)
    {
        clock += dt; stageTime += dt; FindFloor(dt); Rail(dt, moved);
        if (faceTheCamera) transform.rotation = Quaternion.AngleAxis(180f, Vector3.up);
        if (HasExploded) { Wreck(dt); Lights(dt); return; }
        if (soon != null) { Action a = soon; soon = null; a(); }           // what the floor started in the last frame
        if (Now == Stage.Free && mood != EnemyBase.State.Stunned) Settle(dt);
        if (Now == Stage.Hold) { holdTime += dt; }

        AnimationClip c = clips[Clip]; ClipTime += dt * rate; int guard = 0; inTick = true; lastDt = dt;
        while (!c.isLooping && ClipTime >= c.length - 1e-4f && guard++ < 3 && !HasExploded) { float past = Mathf.Clamp(ClipTime - c.length, 0f, dt); Over(); ClipTime += past; c = clips[Clip]; }
        inTick = false; if (HasExploded) { Wreck(dt); Lights(dt); return; }
        bool rocks = rockTime < 0.25f; if (rocks) { rockTime += dt; string who = rock + "_" + (Holding == Caught.Forge ? "Forge" : "Spark"); bool m = mirror; mirror = false; Read(who, 0f); q.CopyTo(rockA, 0); Read(who, rockTime); q.CopyTo(rockB, 0); mirror = m; }
        Read(Clip, ClipTime); blendTime += dt; float ka = 0f, kb = 0f; if (blendTime < blendLength) Fade(blendTime, blendLength, out ka, out kb);
        for (int i = 0; i < bone.Length; i++) { if (ka > 0f) { q[i] = Exp(offR[i] * ka + offRSpeed[i] * kb) * q[i]; p[i] += offP[i] * ka + offPSpeed[i] * kb; } oldQ[i] = poseQ[i]; oldP[i] = poseP[i]; poseQ[i] = q[i]; poseP[i] = p[i]; }
        if (rocks) for (int i = 0; i < bone.Length; i++) q[i] = Exp(Log(Short(rockB[i] * Quaternion.Inverse(rockA[i]))) * rockSize) * q[i];

        Swinging(dt); for (int i = 0; i < bone.Length; i++) { bone[i].localRotation = q[i]; bone[i].localPosition = p[i]; }
        if (Clip == "Idle_Cargo") { cargoPace = (p[iHoist].y - restP[iHoist].y - cargoY) / dt; cargoY = p[iHoist].y - restP[iHoist].y; }
        Lift_(dt); Cables(dt); Break(dt); Pistons(); Targets(); Crates(dt); Tell(); Lights(dt);
    }

    void Tell()
    {
        if (Now == Stage.Catch && !told && stageTime >= 0.15f) { told = true; PlayerCaught?.Invoke(Holding, Grab.position); }
        if (Now == Stage.Hold && holdTime >= 1f + 2f * crushes) { crushes++; Crush?.Invoke(Holding, Grab.position); }
        if (Now == Stage.Release && !released && ClipTime >= 0.15f) { released = true; PlayerReleased?.Invoke(Holding, Grab.position); }
    }

    // ------------------------------------------------------------------ rail, swing

    void Rail(float dt, float moved)
    {
        float v = moved / dt; float before = rail; rail = Follow(rail, v, 16f, dt); slowing = Mathf.Abs(rail) < Mathf.Abs(before) - 0.4f * dt; float push = (rail - before) / dt;
        wheelTurn = Mathf.Repeat(wheelTurn + moved / WheelRadius * Deg, 360f); for (int i = 0; i < 4; i++) wheels[i].localRotation = wheelQ[i] * Quaternion.AngleAxis(wheelTurn, Out);
        // a weight on cables: the trolley goes first, the claw hangs back, swings past and settles
        float L = Mathf.Max(0.9f, 1.55f - hoist), k = Gravity / L, damp = 0.72f * Mathf.Sqrt(k); bool still = Now == Stage.Windup || Now == Stage.Drop || Now == Stage.Miss || Now == Stage.Stuck || Now == Stage.Dead; if (still) { k *= Now == Stage.Windup ? 2.2f : 4f; damp = 1.7f * Mathf.Sqrt(k); }
        int steps = Mathf.Clamp((int)(dt / 0.008f) + 1, 1, 8); float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            float a = angle / Deg; angleSpeed += (-k * Mathf.Sin(a) - swing * push / L * Mathf.Cos(a)) * Deg * h - damp * angleSpeed * h; angle += angleSpeed * h; if (Mathf.Abs(angle) > 38f) { angle = Mathf.Clamp(angle, -38f, 38f); angleSpeed *= 0.8f; }
            float goal = still ? 0f : Mathf.Clamp(-0.16f * angleSpeed, -16f, 16f); tiltSpeed += (62f * (goal - tilt) - 8.5f * tiltSpeed) * h; tilt += tiltSpeed * h;
        }
    }

    void Swinging(float dt)
    {
        q[iSwing] = Quaternion.AngleAxis(-angle, Out) * q[iSwing]; if (Now == Stage.Dead && how == Death.CutCables) return; q[iTilt] = Quaternion.AngleAxis(-tilt, Out) * q[iTilt];
        if (Now != Stage.Free) return; float e = Mathf.Clamp(0.07f * (angleSpeed + tiltSpeed), -8f, 8f);                       // the fingers trail last
        for (int s = 0; s < 2; s++) { float a = s == 0 ? e : -e; Bend(arm[s], a, -42f, 14f); Bend(finger[s], a * 0.8f, -20f, 32f); }
    }
    void Bend(int i, float by, float lo, float hi) { Quaternion d = Quaternion.Inverse(rest[i]) * q[i]; float a = 2f * Mathf.Atan2(d.x, d.w) * Deg; if (a > 180f) a -= 360f; q[i] = rest[i] * Quaternion.AngleAxis(Mathf.Clamp(a + by, lo, hi), Vector3.right); }

    // ------------------------------------------------------------------ hoist: how high the claw hangs

    /// <summary>Tests and other levels: the height of the floor under a point. Null = a ray against Floor Layers.</summary>
    public Func<Vector3, float> FloorHeight;
    /// <summary>The floor under the claw. While it attacks it keeps the floor it aimed at.</summary>
    void FindFloor(float dt)
    {
        Vector3 at = transform.position; if (FloorHeight != null) { floorY = FloorHeight(at); floorKnown = true; return; }
        RaycastHit h; if (Physics.Raycast(at - Vector3.up * 1f, Vector3.down, out h, 40f, floorLayers, QueryTriggerInteraction.Ignore)) { floorY = h.point.y; floorKnown = true; } else if (!floorKnown) floorY = at.y - 8f;
    }
    /// <summary>The Hoist at which the middle of the claw is this high above the floor.</summary>
    float At(float above) { return floorY + above - (transform.position.y - GrabRest); }
    float Travel() { return Mathf.Max(travelHoist, Mathf.Min(0.48f, At(keepAbove))); }
    float Lowest(int part = -1) { float y = 1e9f; foreach (Feeler f in feelers) if (part < 0 || f.part == part || part == 9 && f.part >= 2 && f.part <= 3) y = Mathf.Min(y, f.t.TransformPoint(f.p).y); return y; }

    void Lift_(float dt)
    {
        float extra = 0f, before = hoist; float floorNow = 0f; hoistBone.localPosition = new Vector3(p[iHoist].x, p[iHoist].y + hoist, p[iHoist].z);
        switch (Now)
        {
            case Stage.Free: hoistGoal = Travel(); Rise(dt, hoistGoal, riseSpeed); break;
            case Stage.Windup: { float t = stageTime / warningTime; if (t < 0.17f) { hoistSpeed = Mathf.MoveTowards(hoistSpeed, 0f, 32f * dt); hoist = Mathf.Min(Up, hoist + hoistSpeed * dt); hoistFrom = hoist; } else hoist = Mathf.Lerp(hoistFrom, Up, Smooth((t - 0.17f) / 0.42f)); break; }
            case Stage.Drop:
                fallSpeed = Mathf.Min(dropSpeed, fallSpeed + dropAcceleration * dt); hoist -= fallSpeed * dt; hoistBone.localPosition = new Vector3(p[iHoist].x, p[iHoist].y + hoist, p[iHoist].z); floorNow = Lowest();
                if (floorNow <= floorY) { hoist += floorY - floorNow; if (soon == null) { soon = Miss; Vector3 at = hub.position; at.y = floorY; ReachedFloor?.Invoke(at); } }
                break;
            case Stage.Catch: { float to = Mathf.Min(Up, At(CatchHeight(Holding))); if (hoist > to) { fallSpeed = Mathf.Max(3f, fallSpeed); hoist = Mathf.Max(to, hoist - fallSpeed * dt); } else hoist = Follow(hoist, to, 26f, dt); hoistFrom = hoist; break; }
            case Stage.Lift: hoist = Mathf.Lerp(hoistFrom, HoldAt(), Smooth((stageTime - 0.08f) / 0.40f)); break;
            case Stage.Hold: hoist = Follow(hoist, HoldAt(), 12f, dt); { float t = Mathf.Repeat(holdTime, 2f); extra = -0.018f * Bump(t, 0.60f, 0.95f) + 0.045f * Bump(t, 0.88f, 1.35f, 0.3f); } hoistFrom = hoist; break;
            case Stage.Release: hoist = Mathf.Max(hoistFrom, Mathf.Min(hoistFrom + 0.45f, Up)); hoist = Mathf.Lerp(hoistFrom, hoist, Smooth((stageTime - 0.14f) / 0.5f)) + carryOn * 0.07f * (1f - Mathf.Exp(-stageTime / 0.07f)) * (1f - Smooth(stageTime / 0.5f)); hoistSpeed = 0f; break;
            case Stage.Miss: case Stage.Stuck: { floorNow = Lowest(); hoist += floorY - floorNow; hoistSpeed = 0f; break; }
            case Stage.Return: if (stageTime > 0.10f) Rise(dt, Travel(), riseSpeed); if (stageTime < 0.35f) { hoistBone.localPosition = new Vector3(p[iHoist].x, p[iHoist].y + hoist, p[iHoist].z); floorNow = Lowest(); if (floorNow < floorY) hoist += floorY - floorNow; } break;
            case Stage.Dead: Falling(dt); break;
        }
        if (hoistAge < 0.5f && Now != Stage.Dead && Now != Stage.Miss && Now != Stage.Stuck) hoist = Follow(before, hoistSent, 30f, dt);        // the partner's screen follows the host
        if (Now != Stage.Dead) hoist = Mathf.Min(hoist, Up); shownHoist = Mathf.Min(p[iHoist].y - restP[iHoist].y + hoist + extra, Now == Stage.Free ? Up + 0.05f : Up); if (Now == Stage.Dead) shownHoist = hoist;
        hoistBone.localPosition = new Vector3(p[iHoist].x, restP[iHoist].y + shownHoist, p[iHoist].z);
        lastExtra = extra; hoistPace = (hoist - before) / dt;
        float turn = shownHoist / DrumRadius * Deg; if (!cut) drum.localRotation = drumQ * Quaternion.AngleAxis(turn, Out); sheave.localRotation = sheaveQ * Quaternion.AngleAxis(cut ? cutAt / DrumRadius * Deg : turn, Out);
    }
    Action soon; float carryOn, lastExtra, hoistPace, hoistFrom, shownHoist, cargoDepth = CargoClip, cargoY, cargoPace;
    float HoldAt() { return Mathf.Min(Up, At(CatchHeight(Holding) + liftHeight + (Holding == Caught.Forge ? 0.20f : 0.30f))); }        // hanging, the legs reach lower than standing
    static float Bump(float t, float a, float b, float peak = 0.5f) { float u = Mathf.Clamp01((t - a) / (b - a)); return u < peak ? Smooth(u / peak) : 1f - Smooth((u - peak) / (1f - peak)); }
    /// <summary>Up or down to a height with a soft start and a soft end.</summary>
    void Rise(float dt, float to, float most) { float d = to - hoist, v = Mathf.Clamp(d * 5f, -most, most); hoistSpeed = Mathf.MoveTowards(hoistSpeed, v, 16f * dt); if (Mathf.Abs(d) < 0.0005f && Mathf.Abs(hoistSpeed) < 0.01f) { hoist = to; hoistSpeed = 0f; } else hoist += hoistSpeed * dt; }

    void Falling(float dt)
    {
        if (how == Death.BreakApart || !cut) { hoistSpeed = Mathf.MoveTowards(hoistSpeed, 0f, 18f * dt); hoist = Mathf.Min(Up, hoist + hoistSpeed * dt); } if (how == Death.BreakApart) return;
        if (!cut) { if (ClipTime < 0.05f) { cutAt = hoist; return; } cut = true; cutTime = 0f; cutAt = hoist; fallSpeed = 0f; }
        cutTime += dt; if (Clip != "Death_CutCables_Crash") { fallSpeed = Mathf.Min(14f, fallSpeed + 16f * dt); hoist -= fallSpeed * dt; }
        hoistBone.localPosition = new Vector3(p[iHoist].x, p[iHoist].y + hoist, p[iHoist].z); float low = Lowest();
        if (Clip == "Death_CutCables_Crash") hoist += floorY - low;
        else if (low <= floorY) { hoist += floorY - low; if (Clip == "Death_CutCables_Fall" || Clip == "Death_CutCables_Start" && ClipTime > 0.1f) soon = () => Play("Death_CutCables_Crash"); }
    }

    // ------------------------------------------------------------------ cables, broken parts, pistons

    void Cables(float dt)
    {
        float h = shownHoist;
        if (!cut) { up1.localPosition = p[iU1] + Vector3.up * (0.25f * h); up2.localPosition = p[iU2] + Vector3.up * (0.5f * h); low1.localPosition = p[iL1] - Vector3.up * (0.25f * h); low2.localPosition = p[iL2] - Vector3.up * (0.5f * h); return; }
        float slump = Clip == "Death_CutCables_Crash" ? 1f - Smooth(ClipTime / 0.45f) : 1f; low1.localPosition = p[iL1] - Vector3.up * (0.25f * cutAt * slump); low2.localPosition = p[iL2] - Vector3.up * (0.5f * cutAt * slump); TornEnds();
    }
    /// <summary>The upper halves of the cut cables swing slowly, longer ones slower.</summary>
    void TornEnds()
    {
        float half = Mathf.Max(0.2f, 0.519f - 0.5f * cutAt), a = 17f * Mathf.Exp(-0.10f * cutTime) * Mathf.Min(1f, 1.3f / Mathf.Sqrt(half / 0.519f)) * -Mathf.Sin(cutTime * 2f * Mathf.PI / (2.1f * Mathf.Sqrt(half / 0.519f))) * Smooth(cutTime / 0.25f), s = Mathf.Sin(a * 0.75f / Deg) * half, u = half * (1f - Mathf.Cos(a * 0.75f / Deg));
        up1.localPosition = restP[iU1] + new Vector3(-s * 0.32f, 0.25f * cutAt, 0f); up2.localPosition = restP[iU2] + new Vector3(-s, 0.5f * cutAt + u, 0f); up2.localRotation = rest[iU2] * Quaternion.AngleAxis(-a, Out);
    }

    void Break(float dt)
    {
        if (Now != Stage.Dead || how != Death.BreakApart) return;
        float hubLow = Lowest(9); if (hubLow < floorY) claw.position += Vector3.up * (floorY - hubLow);      // before the loose fingers: they are its children
        foreach (Loose l in loose)
        {
            Transform t = bone[arm[l.side]]; if (!l.off) { if (ClipTime < l.at) continue; t.localRotation = rest[arm[l.side]] * Quaternion.AngleAxis(0f, Vector3.right); t.localRotation = lastArm[l.side]; t.localPosition = restP[arm[l.side]]; l.off = true; l.landed = false; l.time = 0f; l.from = t.position; l.turn = t.rotation; }
            l.time += dt; float side_ = l.landed ? l.hit + 0.22f * (1f - Mathf.Exp(-(l.time - l.hit) / 0.22f)) : l.time, a = l.landed ? Mathf.Lerp(l.hitAngle, l.endAngle, Smooth((l.time - l.hit) / 0.42f)) : l.spin * l.time;
            Vector3 at = l.from + new Vector3(l.speed.x * side_, l.speed.y * l.time - Gravity * 0.5f * l.time * l.time, -l.speed.z * l.time); if (l.landed) at.y = l.from.y; t.rotation = Quaternion.AngleAxis(a, Out) * l.turn; t.position = at; bone[finger[l.side]].localRotation = lastFinger[l.side];
            float low = Lowest(l.side); if (!l.landed && low <= floorY) { l.landed = true; l.hit = l.time; l.hitAngle = a; float best = 1e9f; for (int i = -6; i < 6; i++) { float e = l.lie + 180f * i; if (Mathf.Abs(e - a) < best) { best = Mathf.Abs(e - a); l.endAngle = e; } } }
            if (l.landed) { float u = (l.time - l.hit) / 0.30f; at.y += floorY - low + (u < 1f ? 0.10f * Mathf.Sin(Mathf.PI * u) : 0f); t.position = at; }
        }
        for (int s = 0; s < 2; s++) if (!loose[s].off) { lastArm[s] = bone[arm[s]].localRotation; lastFinger[s] = bone[finger[s]].localRotation; }
    }
    readonly Quaternion[] lastArm = new Quaternion[2], lastFinger = new Quaternion[2];

    void Pistons()
    {
        for (int s = 0; s < 3; s++)
        {
            if (Now == Stage.Dead && how == Death.BreakApart && s < 2 && loose[s].off) continue;         // torn
            Vector3 to = rod[s].position - piston[s].position, up = spin.up; if (to.magnitude < 1e-4f) continue; piston[s].rotation = Quaternion.LookRotation(to, up); rod[s].rotation = Quaternion.LookRotation(to * -1f, up);
        }
    }

    /// <summary>After the explosion: what still hangs from the rail swings on, slower and slower.</summary>
    void Wreck(float dt)
    {
        swingBone.localRotation = rest[iSwing] * Quaternion.AngleAxis(-angle, Out); if (how == Death.CutCables) { cutTime += dt; TornEnds(); }
    }

    // ------------------------------------------------------------------ ring on the floor, crate, chip light

    readonly List<Renderer> targets = new List<Renderer>(), body = new List<Renderer>();
    void Targets()
    {
        bool on = showTarget && (Now == Stage.Windup || Now == Stage.Drop); foreach (Renderer r in targets) if (r.enabled != on) r.enabled = on; if (!on) return;
        Vector3 at = transform.position; at.y = floorY + 0.02f; target.position = at; float grow = Now == Stage.Windup ? Smooth(stageTime / 0.25f) : 1f; target.localScale = targetScale * Mathf.Max(0.01f, grow); beam.localScale = new Vector3(beamScale.x, beamScale.y * Mathf.Max(0.2f, hub.position.y - 0.4f - at.y) / 0.99f / Mathf.Max(0.01f, grow), beamScale.z);
    }

    enum Carry { No, Held, Falling } Carry carry; float crateFloor, crateSpeed; Vector3 crateAt; Quaternion crateTurn;
    void LetGo() { if (carry == Carry.Held) { carry = Carry.Falling; crateSpeed = 0f; } }
    void Crates(float dt)
    {
        if (crate == null) return;
        if (Clip == "Idle_Cargo" && ClipTime >= 2.33f && ClipTime < 5.6f) { if (carry != Carry.Held) { carry = Carry.Held; crateTurn = Quaternion.Inverse(Grab.rotation) * crate.rotation; crateAt = Grab.InverseTransformPoint(crate.position); } crate.position = Grab.TransformPoint(crateAt); crate.rotation = Grab.rotation * crateTurn; if (crate.position.y < crateFloor) crate.position = new Vector3(crate.position.x, crateFloor, crate.position.z); return; }
        if (carry == Carry.Held) LetGo(); if (carry != Carry.Falling) return;
        crateSpeed += Gravity * dt; Vector3 c = crate.position; c.y = Mathf.Max(crateFloor, c.y - crateSpeed * dt); crate.position = c; crate.rotation = Quaternion.Slerp(crate.rotation, Quaternion.identity, 1f - Mathf.Exp(-12f * dt)); if (c.y <= crateFloor && crateSpeed > 0f && Quaternion.Angle(crate.rotation, Quaternion.identity) < 0.05f) { crate.rotation = Quaternion.identity; carry = Carry.No; }
    }

    struct Lamp { public Renderer r; public int slot; public Color full; }
    readonly List<Lamp> lamps = new List<Lamp>(); MaterialPropertyBlock block; bool dark;
    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in body) { Material[] m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i].name.IndexOf("ChipLight", StringComparison.Ordinal) >= 0 && m[i].HasProperty("_EmissionColor")) lamps.Add(new Lamp { r = r, slot = i, full = m[i].GetColor("_EmissionColor") }); }
    }
    void Lights(float dt)
    {
        float to = Now == Stage.Dead ? 0f : mood == EnemyBase.State.Stunned ? 0.35f + 0.1f * Mathf.Sin(clock * 3f) : 1f; light_ = Mathf.MoveTowards(light_, to, dt / 0.3f); bool all = light_ >= 1f; if (all && !dark) return;
        foreach (Lamp l in lamps) { block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * light_); l.r.SetPropertyBlock(all ? null : block, l.slot); }
        dark = !all;
    }

    // ------------------------------------------------------------------ the mathematics of the blend (as in SparkAnimator and ForgeAnimator)

    /// <summary>Weights for the old pose (a) and its speed (b). Both end softly at zero.</summary>
    static void Fade(float time, float length, out float a, out float b) { float k = Mathf.Min(1f, time / length), c = (1f - k) * (1f - k) * (1f - k); a = c * (1f + 3f * k + 6f * k * k); b = c * k * (1f + 3f * k) * length; }
    /// <summary>The speed the old movement may keep: enough to flow on, never so much that it runs past the new pose.</summary>
    static Vector3 Calm_(Vector3 x, Vector3 v, float T, float cap)
    {
        float n = x.magnitude; Vector3 d = n > 1e-7f ? x * (1f / n) : Vector3.zero; float a = Vector3.Dot(v, d); Vector3 o = v - d * a; a = Mathf.Clamp(a, -Mathf.Max(2.5f * n, cap) / T, cap / T);
        return d * a + o * Mathf.Min(1f, cap / T / Mathf.Max(o.magnitude, 1e-9f));
    }
    static Quaternion Minus(Quaternion a) { return new Quaternion(-a.x, -a.y, -a.z, -a.w); }
    static Quaternion Short(Quaternion a) { return a.w < 0f ? Minus(a) : a; }
    static Vector3 Log(Quaternion a) { float n = Mathf.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z), k = n > 1e-7f ? 2f * Mathf.Atan2(n, a.w) / n : 2f; return new Vector3(a.x * k, a.y * k, a.z * k); }
    static Quaternion Exp(Vector3 v) { float a = v.magnitude, k = a > 1e-7f ? Mathf.Sin(a * 0.5f) / a : 0.5f; return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(a * 0.5f)); }
}
