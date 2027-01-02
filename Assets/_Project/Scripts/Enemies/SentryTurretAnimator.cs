using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// Shows the Sentry Turret's clips. Put it on the model, and put the model directly under the SentryTurret prefab (next to "Visual" and "Head", not inside them), at the prefab's origin.
/// Use SentryTurret_Wall.fbx for a wall and SentryTurret_Ceiling.fbx for a ceiling. The script turns the model to the right side by itself.
///
/// It follows the turret by itself: it reads the state of the EnemyBase above it, and hits. That is the same on the host and on the partner's screen.
/// Two things you have to pass, both already arrive on every machine: SetAim from SentryTurret.ShowAim, and Shot from SentryTurret.SpawnShot.
/// Without an EnemyBase above it (the test scene) you drive it with Show(...).
///
/// It only shows. It never moves the game object and never decides damage.
/// The fighting clips are a movement around one neutral aim (30 degrees down). This script puts them on the real aim and keeps the head inside its limits.
/// The barrel is stiff: it is one piece with the head and never moves on its own.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(100)]        // after the turret has aimed this frame
[DisallowMultipleComponent]
public class SentryTurretAnimator : MonoBehaviour
{
    /// <summary>What it is bolted to. Auto: ceiling or wall from the model, left or right from the turret's own rest angle.</summary>
    public enum Mount { Auto, LeftWall, RightWall, Ceiling }
    /// <summary>The three deaths: Spark's sword, Forge's fists, or a kill in the middle of a combo.</summary>
    public enum Death { HeadCut, TornOff, Quick }
    /// <summary>What it does while nothing happens: guard its area, rest (with a self check now and then), or its old job, following crates.</summary>
    public enum Calm { Guard, Rest, ScanCargo }

    /// <summary>The number the new breakout state should have in EnemyBase.State. The Inspection Drone's Alarm is 11, so this is 12. Add both at the end of that list and this works by itself.</summary>
    public const EnemyBase.State BreakoutState = (EnemyBase.State)12;

    [Header("Looks")]
    [SerializeField] Mount mount = Mount.Auto;
    [Tooltip("While calm it swings its own slow guard sweep, inside its limits. Off = it follows your aim angle then too.")]
    [SerializeField] bool ownSweep = true;
    [Tooltip("Under a ceiling, facing right: how far down the head tilts. The model notes say 80. At 90 it can aim straight down and still touches nothing.")]
    [SerializeField, Range(80f, 90f)] float downOnTheRight = 90f;
    [Tooltip("Optional: M_Turret_Barrel_Alert. The barrel wears it during the warning and the burst. Leave it empty if you do the orange glow yourself.")]
    [SerializeField] Material barrelAlert;
    [Tooltip("Hide the head on the frame it explodes. The plate, the bracket and the torn cables stay. The head comes back when the turret respawns.")]
    [SerializeField] bool hideWhenExploded = true;

    [Header("Times (keep them the same as your own settings)")]
    [Tooltip("EnemyData: Telegraph Time. The wind-up is fitted to it.")]
    [SerializeField, Min(0.1f)] float warningTime = 0.6f;
    [Tooltip("EnemyData: Recover Time. The cooldown is fitted to it.")]
    [SerializeField, Min(0.2f)] float recoverTime = 1.4f;
    [Tooltip("A hit with at least this much damage knocks the head aside (Hit_Heavy).")]
    [SerializeField, Min(1)] int heavyDamage = 2;

    // ------------------------------------------------------------------ what it tells you

    /// <summary>Breakout, 0.35 s in: the steam goes off now. Push the players away here (host only).</summary>
    public event Action SteamBurst;
    /// <summary>Put an explosion here, now: last frame of every death. Raised once for every piece, so twice when the head is in two parts.</summary>
    public event Action<Vector3> ExplodeNow;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    public bool HasExploded { get; private set; }
    /// <summary>The barrel tip. Z points out of it.</summary>
    public Transform Muzzle { get; private set; }
    /// <summary>Where the barrel really points now, in degrees, like EnemyBase.AimAngle.</summary>
    public float ShownAngle { get { Vector3 f = Muzzle.forward; return Mathf.Atan2(f.y, f.x) * Deg; } }
    /// <summary>On a ceiling: it is swinging round to the other side. Do not start a warning while this is true.</summary>
    public bool IsTurning { get { return turning; } }

    /// <summary>Can it point this way at all? Walls: from level to straight down. Ceilings: 40 degrees up to straight down on the right, 45 up to 75 down on the left.</summary>
    public bool CanReach(float worldAngle)
    {
        if (!ceiling) { float e = Elevation(worldAngle, left); return e >= -0.5f && e <= 90.5f; }
        float r = Elevation(worldAngle, false), l = Elevation(worldAngle, true); return r >= -40f && r <= downOnTheRight || l >= -45f && l <= 75f;
    }

    /// <summary>The nearest angle it can point without turning to the other side. Use it for the aim during the warning.</summary>
    public float ClampAim(float worldAngle)
    {
        float lo, hi; Limits(ceiling && back ? 1f : 0f, out lo, out hi); bool l = ceiling ? back : left;
        float e = Mathf.Clamp(Elevation(worldAngle, l), lo, hi); return l ? Wrap(180f + e) : -e;
    }

    /// <summary>The aim angle that puts a point on the line of fire. The barrel does not sit on the pin it turns on, so this is a little different from the angle head to player.</summary>
    public float AngleTo(Vector2 point)
    {
        Vector3 p = pin.position; float x = point.x - p.x, y = point.y - p.y, d = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x) * Deg, off = Mathf.Asin(Mathf.Min(0.9f, axis / Mathf.Max(d, 0.05f))) * Deg;
        float c = Mathf.Cos(a / Deg); bool l = !ceiling ? left : Mathf.Abs(c) < 0.12f ? back : c < 0f;
        return Wrap(a - off * Side(l));
    }

    /// <summary>Where a shot at this angle starts: at the Muzzle bone, exactly on the line of fire, so the three shots of a burst fly along one line although the head kicks.</summary>
    public Vector2 ShotPoint(float worldAngle)
    {
        float r = worldAngle / Deg, c = Mathf.Cos(r), s = Mathf.Sin(r), side = Side(ceiling ? back : left); Vector3 p = pin.position, m = Muzzle.position; float along = (m.x - p.x) * c + (m.y - p.y) * s;
        return new Vector2(p.x - s * axis * side + c * along, p.y + c * axis * side + s * along);
    }

    // ------------------------------------------------------------------ calls

    /// <summary>Where the barrel should point, in degrees (0 = right, -90 = straight down): the same number as EnemyBase.AimAngle. Call it every frame on every machine: SentryTurret.ShowAim does.</summary>
    public void SetAim(float worldAngle) { aim = worldAngle; aimGiven = true; }

    /// <summary>A shot leaves now. Call it for every shot on every machine: SentryTurret.SpawnShot does. It shows the muzzle flash and keeps the kicks in step with your shots.</summary>
    public void Shot()
    {
        flash = 0.06f; if (mood == EnemyBase.State.Dead) return;
        if (Clip != "Burst") { if (mood != EnemyBase.State.Telegraph && mood != EnemyBase.State.Attack) return; shots = 0; Play("Burst"); }        // online the shot can arrive just before the state
        else if (Mathf.Abs(ClipTime - shots * ShotEvery) > Mathf.Max(0.02f, lastDt * 1.1f)) { float to = Mathf.Min(shots, 2) * ShotEvery; Play("Burst", null, to); }
        shots++; shotsCalled = true;
    }

    /// <summary>What it does while it is calm.</summary>
    public void SetCalm(Calm what) { calm = what; }
    /// <summary>Slides the barrel and tilts to both ends once. Only while it guards or rests.</summary>
    public void SelfCheck() { if (mood == EnemyBase.State.Patrol && (Is("Guard") || Is("Idle"))) Play("Idle_SelfCheck"); }

    /// <summary>A hit. push = the way it is pushed, in the world. The script hears hits by itself; this is for the test scene.</summary>
    public void Hit(Vector2 push, bool heavy = false) { hit = heavy ? 4 : HitFrom(push); }

    /// <summary>Which death to show next. Call it before or in the same frame as it dies. If you do not, Spark's kill is HeadCut, Forge's is TornOff, and Quick when the last two hits came right after each other.</summary>
    public void SetDeath(Death how) { death = how; }

    /// <summary>Forces itself out of a stun or a combo with a burst of steam. Only needed while your code has no Breakout state yet.</summary>
    public void Breakout() { if (mood != EnemyBase.State.Dead) { Play("Breakout"); steamed = false; } }

    /// <summary>Drives it without an EnemyBase: the same thing that arrives over the network. Call it every frame.</summary>
    public void Show(EnemyBase.State state, bool stunned = false)
    {
        EnemyBase.State now = state; if (now == EnemyBase.State.TurnPause) now = EnemyBase.State.Patrol; if (now == EnemyBase.State.Airborne) now = EnemyBase.State.Chase;
        if (stunned && now != EnemyBase.State.Dead && now != BreakoutState) now = EnemyBase.State.Stunned;
        int h = hit; hit = 0; bool shown = false;
        if (now != mood) { EnemyBase.State before = mood; mood = now; shown = Enter(before, now, h); }
        if (h != 0 && !shown) TakeHit(h);
    }

    /// <summary>For the test scene: what it is bolted to.</summary>
    public void SetMount(Mount to) { mount = to; Place(); }

    // ------------------------------------------------------------------ following the turret

    EnemyBase enemy; Health health; EnemyBase.State mood = EnemyBase.State.Patrol;
    float aim; bool aimGiven, placed, ceiling, left, back, turning, steamed, shotsCalled, stunSide; int hit, shots; Calm calm; Death? death; bool deathChosen; string next; float flash, sinceHit = 9f, hitGap = 9f, resting; bool byForge;

    void Awake()
    {
        enemy = GetComponentInParent<EnemyBase>();
        if (enemy != null)
        {
            health = enemy.GetComponent<Health>();
            if (transform.parent != enemy.transform) Debug.LogWarning("[Sentry Turret] Put the model directly under " + enemy.name + ", next to Visual. Inside Visual it is mirrored, and switched off when the turret dies.", this);
        }
        Prepare();
    }

    void OnEnable() { if (health != null) health.Damaged += OnDamaged; if (enemy != null) enemy.ShotFired += OnShotFired; }
    void OnDisable() { if (health != null) health.Damaged -= OnDamaged; if (enemy != null) enemy.ShotFired -= OnShotFired; }
    void OnShotFired(Vector2 from, float angle) { if (!shotsCalled) Shot(); }        // the host hears its own shots even without the call in SpawnShot

    void OnDamaged(DamageInfo info)
    {
        hitGap = sinceHit; sinceHit = 0f; if (info.Source != null) byForge = info.Source.name.IndexOf("Forge", StringComparison.OrdinalIgnoreCase) >= 0;
        if (mood == EnemyBase.State.Dead) { if (!deathChosen && ClipTime < 0.12f) Die(); return; }       // online the state can arrive before the hit that killed it
        Vector2 push = info.Direction;
        if (info.Source != null) { Vector3 s = info.Source.transform.position, p = pin.position; float under = p.y - s.y - 1f; if (under > 0.7f && under > Mathf.Abs(p.x - s.x)) push = new Vector2(0f, 1f); }       // the hitter stands or jumps right below it
        Hit(push, info.Amount >= heavyDamage);
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
        if (!placed) { if (enemy != null && !aimGiven) aim = enemy.AimAngle; Place(); }
        if (enemy != null) { if (!aimGiven && enemy.enabled) aim = enemy.AimAngle; Show(enemy.CurrentState, enemy.IsStunned); }
        sinceHit += dt; Tick(dt);
    }

    /// <summary>1 front (it is pushed back into its aim), 2 back, 3 from below, 4 heavy.</summary>
    int HitFrom(Vector2 push)
    {
        float r = ShownAngle / Deg, along = push.x * Mathf.Cos(r) + push.y * Mathf.Sin(r); if (push.y > 0.6f) return 3; return along > 0.05f ? 2 : 1;
    }

    // ------------------------------------------------------------------ from states to clips

    bool Is(string clip) { return Clip == clip || Clip != null && ceiling && Clip.Length == clip.Length + 8 && Clip.StartsWith(clip) && Clip.EndsWith("_Ceiling"); }

    /// <summary>A new state. Returns true if it already shows the hit that came with it.</summary>
    bool Enter(EnemyBase.State from, EnemyBase.State to, int h)
    {
        if (from == EnemyBase.State.Dead) { Restore(); if (to == EnemyBase.State.Patrol) return false; }
        switch (to)
        {
            case EnemyBase.State.Dead: Die(); return true;
            case EnemyBase.State.Patrol: if (from == EnemyBase.State.Stunned) Play("Stun_End", "Lost"); else if (from == BreakoutState && Is("Breakout")) next = "Lost"; else Play("Lost"); return false;
            case EnemyBase.State.Notice: Play(Is("Idle_ScanCargo") || Is("Idle_ScanCargo_Start") ? "Idle_ScanCargo_Interrupted" : "Spotted"); return false;
            case EnemyBase.State.Chase: if (from == EnemyBase.State.Stunned) { if (!Is("Breakout")) Play("Stun_End"); } else if (from == EnemyBase.State.Patrol) Play("Spotted"); else if (from == EnemyBase.State.Telegraph || from == EnemyBase.State.Attack) Play("Track"); return false;
            case EnemyBase.State.Telegraph: Play("Burst_Windup"); rate = 0.6f / warningTime; return false;
            case EnemyBase.State.Attack: if (Clip != "Burst") { shots = 0; Play("Burst"); } return false;
            case EnemyBase.State.Recover: Play("Burst_Cooldown"); rate = 1.4f / recoverTime; return false;
            case EnemyBase.State.Stagger: Play(HitClip(h == 0 ? 1 : h)); return true;
            case EnemyBase.State.Stunned: Play("Stun_Start", "Stun_Loop"); return true;
        }
        if (to == BreakoutState) { Play("Breakout"); steamed = false; return true; }
        return false;
    }

    static string HitClip(int h) { return h == 4 ? "Hit_Heavy" : h == 3 ? "Hit_Below" : h == 2 ? "Hit_Back" : "Hit_Front"; }

    void TakeHit(int h)
    {
        if (mood == EnemyBase.State.Dead || Is("Breakout")) return;
        if (mood == EnemyBase.State.Stunned) { if (Is("Stun_Start") && ClipTime < 0.1f) return; stunSide = !stunSide; Play(stunSide ? "Stun_Hit_A" : "Stun_Hit_B", "Stun_Loop"); return; }
        // It keeps its promise: a hit does not stop a warning or a burst. The head only gives a little, and the line of fire stays.
        if (mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack) { jolt = h == 2 ? 1f : -1f; joltTime = 0f; return; }
        Play(HitClip(h));
    }

    void Die()
    {
        Death how = death ?? (hitGap < 0.4f && sinceHit < 0.3f ? Death.Quick : byForge ? Death.TornOff : Death.HeadCut); deathChosen = death != null; death = null; turning = false;
        PlayDeath(how == Death.HeadCut ? "Death_HeadCut" : how == Death.TornOff ? "Death_TornOff" : "Death_Quick", how == Death.HeadCut ? 0.60f : 0.32f);
    }

    /// <summary>One clip is over: what follows by itself.</summary>
    void Over()
    {
        if (mood == EnemyBase.State.Dead) { Explode(); return; }
        if (next != null) { string n = next; next = null; if (n == "Stun_Loop" && mood != EnemyBase.State.Stunned) n = "Stun_End"; Play(n); return; }
        if (mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack) return;        // holds its last pose
        if (mood == EnemyBase.State.Stunned) { Play("Stun_Loop"); return; }
        if (Is("Idle_ScanCargo_Start")) { Play("Idle_ScanCargo"); return; }
        if (mood == EnemyBase.State.Patrol) { Play(calm == Calm.Rest || Is("Idle_ScanCargo_End") ? "Idle" : calm == Calm.ScanCargo ? "Idle_ScanCargo_Start" : "Guard"); return; }
        Play("Track");
    }

    /// <summary>Calm: is another idle due?</summary>
    void Settle(float dt)
    {
        if (mood != EnemyBase.State.Patrol) { if (Is("Guard") || Is("Idle") || Is("Idle_ScanCargo")) Play("Track"); return; }
        if (Is("Track")) { Play("Guard"); return; }
        if (Is("Guard")) { if (calm == Calm.Rest) Play("Idle"); else if (calm == Calm.ScanCargo && !turning) Play("Idle_ScanCargo_Start"); return; }
        if (Is("Idle_ScanCargo")) { if (calm != Calm.ScanCargo) Play("Idle_ScanCargo_End"); return; }
        if (!Is("Idle")) { resting = 0f; return; }
        resting += dt; if (calm == Calm.Guard) Play("Guard"); else if (calm == Calm.ScanCargo) Play("Idle_ScanCargo_Start"); else if (resting > 12f) Play("Idle_SelfCheck");
    }

    // ==================================================================
    // From here on: how the poses are mixed and put on the real aim. Nothing in it needs changing.
    // ==================================================================
    const float Deg = 57.29578f, Frame = 1f / 60f, Neutral = 30f, ShotEvery = 0.25f;
    // what a pose is made of. Everything is said the way the viewer sees it, so it is the same on a wall and on a ceiling: down = towards the floor, side = towards the game camera
    const int Down = 0, Turn = 1, Slide = 2, A1 = 3, A2 = 4, Z1 = 5, Z2 = 6, Count = 7;
    const int Tilt = 0, Pan = 1, Front = 2, Gun = 3, Ant1 = 4, Ant2 = 5, Bones = 6;
    static readonly string[] Names = { "Head_Tilt", "Head_Pan", "Head_Front", "Barrel", "Antenna_01", "Antenna_02" };

    Animator animator; Transform pin; float axis; readonly Transform[] bone = new Transform[Bones]; readonly Quaternion[] restQ = new Quaternion[Bones]; readonly Vector3[] restP = new Vector3[Bones];
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(); readonly List<Renderer> renderers = new List<Renderer>(); Renderer barrelRenderer, flashRenderer; Material barrelNormal; Transform flashBone;
    readonly float[] x = new float[Count], x1 = new float[Count], x2 = new float[Count], off = new float[Count], offSpeed = new float[Count], tmpA = new float[Count], tmpB = new float[Count];
    readonly Quaternion[] shownQ = new Quaternion[Bones], beforeQ = new Quaternion[Bones], dq = new Quaternion[Bones]; readonly Vector3[] shownP = new Vector3[Bones], beforeP = new Vector3[Bones], dp = new Vector3[Bones], fallR = new Vector3[Bones], fallRv = new Vector3[Bones], fallP = new Vector3[Bones], fallPv = new Vector3[Bones];
    float blendTime = 1f, blendLength = 1f, lastDt = Frame, rate = 1f, jolt, joltTime = 9f, aimE = Neutral, aimV, trail, trailV, sideTrail, sideTrailV, turnTime, turnRate = 1f, turnNow, facing_ = 1f, round, sweepTime, light_ = 1f; bool inTick, dead, dark; int sweepLeg;

    void Prepare()
    {
        animator = GetComponent<Animator>(); animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = false;       // evaluated by hand, so the order is always clip, blend, aim
        if (animator.runtimeAnimatorController == null) throw new Exception("Sentry Turret: no controller on the Animator. Run Tools > Sentry Turret > 1. Build clip controller, and assign SentryTurret_Clips.");
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;
        for (int i = 0; i < Bones; i++) { bone[i] = Need(Names[i]); restQ[i] = shownQ[i] = beforeQ[i] = bone[i].localRotation; restP[i] = shownP[i] = beforeP[i] = bone[i].localPosition; }
        for (int i = 0; i < Bones; i++) { shownQ[i] = beforeQ[i] = Quaternion.identity; shownP[i] = beforeP[i] = Vector3.zero; }
        pin = bone[Tilt]; Muzzle = Need("Muzzle"); flashBone = Need("Flash"); axis = restP[Pan].y + restP[Gun].y; ceiling = Quaternion.Angle(Need("Base").localRotation, Quaternion.identity) > 45f;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) { if (r.name.StartsWith("MuzzleFlash")) flashRenderer = r; else renderers.Add(r); if (r.name.StartsWith("Barrel")) { barrelRenderer = r; barrelNormal = r.sharedMaterial; } }
        if (flashRenderer != null) flashRenderer.enabled = false; FindLights();
    }

    Transform Need(string n) { Transform t = Find(transform, n); if (t == null) throw new Exception("Sentry Turret: no bone called " + n + " under " + name); return t; }
    static Transform Find(Transform t, string n)
    {
        if (t.name == n) return t;
        for (int i = 0; i < t.childCount; i++) { Transform f = Find(t.GetChild(i), n); if (f != null) return f; }
        return null;
    }

    /// <summary>Which side is it on? The model is turned round for the right wall, never mirrored. On a ceiling it always stands the same way and the head does the turning.</summary>
    void Place()
    {
        placed = true; Mount m = mount; bool toLeft = Mathf.Cos(aim / Deg) < -0.05f;
        if (m == Mount.Auto) m = ceiling ? Mount.Ceiling : Mathf.Cos((enemy != null ? enemy.AimAngle : aim) / Deg) < 0f ? Mount.RightWall : Mount.LeftWall;       // on its first frame AimAngle is still straight out of the wall
        if ((m == Mount.Ceiling) != ceiling) Debug.LogWarning("[Sentry Turret] " + name + " is the " + (ceiling ? "ceiling" : "wall") + " model on a " + (ceiling ? "wall" : "ceiling") + ". Use SentryTurret_" + (ceiling ? "Wall" : "Ceiling") + ".fbx.", this);
        left = m == Mount.RightWall; back = ceiling && toLeft; round = back ? 180f : 0f; facing_ = back ? -1f : 1f; turning = false; sweepLeg = back ? 4 : 0; sweepTime = 0f;
        aimE = GoalNow(0f); aimV = 0f; Clip = null; Play(mood == EnemyBase.State.Patrol ? "Guard" : "Track");
    }

    /// <summary>+1 when the barrel sits to the left of its own line of fire, seen by the viewer. On a wall it is above the pin, under a ceiling below it.</summary>
    float Side(bool toLeft) { return toLeft == ceiling ? 1f : -1f; }
    static float Wrap(float a) { return Mathf.Repeat(a + 180f, 360f) - 180f; }
    /// <summary>Degrees below level, seen from a turret that faces this way.</summary>
    static float Elevation(float world, bool toLeft) { return toLeft ? Wrap(world - 180f) : Wrap(-world); }
    /// <summary>What Head_Tilt can do, as degrees below level. part: 0 facing its front, 1 facing back (ceiling only).</summary>
    void Limits(float part, out float lo, out float hi) { if (!ceiling) { lo = 0f; hi = 90f; } else { lo = -40f - 5f * part; hi = downOnTheRight + (75f - downOnTheRight) * part; } }

    // ------------------------------------------------------------------ where it wants to point

    bool Sweeps { get { return ownSweep && mood == EnemyBase.State.Patrol; } }

    /// <summary>The guard sweep: slow start, steady speed, soft stop, a short wait. Under a ceiling it goes down to the floor, swings round and watches the other side too.</summary>
    float Sweep(float dt)
    {
        const float Move = 2.7f, Wait = 0.75f; bool holds = !(Is("Guard") || Is("Lost")); if (!holds) sweepTime += dt; float total = Move + Wait;
        if (!ceiling) { if (sweepTime > total) { sweepTime -= total; sweepLeg ^= 1; } float a = sweepLeg == 0 ? 10f : 62f, b = sweepLeg == 0 ? 62f : 10f; return a + (b - a) * Glide(sweepTime / Move); }
        // legs under a ceiling: 0 down, 1 (turn) up on the back, 2 down again, 3 (turn) up on the front
        bool turnLeg = false; if (sweepTime > total) { sweepTime -= total; sweepLeg = (sweepLeg + 1) % 4; turnLeg = sweepLeg == 1 || sweepLeg == 3; }
        if (sweepLeg == 4) sweepLeg = 1; bool wantBack = sweepLeg == 1 || sweepLeg == 2; if ((turnLeg || back != wantBack) && !turning && back != wantBack) StartTurn(wantBack, 0.85f);
        return sweepLeg % 2 == 0 ? 14f + 60f * Glide(sweepTime / Move) : 74f - 60f * Glide((sweepTime - 0.55f) / (Move - 0.55f));
    }
    static float Glide(float t) { t = Mathf.Clamp01(t); const float r = 0.24f; float v = 1f / (1f - r); return t < r ? Ramp(t / r) * r * v : t > 1f - r ? 1f - Ramp((1f - t) / r) * r * v : (t - r * 0.5f) * v; }
    static float Ramp(float u) { return u * u * u * (1f - 0.5f * u); }

    float GoalNow(float dt)
    {
        if (Sweeps) return Sweep(dt);
        if (!ceiling) return Mathf.Clamp(Elevation(aim, left), 0f, 90f);
        float here = Elevation(aim, back), there = Elevation(aim, !back); bool may = mood != EnemyBase.State.Attack && mood != EnemyBase.State.Stunned && mood != EnemyBase.State.Dead;
        if (may && Mathf.Abs(here) > 100f && Mathf.Abs(there) < Mathf.Abs(here)) { StartTurn(!back, mood == EnemyBase.State.Telegraph ? 1.7f : 1f); here = there; }
        return Mathf.Clamp(here, back ? -45f : -40f, back ? 75f : downOnTheRight);
    }

    /// <summary>Swings round. In the middle of a turn it can change its mind: it slows down and goes back the way it came.</summary>
    void StartTurn(bool toBack, float speed) { if (!turning) { turnTime = 0f; turnNow = speed; } else turnTime = clips["CeilingTurn_FrontToBack"].length - turnTime; if (turning) turnNow = -turnNow; turning = true; back = toBack; turnRate = speed; }

    static void Spring(ref float v, ref float speed, float to, float w, float z, float dt) { int n = Mathf.Max(1, (int)(dt / 0.006f + 0.99f)); float h = dt / n; for (int i = 0; i < n; i++) { speed += (w * w * (to - v) - 2f * z * w * speed) * h; v += speed * h; } }

    void Aim(float dt)
    {
        float goal = GoalNow(dt); bool sharp = mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack;
        if (sharp) Spring(ref aimE, ref aimV, goal, 23f, 1f, dt); else Spring(ref aimE, ref aimV, goal, 13f, 0.78f, dt);        // heavy: slow to start, settles once. In the warning it closes in exactly
        float turnSpeed = 0f;
        if (turning)
        {
            if (mood == EnemyBase.State.Attack) turnRate = Mathf.Max(turnRate, 2.6f);
            AnimationClip c = clips[back ? "CeilingTurn_FrontToBack" : "CeilingTurn_BackToFront"]; float was = round; turnNow = Mathf.MoveTowards(turnNow, turnRate, 9f * dt); turnTime = Mathf.Clamp(turnTime + dt * turnNow, 0f, c.length);
            Sample(c, turnTime); round = Mathf.Repeat(-Angle(Bone(Pan).y, Bone(Pan).w) + 5f, 360f) - 5f; facing_ = Mathf.Clamp(-2f * Mathf.Atan2(Bone(Tilt).x, Bone(Tilt).w) * Deg / Neutral, -1f, 1f); turnSpeed = (round - was) / dt;
            if (turnTime >= c.length) { turning = false; round = back ? 180f : 0f; facing_ = back ? -1f : 1f; }
        }
        Spring(ref trail, ref trailV, -Mathf.Clamp(aimV * 0.075f, -16f, 16f), 17f, 0.42f, dt); Spring(ref sideTrail, ref sideTrailV, Mathf.Clamp(turnSpeed * 0.05f, -14f, 14f), 17f, 0.42f, dt);         // the antenna comes last
    }

    // ------------------------------------------------------------------ clips

    static readonly Dictionary<string, float> Blend = new Dictionary<string, float>
    {
        { "Burst_Windup", 0.14f }, { "Burst", 0.06f }, { "Burst_Cooldown", 0.12f }, { "Hit_Front", 0.08f }, { "Hit_Back", 0.08f }, { "Hit_Below", 0.08f }, { "Hit_Heavy", 0.10f }, { "Stun_Start", 0.18f }, { "Stun_Hit_A", 0.09f }, { "Stun_Hit_B", 0.09f }, { "Breakout", 0.14f },
        { "Guard", 0.40f }, { "Track", 0.34f }, { "Idle", 0.45f }, { "Stun_Loop", 0.24f }, { "Lost", 0.26f }, { "Idle_ScanCargo", 0.30f }, { "Idle_ScanCargo_Start", 0.34f }, { "Idle_ScanCargo_End", 0.34f }, { "Idle_SelfCheck", 0.34f }
    };

    /// <summary>How much of the real aim a moment of a clip takes: 1 = it is a movement around the aim, 0 = it is a fixed pose (hanging in a stun, its idles).</summary>
    static float Part(string clip, float t)
    {
        if (clip.StartsWith("Idle_ScanCargo_I")) return Step(t, 0.10f, 0.42f);
        if (clip.StartsWith("Idle_SelfCheck")) return 1f - Step(t, 1.8f, 2.7f) + Step(t, 4.2f, 5.0f);
        if (clip.StartsWith("Stun_End")) return Step(t, 0.06f, 0.36f);
        if (clip.StartsWith("Breakout")) return Step(t, 0.50f, 0.80f);
        return clip.StartsWith("Idle") || clip.StartsWith("Stun") ? 0f : 1f;
    }
    static float Step(float t, float a, float b) { float k = Mathf.Clamp01((t - a) / (b - a)); return k * k * (3f - 2f * k); }

    void Play(string clip, string then = null, float at = 0f)
    {
        AnimationClip a; if (ceiling && clips.ContainsKey(clip + "_Ceiling")) clip += "_Ceiling"; if (!clips.TryGetValue(clip, out a)) { Debug.LogWarning("Sentry Turret has no clip called " + clip, this); return; }
        next = then; rate = 1f; string from = Clip; Clip = clip; ClipTime = at;
        if (from == null) { Pose(clip, at, x); for (int i = 0; i < Count; i++) { x1[i] = x2[i] = x[i]; off[i] = offSpeed[i] = 0f; } blendTime = blendLength = 1f; return; }
        float T; if (!Blend.TryGetValue(clip.Replace("_Ceiling", ""), out T)) T = 0.20f; float g = Frame / Mathf.Max(lastDt, 1e-4f), part = Part(clip, at); Pose(clip, at + Frame, tmpB); Pose(clip, at, tmpA);
        T = Mathf.Max(T, Mathf.Min(0.36f, Mathf.Abs(x1[Down] - tmpA[Down]) / 230f));         // out of a pose that is far away it takes a little longer: the head is heavy
        for (int i = 0; i < Count; i++)
        {
            float speed = (x1[i] - x2[i]) * g, now = inTick ? x1[i] + speed * lastDt / Frame : x1[i];       // one clip ran out during this frame: the next one starts where the old one would be now
            float cap = i == Slide ? 0.02f : 26f, d = now - tmpA[i], v = (speed - (tmpB[i] - tmpA[i])) / Frame; if (i == Down) v -= part * aimV;
            float sign = d >= 0f ? 1f : -1f, along = Mathf.Clamp(v * sign, -Mathf.Max(2.5f * Mathf.Abs(d), cap) / T, cap / T); off[i] = d; offSpeed[i] = along * sign;
        }
        blendTime = 0f; blendLength = T;
    }

    void Sample(AnimationClip c, float t)
    {
        t = c.isLooping ? Mathf.Repeat(t, c.length) : Mathf.Clamp(t, 0f, c.length); for (int i = 0; i < Bones; i++) { bone[i].localRotation = restQ[i]; bone[i].localPosition = restP[i]; }
        animator.Play(c.name, 0, Mathf.Min(t / c.length, 0.99999f)); animator.Update(0f);
    }
    Quaternion Bone(int i) { return Short(Quaternion.Inverse(restQ[i]) * bone[i].localRotation); }
    static float Angle(float s, float w) { return 2f * Mathf.Atan2(s, w) * Deg; }

    /// <summary>A clip at a moment, on the real aim.</summary>
    void Pose(string clip, float t, float[] o)
    {
        Sample(clips[clip], t); float s = clip.EndsWith("_Ceiling") ? -1f : 1f; Quaternion a = Bone(Tilt), b = Bone(Pan), m = Bone(Ant1), n = Bone(Ant2);
        o[Down] = s * Angle(a.x, a.w) + Part(clip, Mathf.Min(t, clips[clip].length)) * (aimE - Neutral); o[Turn] = s * Angle(b.y, b.w); o[Slide] = bone[Pan].localPosition.z - restP[Pan].z;
        o[A1] = s * Angle(m.x, m.w); o[A2] = s * Angle(n.x, n.w); o[Z1] = -s * Angle(m.z, m.w); o[Z2] = -s * Angle(n.z, n.w);
    }

    void Tick(float dt)
    {
        if (HasExploded) { Lights(dt); return; }
        if (!dead) { Settle(dt); Aim(dt); }
        AnimationClip c = clips[Clip]; float step = dt * rate, before = ClipTime;
        if (Clip == "Burst" && shotsCalled && shots < 3 && shots > 0 && mood == EnemyBase.State.Attack) step = Mathf.Min(step, Mathf.Max(0f, shots * ShotEvery - 0.004f - ClipTime));          // the next kick waits for its shot
        ClipTime += step; lastDt = dt; inTick = true; int guard = 0;
        while (!c.isLooping && ClipTime >= c.length - 1e-4f && guard++ < 3 && !HasExploded) { string was = Clip; float past = Mathf.Clamp(ClipTime - c.length, 0f, dt); Over(); if (Clip == was) { ClipTime = Mathf.Min(ClipTime, c.length); break; } ClipTime += past; c = clips[Clip]; }
        inTick = false; if (HasExploded) { Lights(dt); return; }
        if (dead) { ShowDeath(dt); Lights(dt); Flash(dt); Glow(); return; }
        if (Is("Breakout") && !steamed && ClipTime >= 0.35f) { steamed = true; SteamBurst?.Invoke(); }

        Pose(Clip, ClipTime, x); blendTime += dt; float ka, kb; Fade(blendTime, blendLength, out ka, out kb);
        for (int i = 0; i < Count; i++) { if (ka > 0f) x[i] += off[i] * ka + offSpeed[i] * kb; x2[i] = x1[i]; x1[i] = x[i]; }
        Write(dt);
        Lights(dt); Flash(dt);
        Glow();
    }

    /// <summary>Orange only for the attack: during the warning and the burst.</summary>
    void Glow()
    {
        if (barrelAlert != null && barrelRenderer != null) { Material m = mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack ? barrelAlert : barrelNormal; if (barrelRenderer.sharedMaterial != m) barrelRenderer.sharedMaterial = m; }
    }

    /// <summary>Puts the pose on the bones, inside the limits of the model.</summary>
    void Write(float dt)
    {
        float down = x[Down], side = x[Turn], slide = x[Slide];
        if (joltTime < 0.5f) { joltTime += dt; float k = Mathf.Clamp01(joltTime / 0.42f), j = 6.75f * k * (1f - k) * (1f - k); side += 9f * j; slide += jolt * 0.02f * j; }          // hit during a warning: the head gives to the side, its line stays
        // the head stops at its limit. A kick that wants to go further presses it down into the bracket instead, so it stays visible when it aims level
        float part = (1f - facing_) * 0.5f, lo, hi; Limits(part, out lo, out hi);
        if (down < lo) { float d = lo - down; down = lo + 0.3f * d * d / (d + 8f); } else if (down > hi) down = hi;
        float room = ceiling ? 0.055f - Mathf.Clamp01((down - (82f - 20f * part)) / (8f + 5f * part)) * (0.025f + 0.02f * part) : 0.030f + 0.005f * Mathf.Min(5f, down) - 0.003f * Mathf.Max(0f, 1f - down * 0.1f) * Mathf.Abs(side);         // how far it can slide back before it touches the wall, the ceiling or the bracket
        slide = Mathf.Clamp(slide, -room, 0.02f);
        if (!ceiling) { float most = down < 10f ? 12f + 3.4f * down : down < 50f ? 46f + 3.35f * (down - 10f) : 180f; side = Mathf.Clamp(side, -most, most); }
        else if (part > 0f) { float most = 180f - part * (175f - 55f * Mathf.Clamp01((74f - down) / 16f) - 120f * Mathf.Clamp01((58f - down) / 14f)); side = Mathf.Clamp(side, -most, most); }        // facing back and far down: the head would touch the bracket
        float s = ceiling ? -1f : 1f, f = ceiling ? facing_ : left ? -1f : 1f, a = x[A1] + x[A2] + trail, z = x[Z1] + x[Z2] + sideTrail * f; a = 46f * Tanh(a / 46f); float a1 = 15f * Tanh(a * 0.4f / 15f), z1 = 0.4f * z;
        Set(Tilt, Turned(s * down * (ceiling ? facing_ : 1f), Vector3.right)); Set(Pan, Turned(s * (round + side * f), Vector3.up)); Set(Front, Quaternion.identity); Set(Gun, Quaternion.identity);
        Set(Ant1, Turned(s * a1, Vector3.right) * Turned(-s * z1 * f, new Vector3(0f, 0f, 1f))); Set(Ant2, Turned(s * (a - a1), Vector3.right) * Turned(-s * (z - z1) * f, new Vector3(0f, 0f, 1f)));
        dp[Pan] = new Vector3(0f, 0f, slide * (ceiling ? facing_ : 1f)); Apply();
    }
    void Set(int i, Quaternion a) { dq[i] = a; dp[i] = Vector3.zero; }
    static Quaternion Turned(float a, Vector3 v) { return Quaternion.AngleAxis(a, v); }
    static float Tanh(float v) { float e = Mathf.Exp(2f * Mathf.Clamp(v, -8f, 8f)); return (e - 1f) / (e + 1f); }

    void Apply()
    {
        transform.localRotation = (transform.parent == null ? Quaternion.identity : Quaternion.Inverse(transform.parent.rotation)) * Quaternion.AngleAxis(left ? -90f : 90f, Vector3.up);
        for (int i = 0; i < Bones; i++) { beforeQ[i] = shownQ[i]; beforeP[i] = shownP[i]; shownQ[i] = dq[i]; shownP[i] = dp[i]; bone[i].localRotation = restQ[i] * dq[i]; bone[i].localPosition = restP[i] + dp[i]; }
    }

    // ------------------------------------------------------------------ deaths: here pieces come off, so the whole pose is blended bone by bone

    void PlayDeath(string clip, float T)
    {
        if (ceiling && clips.ContainsKey(clip + "_Ceiling")) clip += "_Ceiling"; if (!clips.ContainsKey(clip)) { Debug.LogWarning("Sentry Turret has no clip called " + clip, this); return; }
        next = null; rate = 1f; Clip = clip; ClipTime = 0f; float g = Frame / Mathf.Max(lastDt, 1e-4f); var q1 = new Quaternion[Bones]; var p1 = new Vector3[Bones];
        ReadDeath(Frame); Array.Copy(dq, q1, Bones); Array.Copy(dp, p1, Bones); ReadDeath(0f);
        for (int i = 0; i < Bones; i++)
        {
            Quaternion d = Short(shownQ[i] * Quaternion.Inverse(dq[i])), d2 = Exp(Log(Short(shownQ[i] * Quaternion.Inverse(beforeQ[i]))) * g) * shownQ[i] * Quaternion.Inverse(q1[i]); if (d.x * d2.x + d.y * d2.y + d.z * d2.z + d.w * d2.w < 0f) d2 = Minus(d2);
            fallR[i] = Log(d); fallRv[i] = Calm_(fallR[i], (Log(d2) - fallR[i]) * (1f / Frame), T, 0.4f); fallP[i] = shownP[i] - dp[i]; fallPv[i] = Vector3.zero;
        }
        blendTime = 0f; blendLength = T; dead = true;
    }

    void ReadDeath(float t)
    {
        Sample(clips[Clip], t); bool far = ceiling ? facing_ < 0f : left; Quaternion half = Quaternion.AngleAxis(180f, Vector3.up), un = Quaternion.Inverse(half);
        for (int i = 0; i < Bones; i++) { Quaternion a = Bone(i); Vector3 b = bone[i].localPosition - restP[i]; dq[i] = far ? new Quaternion(a.x, -a.y, -a.z, a.w) : a; dp[i] = far ? new Vector3(-b.x, b.y, b.z) : b; }        // what leans towards the camera does so on both sides
        if (ceiling && facing_ < 0f) { dq[Tilt] = half * dq[Tilt] * un; dp[Tilt] = half * dp[Tilt]; dq[Pan] = half * dq[Pan]; dp[Pan] = half * dp[Pan]; }
    }

    void ShowDeath(float dt)
    {
        ReadDeath(ClipTime); blendTime += dt; float ka, kb; Fade(blendTime, blendLength, out ka, out kb);
        if (ka > 0f) for (int i = 0; i < Bones; i++) { dq[i] = Exp(fallR[i] * ka + fallRv[i] * kb) * dq[i]; dp[i] += fallP[i] * ka + fallPv[i] * kb; }
        Apply();
    }

    void Explode()
    {
        if (HasExploded) return; HasExploded = true; ShowDeath(0f); Vector3 a = bone[Pan].TransformPoint(new Vector3(0f, 0.22f, -0.08f)), b = bone[Front].position; bool two = !Clip.StartsWith("Death_TornOff"); if (!two) a = bone[Pan].TransformPoint(new Vector3(0f, 0.22f, 0.02f));
        if (hideWhenExploded) bone[Pan].localScale = new Vector3(1e-4f, 1e-4f, 1e-4f);         // plate, bracket and the torn cables stay
        ExplodeNow?.Invoke(a); if (two) ExplodeNow?.Invoke(b);
    }

    void Restore()
    {
        HasExploded = dead = deathChosen = false; death = null; bone[Pan].localScale = new Vector3(1f, 1f, 1f); light_ = 1f; hitGap = sinceHit = 9f; byForge = false; joltTime = 9f; for (int i = 0; i < Bones; i++) { shownQ[i] = beforeQ[i] = Quaternion.identity; shownP[i] = beforeP[i] = Vector3.zero; }
        round = back ? 180f : 0f; facing_ = back ? -1f : 1f; turning = false; Clip = null; aimE = Mathf.Clamp(aimE, 10f, 74f); aimV = trail = trailV = 0f; Play("Guard");
    }

    // ------------------------------------------------------------------ muzzle flash and chip light

    void Flash(float dt)
    {
        if (flashRenderer == null) return; bool on = flash > 0f; if (flashRenderer.enabled != on) flashRenderer.enabled = on; if (!on) return;
        float k = flash / 0.06f, s = 0.55f + 0.45f * k; flashBone.localScale = new Vector3(s, s, s * (0.8f + 0.2f * k)); flash -= dt;
    }

    struct Lamp { public Renderer r; public int slot; public Color full; }
    readonly List<Lamp> lamps = new List<Lamp>(); MaterialPropertyBlock block;
    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in renderers) { Material[] m = r.sharedMaterials; for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i].name.StartsWith("M_Turret_ChipLight") && m[i].HasProperty("_EmissionColor")) lamps.Add(new Lamp { r = r, slot = i, full = m[i].GetColor("_EmissionColor") }); }
    }
    /// <summary>0 = out, 1 = normal. The red chip light goes out when it dies.</summary>
    public float LightLevel { get { return light_; } }
    void Lights(float dt)
    {
        float to = !dead ? 1f : Clip.StartsWith("Death_Quick") ? 0f : 1f - Mathf.Clamp01((ClipTime - 0.15f) / 0.45f); light_ = Mathf.MoveTowards(light_, to, dt / 0.12f); bool all = light_ >= 1f; if (all && !dark) return;
        foreach (Lamp l in lamps) { block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * light_); l.r.SetPropertyBlock(all ? null : block, l.slot); }
        dark = !all;
    }

    // ------------------------------------------------------------------ the mathematics of the blend (as in SparkAnimator and ForgeAnimator)

    /// <summary>Weights for the old pose (a) and its speed (b). Both end softly at zero.</summary>
    static void Fade(float time, float length, out float a, out float b) { float k = Mathf.Min(1f, time / length), c = (1f - k) * (1f - k) * (1f - k); a = c * (1f + 3f * k + 6f * k * k); b = c * k * (1f + 3f * k) * length; }
    /// <summary>The speed the old movement may keep: enough to flow on, never so much that it runs past the new pose.</summary>
    static Vector3 Calm_(Vector3 d0, Vector3 v, float T, float cap)
    {
        float n = d0.magnitude; Vector3 d = n > 1e-7f ? d0 * (1f / n) : Vector3.zero; float a = Vector3.Dot(v, d); Vector3 o = v - d * a; a = Mathf.Clamp(a, -Mathf.Max(2.5f * n, cap) / T, cap / T);
        return d * a + o * Mathf.Min(1f, cap / T / Mathf.Max(o.magnitude, 1e-9f));
    }
    static Quaternion Minus(Quaternion a) { return new Quaternion(-a.x, -a.y, -a.z, -a.w); }
    static Quaternion Short(Quaternion a) { return a.w < 0f ? Minus(a) : a; }
    static Vector3 Log(Quaternion a) { float n = Mathf.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z), k = n > 1e-7f ? 2f * Mathf.Atan2(n, a.w) / n : 2f; return new Vector3(a.x * k, a.y * k, a.z * k); }
    static Quaternion Exp(Vector3 v) { float a = v.magnitude, k = a > 1e-7f ? Mathf.Sin(a * 0.5f) / a : 0.5f; return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(a * 0.5f)); }
}
