using System;
using System.Collections.Generic;
using Metroidvania.Combat;
using Metroidvania.Enemies;
using UnityEngine;

/// <summary>
/// Shows the Inspection Drone's clips. Put it on the model, and put the model directly under the InspectionDrone prefab (next to "Visual", not inside it).
///
/// It follows the drone by itself: it reads the state and facing of the EnemyBase above it, the AirborneBody, and hits and blocks.
/// That is the same on the host and on the partner's screen, so it needs no network code. The one thing you have to pass is the beam angle: SetAim, from InspectionDrone.ShowAim.
/// Without an EnemyBase above it (the test scene) you drive it with Show(...).
///
/// It only shows. It never moves the game object, never decides damage and never decides who is spotted.
/// The clips leave these free, and this script does them: spinning the rotors, aiming the camera, the beam's length and width, the dive's angle,
/// the antenna rising during the countdown, leaning with the speed, the turn towards the game camera, and staying above the floor.
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(100)]        // after the drone has moved this frame
[DisallowMultipleComponent]
public class InspectionDroneAnimator : MonoBehaviour
{
    /// <summary>How a dive ended.</summary>
    public enum DiveEnd { Missed, HitFloor, Blocked }
    /// <summary>The three deaths. LostRotor falls to the floor before it explodes; lower than 1.3 m above the floor it is CutInHalf instead.</summary>
    public enum Death { CutInHalf, LostRotor, Quick }
    /// <summary>What it does while nothing happens.</summary>
    public enum Calm { Search, Rest, Inspect }

    /// <summary>The number the new alarm state should have in EnemyBase.State: add "Alarm" at the end of that list and this works by itself.</summary>
    public const EnemyBase.State AlarmState = (EnemyBase.State)11;

    [Header("Looks")]
    [Tooltip("Degrees it is turned towards the game camera, so both rotors and the front show. The beam still points exactly along the gameplay plane. 0 = pure side view.")]
    [SerializeField, Range(0f, 45f)] float turnToCamera = 28f;
    [Tooltip("Hide the model on the frame it explodes. It comes back when the drone respawns.")]
    [SerializeField] bool hideWhenExploded = true;

    [Header("Floor and beam")]
    [Tooltip("Your solid layers (Default and Ground). They stop the beam, and the model never sinks into them.")]
    [SerializeField] LayerMask solidLayers = 1 | 1 << 6;
    [SerializeField, Min(0.1f)] float beamLength = 6f;
    [Tooltip("1 = the width it was modelled with, at every length.")]
    [SerializeField, Min(0f)] float beamWidth = 1f;

    [Header("Times (keep them the same as your own settings)")]
    [Tooltip("EnemyData: Telegraph Time. The wind-up is fitted to it.")]
    [SerializeField, Min(0.1f)] float warningTime = 0.6f;
    [Tooltip("How long it calls before the alarm goes off.")]
    [SerializeField, Min(0.1f)] float alarmTime = 1.5f;
    [Tooltip("Only used while your code does not call SetCountdown, for example on the partner's screen: seconds from being spotted to the alarm.")]
    [SerializeField, Min(0.1f)] float countdownTime = 10f;
    [Tooltip("Slower than this is hovering, in m/s.")]
    [SerializeField, Min(0f)] float hoverSpeed = 0.6f;

    // ------------------------------------------------------------------ what it tells you

    /// <summary>The alarm goes off: last frame of Alarm_Start. Raised on every machine, so spawn enemies on the host only.</summary>
    public event Action AlarmGoesOff;
    /// <summary>Put the explosion here, now: last frame of every death. The point is the middle of the wreck.</summary>
    public event Action<Vector3> ExplodeNow;

    public string Clip { get; private set; }
    public float ClipTime { get; private set; }
    /// <summary>1 = right, -1 = left: the way the model faces on screen. It follows your facing with a turn.</summary>
    public int Facing { get; private set; } = 1;
    /// <summary>0 = just spotted, 1 = it calls the alarm. For the blinking chip light and the siren.</summary>
    public float Countdown { get; private set; }
    public bool HasExploded { get; private set; }
    /// <summary>Middle of the lens in the world: where the beam starts.</summary>
    public Vector3 LensPoint { get { return lens.position; } }
    /// <summary>The way the lens points in the world.</summary>
    public Vector3 LensDirection { get { return lens.forward; } }
    /// <summary>0 = dark, 1 = normal. The lens goes dark just before it explodes.</summary>
    public float LensLevel { get { return light_; } }

    // ------------------------------------------------------------------ calls

    /// <summary>Where the beam points, in degrees (0 = right, -90 = straight down): the same number as EnemyBase.AimAngle. Call it every frame on every machine: InspectionDrone.ShowAim does.</summary>
    public void SetAim(float worldAngle) { aim = worldAngle; if (!aimGiven) { aimGiven = true; elevation = Elevation(); elevationSpeed = 0f; } }

    /// <summary>0 to 1. Call it every frame while your countdown runs. If you do not, it counts by itself.</summary>
    public void SetCountdown(float part) { Countdown = Mathf.Clamp01(part); countdownGiven = 0.5f; }

    /// <summary>What it does while it is calm: search with its beam (default), just hover, or its old job, inspecting a crate 0.9 m in front of it and below.</summary>
    public void SetCalm(Calm what) { calm = what; }

    /// <summary>One slow look to each side. Only while it hovers and rests.</summary>
    public void LookAround() { if (Clip == "Idle") Play("Idle_LookAround"); }

    /// <summary>How the dive ended. Call it when the dive is over, before or in the same frame as Recover. If you do not call it, the script works it out:
    /// blocked if Shield Brace stopped it, the floor if there is a floor right below, otherwise a miss.</summary>
    public void EndDive(DiveEnd how) { diveEnd = how; if (mood == EnemyBase.State.Recover && diving) { diving = false; Play(EndClip(how)); } }

    /// <summary>Which death to show next. Call it before or in the same frame as the drone dies. If you do not, it is Quick during an air combo, and otherwise CutInHalf and LostRotor in turn.</summary>
    public void SetDeath(Death how) { death = how; }

    /// <summary>A hit. pushedForward = it came from behind. The script hears hits by itself; this is for the test scene.</summary>
    public void Hit(bool pushedForward = false) { hit = pushedForward ? 2 : 1; }

    /// <summary>Drives it without an EnemyBase: the same things that arrive over the network. Call it every frame.</summary>
    public void Show(EnemyBase.State state, int facing, bool stunned = false, AirborneBody.AirState air = AirborneBody.AirState.None)
    {
        wantedFacing = facing >= 0 ? 1 : -1;
        EnemyBase.State now = state; if (now == EnemyBase.State.Airborne) now = EnemyBase.State.Chase; if (now == EnemyBase.State.TurnPause) now = EnemyBase.State.Patrol;
        if (state != EnemyBase.State.Dead) { if (air != AirborneBody.AirState.None) now = EnemyBase.State.Airborne; else if (stunned) now = EnemyBase.State.Stunned; }
        else air = AirborneBody.AirState.None;
        bool pushed = false; int h = hit; hit = 0;
        if (now != mood) { EnemyBase.State before = mood; mood = now; pushed = Enter(before, now, air, h); }
        else if (now == EnemyBase.State.Airborne && air != airNow) pushed = EnterAir(airNow, air);
        airNow = air;
        if (h != 0 && !pushed) TakeHit(h);
    }

    /// <summary>Faces this way at once, without a turn.</summary>
    public void SnapFacing(int facing) { wantedFacing = Facing = facing >= 0 ? 1 : -1; Clip = null; Neutral(true); }

    // ------------------------------------------------------------------ following the drone

    EnemyBase enemy; AirborneBody body_; Health health;
    float aim = -45f, countdownGiven; bool aimGiven; int hit, wantedFacing = 1, deaths; Calm calm; DiveEnd? diveEnd; Death? death; bool diving, lying, alarmed;
    EnemyBase.State mood = EnemyBase.State.Patrol; AirborneBody.AirState airNow; string next; Vector3 lastPosition; Vector2 speed, push; float airHitSide = 1f, sinceAir = 9f;

    void Awake()
    {
        enemy = GetComponentInParent<EnemyBase>();
        if (enemy != null)
        {
            body_ = enemy.GetComponent<AirborneBody>(); health = enemy.GetComponent<Health>();
            if (transform.parent != enemy.transform) Debug.LogWarning("[Inspection Drone] Put the model directly under " + enemy.name + ", next to Visual. Inside Visual it is mirrored, squashed and switched off when the drone dies.", this);
        }
        Prepare();
    }

    void OnEnable()
    {
        lastPosition = transform.position; speed = Vector2.zero;
        if (health != null) health.Damaged += OnDamaged;
        DamageSystem.BlockedHit += OnBlocked;
        if (enemy != null) SnapFacing(enemy.Facing); else if (Clip == null) Neutral(true);
    }

    void OnDisable()
    {
        if (health != null) health.Damaged -= OnDamaged;
        DamageSystem.BlockedHit -= OnBlocked;
    }

    void OnDamaged(DamageInfo info) { Hit(info.Direction.x * Facing > 0.01f); }

    // The dive ran into Shield Brace. On the partner's screen the hit may not say who gave it, so the nearest blocked player counts.
    void OnBlocked(Hurtbox target, DamageInfo info)
    {
        bool late = mood == EnemyBase.State.Recover && ClipTime < 0.25f && (Clip == "Dive_PullOut" || Clip == "Dive_HitFloor");      // online the state can arrive first
        if (enemy == null || mood != EnemyBase.State.Attack && !late) return;
        if (info.Source != enemy.gameObject && (info.Source != null || target == null || Vector3.Distance(target.transform.position, transform.position) > 2.5f)) return;
        if (late) Play("Dive_Blocked", "Recover"); else diveEnd = DiveEnd.Blocked;
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
        if (enemy != null)
        {
            if (!aimGiven && enemy.enabled) aim = enemy.AimAngle;
            AirborneBody.AirState air = body_ == null ? AirborneBody.AirState.None : body_.IsPredicting ? body_.State : body_.HostState ?? body_.State;
            Show(enemy.CurrentState, enemy.Facing, enemy.IsStunned, air);
        }
        Vector3 moved = transform.position - lastPosition; lastPosition = transform.position;
        Vector2 v = moved.magnitude > 2f ? Vector2.zero : new Vector2(moved.x, moved.y) * (1f / dt);
        push = Vector2.Lerp(push, (v - speed) * (1f / dt), 1f - Mathf.Exp(-12f * dt)); speed = Vector2.Lerp(speed, v, 1f - Mathf.Exp(-22f * dt));
        Count(dt); sinceAir = mood == EnemyBase.State.Airborne ? 0f : sinceAir + dt;
        Tick(dt);
    }

    void Count(float dt)
    {
        countdownGiven -= dt; if (countdownGiven > 0f) return;
        if (mood == EnemyBase.State.Patrol || mood == EnemyBase.State.Dead || alarmed) Countdown = 0f;
        else if (mood == AlarmState) Countdown = 1f;
        else Countdown = Mathf.Min(1f, Countdown + dt / countdownTime);
    }

    // ------------------------------------------------------------------ from states to clips

    bool Alert { get { return mood != EnemyBase.State.Patrol; } }

    /// <summary>A new state. Returns true if it already shows the hit that came with it.</summary>
    bool Enter(EnemyBase.State from, EnemyBase.State to, AirborneBody.AirState air, int h)
    {
        if (from == EnemyBase.State.Dead) { HasExploded = false; diving = lying = alarmed = false; death = null; diveEnd = null; loose = false; fall = fallSpeed = spinFrom = broken = 0f; dark = false; foreach (Renderer r in renderers) r.enabled = true; Facing = wantedFacing; Clip = null; Neutral(true); if (to == EnemyBase.State.Patrol) return false; }
        if (to == EnemyBase.State.Dead) { Die(from == EnemyBase.State.Airborne || sinceAir < 0.3f); return true; }
        if (to == EnemyBase.State.Airborne) return EnterAir(AirborneBody.AirState.None, air);
        bool wasLying = lying; lying = false; bool wasDiving = diving; diving = false;
        switch (to)
        {
            case EnemyBase.State.Patrol:
                alarmed = false;
                if (from == EnemyBase.State.Stunned) Play("Stun_End", "Lost"); else if (from == EnemyBase.State.Recover) Play("Recover_End", "Lost"); else if (wasLying) Play("Slam_LiftOff", "Lost"); else if (from == AlarmState) Play("Alarm_End", "Lost"); else Play("Lost");
                return false;
            case EnemyBase.State.Notice:
                Play(Clip != null && Clip.StartsWith("Idle_Inspect") && Clip != "Idle_Inspect_End" ? "Idle_Inspect_Interrupted" : "Spotted"); return false;
            case EnemyBase.State.Chase:
                if (from == EnemyBase.State.Recover) Play("Recover_End"); else if (from == EnemyBase.State.Stunned) Play("Stun_End"); else if (from == AlarmState) Play("Alarm_End"); else if (wasLying) Play("Slam_LiftOff"); else if (from == EnemyBase.State.Airborne) { if (Clip != "KnockedAway") Play("Stun_End"); } else if (from == EnemyBase.State.Patrol) Play("Spotted");
                return false;
            case EnemyBase.State.Telegraph: FaceNow(); Play("Dive_Windup"); rate = 0.6f / warningTime; diveEnd = null; return false;
            case EnemyBase.State.Attack: FaceNow(); Play("Dive"); diving = true; return false;
            case EnemyBase.State.Recover: if (wasDiving) Play(EndClip(diveEnd ?? Guess()), "Recover"); else Play("Recover"); diveEnd = null; return false;
            case EnemyBase.State.Stagger:
                if (from == AlarmState) Play("Alarm_Cancelled", "Stun_End"); else Play(h == 2 ? "Hit_Back" : "Hit_Front"); return true;
            case EnemyBase.State.Stunned: Play(from == AlarmState ? "Alarm_Cancelled" : "Stun_Start", "Stun_Loop"); return true;
        }
        if (to == AlarmState) { FaceNow(); Play("Alarm_Start", "Alarm_Loop"); rate = 1.5f / alarmTime; }
        return false;
    }

    bool EnterAir(AirborneBody.AirState from, AirborneBody.AirState to)
    {
        diving = false;
        switch (to)
        {
            case AirborneBody.AirState.Launched: Play(from == AirborneBody.AirState.Held ? "KnockedAway" : "Launched", from == AirborneBody.AirState.Held ? null : "Air_Held"); lying = false; return true;
            case AirborneBody.AirState.Held: if (from == AirborneBody.AirState.Launched) { if (Clip != "Launched") Play("Air_Held"); return true; } AirHit(); lying = false; return true;
            case AirborneBody.AirState.Slammed: Play("Slammed"); lying = false; return true;
            case AirborneBody.AirState.Recover: Play("Slam_Land"); lying = true; return true;
        }
        return false;
    }

    void AirHit() { airHitSide = -airHitSide; Play(airHitSide < 0f ? "Air_Hit_A" : "Air_Hit_B", "Air_Held"); }

    void TakeHit(int h)
    {
        if (mood == EnemyBase.State.Dead) return;
        if (mood == EnemyBase.State.Airborne) { if ((airNow == AirborneBody.AirState.Held || airNow == AirborneBody.AirState.Launched) && Clip != "KnockedAway") AirHit(); return; }
        // It keeps its promise: a hit does not stop a warning, a dive, a stun or the alarm. It only swings.
        if (mood == EnemyBase.State.Telegraph || mood == EnemyBase.State.Attack || mood == EnemyBase.State.Stunned || mood == AlarmState || Clip.StartsWith("Dive_")) { leanSpeed += h == 2 ? 110f : -110f; return; }
        Play(h == 2 ? "Hit_Back" : "Hit_Front");
    }

    DiveEnd Guess() { float y; return Floor(transform.position, 0.75f, out y) ? DiveEnd.HitFloor : DiveEnd.Missed; }
    static string EndClip(DiveEnd e) { return e == DiveEnd.Blocked ? "Dive_Blocked" : e == DiveEnd.HitFloor ? "Dive_HitFloor" : "Dive_PullOut"; }

    void Die(bool inCombo)
    {
        diving = lying = false; Death how = death ?? (inCombo ? Death.Quick : deaths % 2 == 0 ? Death.CutInHalf : Death.LostRotor); deaths++; death = null; fall = fallSpeed = 0f; float y;
        if (how == Death.LostRotor && Floor(transform.position, 1.3f, out y)) how = Death.CutInHalf;        // too low to fall
        if (how == Death.Quick) Play("Death_Quick"); else if (how == Death.CutInHalf) Play("Death_CutInHalf"); else Play("Death_LostRotor_Start", "Death_LostRotor_Fall");
    }

    void Explode()
    {
        if (HasExploded) return; HasExploded = true; Vector3 at = body.position;
        if (hideWhenExploded) foreach (Renderer r in renderers) r.enabled = false;
        ExplodeNow?.Invoke(at);
    }

    /// <summary>One clip is over: what follows by itself.</summary>
    void Over()
    {
        if (next != null) { string n = next; next = null; if (n == "Alarm_Loop") { alarmed = true; Play(n); AlarmGoesOff?.Invoke(); } else if (n == "Stun_Loop" && mood != EnemyBase.State.Stunned) Play("Stun_End"); else if (n == "Recover" && mood != EnemyBase.State.Recover) Neutral(true); else Play(n, n == "Stun_End" ? null : next); return; }
        switch (Clip)
        {
            case "Death_CutInHalf": case "Death_Quick": case "Death_LostRotor_Crash": Explode(); return;
            case "Dive_Windup": case "Slam_Land": return;              // holds its last pose
            case "Idle_LookAround": Play("Idle"); return;
            case "Idle_Inspect_Start": Play("Idle_Inspect_Loop"); return;
        }
        if (mood == EnemyBase.State.Dead) return;
        if (mood == EnemyBase.State.Airborne) { if (airNow != AirborneBody.AirState.Slammed && airNow != AirborneBody.AirState.Recover) Play("Air_Held"); return; }
        if (mood == EnemyBase.State.Recover) { Play("Recover"); return; }
        if (mood == EnemyBase.State.Stunned) { Play("Stun_Loop"); return; }
        Neutral(true);
    }

    static bool IsNeutral(string c) { return c == "Search" || c == "Idle" || c == "Idle_LookAround" || c == "Track" || c == "Fly" || c == "Fly_Fast" || c == "Fly_Start" || c == "Fly_Stop"; }
    static bool IsTurn(string c) { return c == "Turn_LeftToRight" || c == "Turn_RightToLeft"; }

    /// <summary>Hovering and flying: the clip that fits the speed. A change of facing is a turn.</summary>
    void Neutral(bool fresh)
    {
        if (!fresh && Facing != wantedFacing && Clip != "Idle_LookAround") { Facing = wantedFacing; Play(wantedFacing > 0 ? "Turn_LeftToRight" : "Turn_RightToLeft"); return; }
        float v = speed.x * Facing; string c = Clip;
        if (Alert) { string want = v > (c == "Fly_Fast" ? 2.9f : 3.5f) ? "Fly_Fast" : "Track"; if (fresh || c != want) Play(want); return; }
        string rest = calm == Calm.Search ? "Search" : "Idle";
        if (!fresh && calm == Calm.Inspect && c == "Idle" && Mathf.Abs(v) < 0.2f) { Play("Idle_Inspect_Start"); return; }
        if (fresh) { Play(v > 3.5f ? "Fly_Fast" : v > hoverSpeed * 1.5f ? "Fly" : rest); return; }
        switch (c)
        {
            case "Fly_Start": if (v < hoverSpeed * 0.5f && ClipTime > 0.2f) Play("Fly_Stop"); return;
            case "Fly_Stop": if (v > hoverSpeed * 1.5f && ClipTime > 0.35f && push.x * Facing > 0f) Play("Fly"); return;
            case "Fly": if (v > 3.5f) Play("Fly_Fast"); else if (v < hoverSpeed * 1.5f && push.x * Facing < 0f || v < hoverSpeed) { flare = 1f; Play("Fly_Stop"); } return;
            case "Fly_Fast": if (v < 2.9f) { flare = push.x * Facing < -4f ? 1.8f : 1f; Play(flare > 1f ? "Fly_Stop" : "Fly"); } return;
            case "Idle_LookAround": if (Mathf.Abs(v) > hoverSpeed) Play("Fly_Start"); return;
        }
        if (v > 3.5f) Play("Fly_Fast"); else if (v > hoverSpeed && push.x * Facing > -1f) Play("Fly_Start"); else if (c != rest) Play(rest);
    }

    /// <summary>No time for a turn: it swings round during the blend, past the camera.</summary>
    void FaceNow() { if (Facing != wantedFacing) { Facing = wantedFacing; spin = true; } }

    // ==================================================================
    // From here on: how the poses are mixed and what the script adds to them. Nothing in it needs changing.
    // ==================================================================

    const int Root = 0, Body = 1, Ant1 = 2, Ant2 = 3, ArmL = 4, PodL = 5, ArmR = 6, PodR = 7, Pan = 8, Tilt = 9, Top = 10, Count_ = 11;
    static readonly string[] Names = { "Root", "Body", "Antenna_01", "Antenna_02", "Arm_L", "Pod_L", "Arm_R", "Pod_R", "Cam_Pan", "Cam_Tilt", "Hull_Top" };
    static readonly int[] Other = { Root, Body, Ant1, Ant2, ArmR, PodR, ArmL, PodL, Pan, Tilt, Top };       // left and right change places
    const float LensDown = 18f;             // the lens looks this far down when Cam_Tilt is at 0
    const float PerSpeed = 5.3f;            // degrees it leans for every m/s
    const float Frame = 1f / 60f;

    Animator animator; Transform root, body, lens, propL, propR, beam; Renderer beamRenderer; readonly List<Renderer> renderers = new List<Renderer>();
    readonly Transform[] bone = new Transform[Count_]; readonly Quaternion[] restQ = new Quaternion[Count_]; readonly Vector3[] restP = new Vector3[Count_];
    readonly Quaternion[] q = new Quaternion[Count_], poseQ = new Quaternion[Count_], oldQ = new Quaternion[Count_]; readonly Vector3[] p = new Vector3[Count_], poseP = new Vector3[Count_], oldP = new Vector3[Count_];
    readonly Vector3[] offR = new Vector3[Count_], offRSpeed = new Vector3[Count_], offP = new Vector3[Count_], offPSpeed = new Vector3[Count_];
    readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
    float blendTime = 1f, blendLength = 1f, lastDt = Frame, rate = 1f, flare = 1f; bool spin, dark, inTick;
    float podLead, podSpeed, lean, leanSpeed, leanOn = 1f, tip, tipSpeed, dive, elevation = 45f, elevationSpeed, aimOn = 1f, upright, light_ = 1f, beamOn = 1f;
    bool aimed; float shownCount, keptPan, keptTilt, slipPan, slipTilt; float job, broken, turnL, turnR, rpmL = 1500f, rpmR = 1500f, beamRest = 1.5000f, clock;
    bool loose; Vector3 looseP, looseV, wasP; Quaternion looseQ, wasQ; Vector3 looseSpin; float fall, fallSpeed, spinFrom;

    void Prepare()
    {
        animator = GetComponent<Animator>(); animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.enabled = false;       // evaluated by hand, so the order is always clip, blend, extras
        if (animator.runtimeAnimatorController == null) throw new Exception("Inspection Drone: no controller on the Animator. Run Tools > Inspection Drone > 1. Build clip controller, and assign InspectionDrone_Clips.");
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;
        for (int i = 0; i < Count_; i++) { bone[i] = Find(transform, Names[i]); if (bone[i] == null) throw new Exception("Inspection Drone: no bone called " + Names[i] + " under " + name); restQ[i] = bone[i].localRotation; restP[i] = bone[i].localPosition; }
        root = bone[Root]; body = bone[Body]; propL = Find(root, "Prop_L"); propR = Find(root, "Prop_R"); beam = Find(root, "Scan_Beam"); lens = beam;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) { if (r.name.StartsWith("ScanBeam")) beamRenderer = r; else renderers.Add(r); }
        FindLights();
    }

    static Transform Find(Transform t, string n)
    {
        if (t.name == n) return t;
        for (int i = 0; i < t.childCount; i++) { Transform f = Find(t.GetChild(i), n); if (f != null) return f; }
        return null;
    }

    static readonly Dictionary<string, float> Blend = new Dictionary<string, float>
    {
        { "Dive_Windup", 0.10f }, { "Dive", 0.10f }, { "Dive_PullOut", 0.10f }, { "Dive_HitFloor", 0.08f }, { "Dive_Blocked", 0.08f }, { "Hit_Front", 0.07f }, { "Hit_Back", 0.07f }, { "Launched", 0.07f }, { "Air_Hit_A", 0.09f }, { "Air_Hit_B", 0.09f },
        { "KnockedAway", 0.09f }, { "Slammed", 0.12f }, { "Slam_Land", 0.07f }, { "Alarm_Cancelled", 0.09f }, { "Stun_Start", 0.12f }, { "Death_Quick", 0.08f }, { "Death_CutInHalf", 0.14f }, { "Death_LostRotor_Start", 0.10f }, { "Death_LostRotor_Fall", 0.06f }, { "Death_LostRotor_Crash", 0.06f },
        { "Search", 0.40f }, { "Idle", 0.40f }, { "Track", 0.32f }, { "Fly", 0.32f }, { "Fly_Fast", 0.34f }, { "Recover", 0.24f }, { "Air_Held", 0.22f }, { "Stun_Loop", 0.24f }, { "Alarm_Loop", 0.30f }, { "Lost", 0.26f }, { "Alarm_Start", 0.18f }, { "Slam_LiftOff", 0.12f }
    };

    void Play(string clip, string then = null)
    {
        AnimationClip a; if (!clips.TryGetValue(clip, out a)) { Debug.LogWarning("Inspection Drone has no clip called " + clip, this); return; }
        next = then; rate = 1f; string from = Clip; float fromTime = ClipTime; bool turned = IsTurn(clip) || spin;
        if (clip == "Death_LostRotor_Crash") spinFrom = from == "Death_LostRotor_Fall" ? -360f * fromTime / clips["Death_LostRotor_Fall"].length : 0f;
        if (clip == "Death_LostRotor_Fall") Release();
        if (from == null)
        {
            spin = false; Clip = clip; ClipTime = 0f; Read(clip, 0f); for (int i = 0; i < Count_; i++) { poseQ[i] = oldQ[i] = q[i]; poseP[i] = oldP[i] = p[i]; offR[i] = offRSpeed[i] = offP[i] = offPSpeed[i] = Vector3.zero; }
            blendTime = blendLength = 1f; elevation = Elevation(); elevationSpeed = lean = leanSpeed = tip = tipSpeed = dive = 0f; aimOn = Aims(clip); beamOn = Beams(clip) ? 1f : 0f; job = 0f; return;
        }
        float T; if (!Blend.TryGetValue(clip, out T)) T = 0.16f; if (spin) T = 0.30f; if (clip.StartsWith("Air_Hit") && !from.StartsWith("Air_")) T = 0.15f;
        var nowQ = (Quaternion[])poseQ.Clone(); var wasQ_ = (Quaternion[])oldQ.Clone(); var nowP = (Vector3[])poseP.Clone(); var wasP_ = (Vector3[])oldP.Clone();
        if (turned)         // the model turns round: in its new frame the hull still looks the old way
        {
            Quaternion half = Quaternion.AngleAxis(180f, Vector3.up); nowQ[Body] = half * nowQ[Body]; wasQ_[Body] = half * wasQ_[Body]; nowP[Body] = half * nowP[Body]; wasP_[Body] = half * wasP_[Body]; lean = -lean; leanSpeed = -leanSpeed; podLead = -podLead; podSpeed = -podSpeed; tip = tipSpeed = 0f; elevation = Elevation(); elevationSpeed = 0f;
        }
        float g = Frame / Mathf.Max(lastDt, 1e-4f);
        if (inTick) for (int i = 0; i < Count_; i++) { Quaternion a0 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ_[i])))) * nowQ[i]; wasQ_[i] = nowQ[i]; nowQ[i] = a0; Vector3 b0 = nowP[i] * 2f - wasP_[i]; wasP_[i] = nowP[i]; nowP[i] = b0; }       // one clip ran out during this frame: the next one starts where the old one would be now
        Clip = clip; ClipTime = 0f; var nextQ = new Quaternion[Count_]; var nextP = new Vector3[Count_];
        Read(clip, Frame); Array.Copy(q, nextQ, Count_); Array.Copy(p, nextP, Count_); Read(clip, 0f);
        T = Mathf.Max(T, Mathf.Min(0.32f, Log(Short(nowQ[Body] * Quaternion.Inverse(q[Body]))).magnitude * 180f / Mathf.PI / 420f));        // out of a pose that is far away (lying, half way through a turn) it takes a little longer
        for (int i = 0; i < Count_; i++)
        {
            Quaternion d = Short(nowQ[i] * Quaternion.Inverse(q[i]));
            if (i == Body && spin && d.y * Facing < 0f && Mathf.Abs(d.w) < 0.6f) d = Minus(d);       // half a turn either way: past the game camera, never showing its back
            Quaternion d2 = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ_[i]))) * g) * nowQ[i] * Quaternion.Inverse(nextQ[i]); if (d.x * d2.x + d.y * d2.y + d.z * d2.z + d.w * d2.w < 0f) d2 = Minus(d2);
            offR[i] = Log(d); offRSpeed[i] = Calm_(offR[i], (Log(d2) - offR[i]) * (1f / Frame), T, 0.5f);
            offP[i] = nowP[i] - p[i]; offPSpeed[i] = Calm_(offP[i], (nowP[i] + (nowP[i] - wasP_[i]) * g - nextP[i] - offP[i]) * (1f / Frame), T, 0.1f);
        }
        spin = false; blendTime = 0f; blendLength = T;
    }

    float Now { get { AnimationClip c = clips[Clip]; return c.isLooping ? Mathf.Repeat(ClipTime, c.length) : Mathf.Min(ClipTime, c.length); } }

    /// <summary>The clip at a moment, as changes from the rest pose. Facing left everything that leans to one side leans to the other, so a move always looks the same to the camera.</summary>
    void Read(string clip, float time)
    {
        AnimationClip c = clips[clip]; float t = c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
        for (int i = 0; i < Count_; i++) { bone[i].localRotation = restQ[i]; bone[i].localPosition = restP[i]; }
        animator.Play(clip, 0, Mathf.Min(t / c.length, 0.99999f)); animator.Update(0f);
        bool mirror = Facing < 0 && !IsTurn(clip);
        for (int i = 0; i < Count_; i++)
        {
            int k = mirror ? Other[i] : i; Quaternion a = Quaternion.Inverse(restQ[k]) * bone[k].localRotation; Vector3 b = Quaternion.Inverse(restQ[k]) * (bone[k].localPosition - restP[k]);
            q[i] = Short(mirror ? new Quaternion(a.x, -a.y, -a.z, a.w) : a); p[i] = mirror ? new Vector3(-b.x, b.y, b.z) : b;
        }
        if (clip == "Fly_Stop" && flare != 1f) foreach (int i in new[] { Body, PodL, PodR, ArmL, ArmR }) q[i] = Exp(Log(q[i]) * flare);        // out of the fast flight it has to lean back further
        if (clip == "Death_LostRotor_Crash" && spinFrom != 0f) { Quaternion s = Quaternion.AngleAxis(spinFrom * -(mirror ? -1f : 1f), Vector3.up); q[Body] = s * q[Body]; Vector3 u = p[Body]; float y = u.y; u.y = 0f; u = s * u; u.y = y; p[Body] = u; }       // it touches down at any moment of its spin
    }

    // ------------------------------------------------------------------ what each clip lets the script do
    /// <summary>1 = your beam angle aims the camera, 0 = the clip does.</summary>
    static float Aims(string c)
    {
        if (c == "Search" || c == "Track" || c == "Spotted" || c == "Fly" || c == "Fly_Fast" || c == "Fly_Start" || c == "Fly_Stop" || c == "Dive_Windup" || c == "Dive" || c == "Dive_PullOut" || c == "Hit_Front" || c == "Hit_Back" || c == "Recover_End" || c == "Stun_End" || c == "Alarm_End" || c == "Slam_LiftOff" || c == "Idle_Inspect_Interrupted") return 1f;
        return IsTurn(c) ? 1f : 0f;
    }
    static bool Beams(string c) { return c == "Search" || c == "Track" || c == "Spotted" || c == "Fly" || c == "Fly_Fast" || c == "Fly_Start" || c == "Fly_Stop" || c == "Dive_Windup" || c == "Idle_Inspect_Loop" || c == "Idle_Inspect_Interrupted"; }

    /// <summary>Rotor speeds in degrees per second (left, right). 0 = it stops, blades level.</summary>
    static readonly Dictionary<string, Vector2> Rotors = new Dictionary<string, Vector2>
    {
        { "Idle", new Vector2(1400f, 1400f) }, { "Idle_LookAround", new Vector2(1400f, 1400f) }, { "Idle_Inspect_Start", new Vector2(1450f, 1450f) }, { "Idle_Inspect_Loop", new Vector2(1400f, 1400f) },
        { "Idle_Inspect_End", new Vector2(1450f, 1450f) }, { "Idle_Inspect_Interrupted", new Vector2(2000f, 2000f) }, { "Fly", new Vector2(1600f, 1600f) }, { "Fly_Fast", new Vector2(2300f, 2300f) },
        { "Fly_Start", new Vector2(1900f, 1900f) }, { "Fly_Stop", new Vector2(1900f, 1900f) }, { "Turn_LeftToRight", new Vector2(1900f, 1500f) }, { "Turn_RightToLeft", new Vector2(1500f, 1900f) },
        { "Search", new Vector2(1400f, 1400f) }, { "Spotted", new Vector2(2100f, 2100f) }, { "Track", new Vector2(1800f, 1800f) }, { "Lost", new Vector2(1500f, 1500f) },
        { "Alarm_Start", new Vector2(2300f, 2300f) }, { "Alarm_Loop", new Vector2(2100f, 2100f) }, { "Alarm_End", new Vector2(1800f, 1800f) }, { "Alarm_Cancelled", new Vector2(500f, 500f) },
        { "Dive_Windup", new Vector2(2500f, 2500f) }, { "Dive", new Vector2(3000f, 3000f) }, { "Dive_PullOut", new Vector2(2600f, 2600f) }, { "Dive_HitFloor", new Vector2(350f, 350f) },
        { "Dive_Blocked", new Vector2(700f, 700f) }, { "Recover", new Vector2(1500f, 1000f) }, { "Recover_End", new Vector2(2500f, 2500f) }, { "Hit_Front", new Vector2(1300f, 1300f) },
        { "Hit_Back", new Vector2(1300f, 1300f) }, { "Stun_Start", new Vector2(500f, 500f) }, { "Stun_Loop", new Vector2(420f, 420f) }, { "Stun_End", new Vector2(1900f, 1900f) },
        { "Launched", new Vector2(600f, 600f) }, { "Air_Held", new Vector2(450f, 450f) }, { "Air_Hit_A", new Vector2(450f, 450f) }, { "Air_Hit_B", new Vector2(450f, 450f) },
        { "KnockedAway", new Vector2(1500f, 1500f) }, { "Slammed", new Vector2(400f, 400f) }, { "Slam_Land", new Vector2(0f, 0f) }, { "Slam_LiftOff", new Vector2(2300f, 2300f) },
        { "Death_CutInHalf", new Vector2(260f, 260f) }, { "Death_LostRotor_Start", new Vector2(2600f, 700f) }, { "Death_LostRotor_Fall", new Vector2(2600f, 300f) }, { "Death_LostRotor_Crash", new Vector2(0f, 0f) },
        { "Death_Quick", new Vector2(500f, 500f) }
    };
    /// <summary>The lens goes dark between these two moments.</summary>
    static readonly Dictionary<string, Vector2> Dark = new Dictionary<string, Vector2> { { "Death_CutInHalf", new Vector2(0.80f, 1.10f) }, { "Death_LostRotor_Crash", new Vector2(0.45f, 0.75f) }, { "Death_Quick", new Vector2(0.30f, 0.52f) } };

    /// <summary>How far below level the beam points, seen from the way it faces: 90 = straight down.</summary>
    float Elevation() { float a = aim * Mathf.PI / 180f; return Mathf.Clamp(Mathf.Atan2(-Mathf.Sin(a), Mathf.Cos(a) * wantedFacing) * 180f / Mathf.PI, -40f, 110f); }

    static void Spring(ref float x, ref float v, float to, float w, float z, float dt) { int n = Mathf.Max(1, (int)(dt / 0.008f + 0.99f)); float h = dt / n; for (int i = 0; i < n; i++) { v += (w * w * (to - x) - 2f * z * w * v) * h; x += v * h; } }

    void Tick(float dt)
    {
        clock += dt;
        if (IsNeutral(Clip) || Clip.StartsWith("Idle_Inspect_Loop")) Settle();
        AnimationClip c = clips[Clip]; ClipTime += dt * rate; int guard = 0; inTick = true; lastDt = dt;
        while (!c.isLooping && ClipTime >= c.length - 1e-4f && guard++ < 3 && !HasExploded) { string was = Clip; float past = Mathf.Clamp(ClipTime - c.length, 0f, dt); Over(); if (Clip == was && ClipTime > dt) break; ClipTime = past; c = clips[Clip]; }
        if (Clip == "Death_LostRotor_Fall" || Clip == "Death_LostRotor_Start") Falling(dt);
        inTick = false;
        Read(Clip, ClipTime); blendTime += dt;
        float ka, kb; Fade(blendTime, blendLength, out ka, out kb);
        for (int i = 0; i < Count_; i++)
        {
            if (ka > 0f) { q[i] = Exp(offR[i] * ka + offRSpeed[i] * kb) * q[i]; p[i] += offP[i] * ka + offPSpeed[i] * kb; }
            oldQ[i] = poseQ[i]; oldP[i] = poseP[i]; poseQ[i] = q[i]; poseP[i] = p[i];
        }

        // ---- leaning with the speed it really has. The clips lean for 0, 1.8 and 5 m/s; this adds the rest, and leans it back when it brakes
        bool free = IsNeutral(Clip) || IsTurn(Clip) || Clip == "Spotted" || Clip == "Lost" || Clip.StartsWith("Alarm_L"); float made = Clip == "Fly" ? 1.8f : Clip == "Fly_Fast" ? 5f : 0f;
        leanOn = Mathf.MoveTowards(leanOn, free ? 1f : Clip == "Fly_Start" || Clip == "Fly_Stop" ? 0.35f : 0f, dt / 0.25f);
        float forward = speed.x * Facing, wanted = Clip == "Fly_Start" || Clip == "Fly_Stop" ? 0f : Mathf.Clamp(PerSpeed * (forward - made), -26f, 22f) + Mathf.Clamp(0.75f * push.x * Facing, -13f, 9f);
        Spring(ref lean, ref leanSpeed, wanted * leanOn, 9f, 0.8f, dt); float podWant = (wanted * leanOn - lean) * 0.8f + lean * 0.25f; Spring(ref podLead, ref podSpeed, podWant, 20f, 0.9f, dt);       // the pods are there first

        // ---- the dive's angle: the clips are made for 45 degrees
        elevationGoal = Elevation(); Spring(ref elevation, ref elevationSpeed, elevationGoal, 26f, 1f, dt);
        bool dives = Clip == "Dive_Windup" || Clip == "Dive"; dive = Clip == "Dive" ? Follow(dive, Mathf.Clamp(elevation, 15f, 80f) - 45f, 16f, dt) : Follow(dive, dives ? Mathf.Clamp(elevation, 15f, 80f) - 45f : 0f, dives ? 9f : 11f, dt);

        // ---- the hull is turned towards the camera, inside its own lean, so it still leans along the gameplay plane
        Quaternion b = q[Body]; float across = 1f - 2f * (b.y * b.y + b.z * b.z);       // 1 facing forward, -1 while a turn still looks back
        broken = Mathf.MoveTowards(broken, Clip.StartsWith("Death_") ? 1f : 0f, dt / 0.15f);          // once it breaks, all the pieces are turned together instead
        Quaternion toward = Quaternion.AngleAxis(turnToCamera * Facing * Mathf.Clamp(across, -1f, 1f) * (1f - broken), Vector3.up), whole = Quaternion.AngleAxis(turnToCamera * Facing * broken, Vector3.up);
        float extra = lean + dive; Quaternion hull = whole * Quaternion.AngleAxis(extra, Vector3.right) * b * toward; if (broken > 0f) p[Body] = whole * p[Body];

        // ---- the camera
        float want = Clip == "Slam_LiftOff" && ClipTime < 0.38f ? 0f : Aims(Clip); aimOn = Mathf.MoveTowards(aimOn, want, dt / 0.22f); float w = aimOn * aimOn * (3f - 2f * aimOn);
        float round = 0f; if (IsTurn(Clip)) { float k = Mathf.Clamp01((ClipTime + 0.05f) / (c.length * 0.94f)); round = 180f * (1f - k * k * k * (10f - 15f * k + 6f * k * k)); }
        else { Vector3 f = b * new Vector3(0f, 0f, 1f); float off = Mathf.Atan2(f.x * Facing, Mathf.Abs(f.z) < 0.3f && Mathf.Abs(f.x) < 0.3f ? 1f : f.z) * 180f / Mathf.PI, part = Mathf.Clamp01((Mathf.Abs(off) - 20f) / 40f); if (want > 0f) round = off * part * part * (3f - 2f * part); }        // turning: the lens leads the hull a little
        float e = elevation * Mathf.PI / 180f, h = round * Mathf.PI / 180f; Vector3 look = new Vector3(Mathf.Sin(h) * Mathf.Cos(e) * Facing, -Mathf.Sin(e), Mathf.Cos(h) * Mathf.Cos(e));
        float pan, tilt; Angles(Quaternion.Inverse(hull) * look, out pan, out tilt);
        float need = tilt > 63f ? tilt - 63f : tilt < -8f ? tilt + 8f : 0f; if (Clip == "Dive" || Clip == "Dive_Windup") need = 0f;
        Spring(ref tip, ref tipSpeed, Mathf.Clamp(need, -24f, 45f) * w, 12f, 1f, dt);         // lower than the camera can tilt: the body tips nose down (and nose up for a player above it)
        if (Mathf.Abs(tip) > 0.01f) { hull = Quaternion.AngleAxis(tip, Vector3.right) * hull; Angles(Quaternion.Inverse(hull) * look, out pan, out tilt); }
        // while a clip has the camera the last aim is kept, so nothing swings round behind its back. Afterwards it glides on to the new one
        if (want > 0f) { if (!aimed) { slipPan = keptPan - pan; slipTilt = keptTilt - tilt; } slipPan *= Mathf.Exp(-14f * dt); slipTilt *= Mathf.Exp(-14f * dt); keptPan = Mathf.MoveTowards(keptPan, Mathf.Clamp(pan + slipPan, -60f, 60f), 420f * dt); keptTilt = Mathf.MoveTowards(keptTilt, Mathf.Clamp(tilt + slipTilt, -10f, 65f), 600f * dt); }
        aimed = want > 0f; pan = keptPan; tilt = keptTilt;
        Quaternion aimPan = Quaternion.AngleAxis(Mathf.Clamp(pan, -60f, 60f), Vector3.up), aimTilt = Quaternion.AngleAxis(Mathf.Clamp(tilt, -10f, 65f), Vector3.right);
        q[Pan] = Quaternion.SlerpUnclamped(q[Pan], aimPan, w); q[Tilt] = Quaternion.SlerpUnclamped(q[Tilt], aimTilt, w); q[Body] = hull;

        job = Mathf.MoveTowards(job, Clip == "Idle_Inspect_Loop" || Clip == "Idle_Inspect_Start" && ClipTime > 0.2f ? 1f : 0f, dt / 0.6f);          // its old job: the clip has the camera, but the crate is straight ahead, not towards the game camera
        if (job > 0f) { float j = job * job * (3f - 2f * job); q[Pan] = Quaternion.AngleAxis(-turnToCamera * Facing * j * (1f - w), Vector3.up) * q[Pan]; }

        // ---- pods and arms go with the lean, the antenna trails it and rises with the countdown
        if (Mathf.Abs(podLead) > 0.01f) { Quaternion t = Quaternion.AngleAxis(Mathf.Clamp(podLead, -30f, 30f), Vector3.right); q[PodL] = t * q[PodL]; q[PodR] = t * q[PodR]; }
        upright = Mathf.MoveTowards(upright, IsNeutral(Clip) || Clip == "Spotted" || Clip == "Recover_End" || Clip == "Alarm_End" ? 1f : Clip.StartsWith("Hit_") ? 0.5f : 0f, dt / 0.4f);
        shownCount = Mathf.MoveTowards(shownCount, Alert && mood != EnemyBase.State.Dead ? Countdown : 0f, dt / 0.6f); float ease = shownCount * upright, rise = ease * ease * (3f - 2f * ease), bend = -Mathf.Clamp(leanSpeed + tipSpeed, -160f, 160f) * 0.05f * across;
        if (rise > 0f) { Vector3 up = Quaternion.Inverse(hull) * Vector3.up; float stands = 8f + Mathf.Atan2(up.z, up.y) * 180f / Mathf.PI, now = Pitch(q[Ant1]) + Pitch(q[Ant2]); bend += Mathf.Clamp(stands - now, -45f, 45f) * rise; }
        if (Mathf.Abs(bend) > 0.01f) { q[Ant1] = Quaternion.AngleAxis(bend * 0.7f, Vector3.right) * q[Ant1]; q[Ant2] = Quaternion.AngleAxis(bend * 0.3f, Vector3.right) * q[Ant2]; }

        // ---- write it
        transform.localRotation = Upright() * Quaternion.AngleAxis(90f * Facing, Vector3.up);
        for (int i = 1; i < Count_; i++) { bone[i].localRotation = restQ[i] * q[i]; bone[i].localPosition = restP[i] + restQ[i] * p[i]; }
        body.localPosition += Vector3.up * -fall;
        if (loose) LooseArm(dt); else { Transform arm = bone[Facing > 0 ? ArmR : ArmL]; wasP = lastLoose; wasQ = lastLooseQ; lastLooseQ = arm.rotation; lastLoose = arm.position + lastLooseQ * ArmMiddle; }
        AboveFloor();
        Spin(dt); Beam(dt); UpdateLights(dt);
    }
    float elevationGoal; Vector3 lastLoose; Quaternion lastLooseQ = Quaternion.identity;

    /// <summary>Hovering or flying: is another clip due? Resting it looks round now and then by itself.</summary>
    void Settle()
    {
        if (Clip == "Idle_Inspect_Loop") { if (mood == EnemyBase.State.Patrol && (calm != Calm.Inspect || Mathf.Abs(speed.x) > hoverSpeed)) Play("Idle_Inspect_End", "Idle"); return; }
        Neutral(false);
        if (Clip == "Idle" && calm == Calm.Rest && ClipTime > 7.9f && Mathf.Repeat(ClipTime, 4f) < 0.05f) Play("Idle_LookAround");
    }

    static float Follow(float x, float to, float k, float dt) { return to + (x - to) * Mathf.Exp(-k * dt); }
    static float Pitch(Quaternion a) { return Mathf.Atan2(2f * (a.w * a.x + a.y * a.z), 1f - 2f * (a.x * a.x + a.z * a.z)) * 180f / Mathf.PI; }
    static void Angles(Vector3 v, out float pan, out float tilt)
    {
        pan = Mathf.Atan2(v.x, v.z) * 180f / Mathf.PI; tilt = Mathf.Atan2(-v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * 180f / Mathf.PI;
        if (Mathf.Abs(pan) > 90f && tilt > 40f) { pan -= 180f * Mathf.Sign(pan); tilt = 180f - tilt; }          // under and behind it: further down, not a half turn of the camera
        tilt -= LensDown;
    }
    /// <summary>If the parent is turned, the model still stands in the gameplay plane.</summary>
    Quaternion Upright() { return transform.parent == null ? Quaternion.identity : Quaternion.Inverse(transform.parent.rotation); }

    // ------------------------------------------------------------------ rotors and beam

    void Spin(float dt)
    {
        Vector2 r; if (!Rotors.TryGetValue(Clip, out r)) r = new Vector2(1500f, 1500f);
        if (Facing < 0 && !IsTurn(Clip)) r = new Vector2(r.y, r.x);
        float up = Mathf.Clamp(push.y * 40f, -300f, 700f); if (r.x > 1000f) r = new Vector2(r.x + up, r.y + up);
        if (Clip.StartsWith("Air_") || Clip == "Stun_Loop") { r.x *= 0.75f + 0.25f * Mathf.Sin(clock * 5.1f); r.y *= 0.75f + 0.25f * Mathf.Sin(clock * 4.3f + 2f); }        // failing
        rpmL = Follow(rpmL, r.x, r.x > rpmL ? 9f : 5f, dt); rpmR = Follow(rpmR, r.y, r.y > rpmR ? 9f : 5f, dt);
        turnL = Turn(propL, turnL, rpmL, r.x, 1f, dt); turnR = Turn(propR, turnR, rpmR, r.y, -1f, dt);
    }

    static float Turn(Transform prop, float angle, float speed, float goal, float way, float dt)
    {
        prop.localRotation = Quaternion.identity; Vector3 x = prop.right, z = prop.forward;
        if (goal <= 0f && speed < 260f)         // it stops with its blades level, so they do not stick into the floor
        {
            float level = Mathf.Atan2(x.y, z.y) * 180f / Mathf.PI, off = Mathf.Repeat(level - angle + 90f, 180f) - 90f; angle += Mathf.Clamp(off * (1f - Mathf.Exp(-9f * dt)), -speed * dt - 1f, speed * dt + 1f);
        }
        else angle += way * speed * dt;
        angle = Mathf.Repeat(angle, 360f); prop.localRotation = Quaternion.AngleAxis(angle, Vector3.up); return angle;
    }

    void Beam(float dt)
    {
        if (beamRenderer == null) return;
        beamOn = Mathf.MoveTowards(beamOn, Beams(Clip) && mood != EnemyBase.State.Dead ? 1f : 0f, dt / (Beams(Clip) ? 0.15f : 0.06f)); bool on = beamOn > 0.01f && !HasExploded; if (beamRenderer.enabled != on) beamRenderer.enabled = on; if (!on) return;
        float length = Clip.StartsWith("Idle_Inspect") ? Mathf.Min(beamLength, 1.3f) : beamLength; RaycastHit hitInfo; if (Physics.Raycast(beam.position, beam.forward, out hitInfo, length, solidLayers, QueryTriggerInteraction.Ignore)) length = hitInfo.distance;
        float s = length / beamRest; beam.localScale = new Vector3(s * beamWidth * beamOn, s * beamWidth * beamOn, s * Mathf.Max(0.02f, beamOn));
    }

    // ------------------------------------------------------------------ the floor, falling and the lost arm

    /// <summary>Tests and other levels: the height of the floor under a point. Null = a ray against Solid Layers.</summary>
    public Func<Vector3, float> FloorHeight;
    bool Floor(Vector3 from, float within, out float y)
    {
        if (FloorHeight != null) { y = FloorHeight(from); return from.y - y <= within; }
        RaycastHit h; bool ok = Physics.Raycast(from + Vector3.up * 0.2f, Vector3.down, out h, within + 0.2f, solidLayers, QueryTriggerInteraction.Ignore); y = ok ? h.point.y : float.NegativeInfinity; return ok;
    }

    /// <summary>The spiral down. The game object stays where the drone died: only the picture falls.</summary>
    void Falling(float dt)
    {
        fallSpeed = Mathf.MoveTowards(fallSpeed, 4.4f, (Clip == "Death_LostRotor_Start" ? 5f : 9f) * dt); fall += fallSpeed * dt; float y;
        if (Clip != "Death_LostRotor_Fall") { if (Floor(root.position, fall + 0.36f, out y)) { fall = Mathf.Max(0f, root.position.y - y - 0.35f); fallSpeed = 0f; } return; }
        if (Floor(root.position, fall + 0.36f, out y)) { fall = Mathf.Max(0f, root.position.y - y - 0.35f); Play("Death_LostRotor_Crash"); }
        else if (ClipTime > 3f) Explode();          // no floor below it
    }

    Vector3 ArmMiddle { get { return new Vector3(Facing > 0 ? 0.17f : -0.17f, 0f, 0f); } }
    void Release()
    {
        if (loose) return; loose = true; looseP = lastLoose; looseQ = lastLooseQ; float k = 1f / Mathf.Max(lastDt, 1e-4f); looseV = (lastLoose - wasP) * k; looseSpin = Log(Short(lastLooseQ * Quaternion.Inverse(wasQ))) * k;
        if (looseV.magnitude > 9f) looseV = looseV.normalized * 9f;
    }

    void LooseArm(float dt)
    {
        looseV += Vector3.down * (9.8f * dt); looseP += looseV * dt; looseQ = Exp(looseSpin * dt) * looseQ; float y;
        if (looseV.y < 0f && Floor(looseP, 0.3f, out y) && looseP.y - y < 0.12f) { looseP += Vector3.up * (0.12f - (looseP.y - y)); if (looseV.y < -0.8f) { looseV = new Vector3(looseV.x * 0.55f, -looseV.y * 0.32f, looseV.z * 0.5f); looseSpin = looseSpin * 0.5f; } else { looseV = Vector3.zero; looseSpin = looseSpin * Mathf.Exp(-9f * dt); } }
        Transform arm = bone[Facing > 0 ? ArmR : ArmL]; arm.localScale = new Vector3(1f, 1f, 1f); arm.rotation = looseQ; arm.position = looseP - looseQ * ArmMiddle;
    }

    struct Pt { public int b; public Vector3 v; public Pt(int b, float x, float y, float z) { this.b = b; v = new Vector3(x, y, z); } }
    // points on the outside, each in its own bone
    static readonly Pt[] Skin =
    {
        new Pt(1, 0.195f, 0.073f, -0.216f), new Pt(1, -0.209f, -0.174f, 0.216f), new Pt(1, 0.243f, -0.174f, 0.177f), new Pt(1, -0.248f, 0.036f, -0.222f), new Pt(1, -0.023f, -0.240f, -0.216f), new Pt(1, 0.280f, -0.174f, -0.107f),
        new Pt(1, -0.342f, -0.009f, 0.042f), new Pt(1, 0.307f, 0.037f, 0.042f), new Pt(1, 0.040f, -0.101f, 0.306f), new Pt(1, -0.066f, 0.184f, -0.239f), new Pt(1, -0.182f, -0.272f, -0.055f), new Pt(1, -0.063f, -0.017f, -0.329f),
        new Pt(1, 0.081f, -0.145f, -0.349f), new Pt(1, 0.069f, -0.236f, 0.214f), new Pt(1, 0.342f, -0.115f, 0.042f), new Pt(1, -0.268f, 0.103f, -0.087f), new Pt(1, 0.095f, 0.184f, -0.229f), new Pt(1, -0.292f, -0.174f, -0.070f),
        new Pt(1, -0.268f, -0.020f, 0.161f), new Pt(1, -0.078f, -0.174f, 0.291f), new Pt(1, 0.268f, -0.020f, 0.161f), new Pt(1, -0.214f, -0.236f, 0.069f), new Pt(1, 0.166f, -0.083f, 0.267f), new Pt(1, -0.081f, -0.145f, -0.349f),
        new Pt(1, -0.208f, 0.156f, -0.211f), new Pt(1, 0.342f, -0.062f, -0.068f), new Pt(3, -0.009f, 0.126f, -0.000f), new Pt(5, -0.029f, -0.097f, -0.021f), new Pt(5, 0.030f, 0.079f, 0.022f), new Pt(5, -0.060f, 0.041f, -0.029f),
        new Pt(5, 0.052f, -0.067f, 0.042f), new Pt(5, 0.029f, 0.041f, -0.060f), new Pt(5, -0.042f, 0.041f, 0.052f), new Pt(5, 0.052f, -0.067f, -0.042f), new Pt(5, -0.029f, -0.067f, 0.060f), new Pt(5, -0.011f, 0.079f, -0.035f),
        new Pt(7, 0.021f, -0.097f, -0.029f), new Pt(7, -0.030f, 0.079f, 0.022f), new Pt(7, 0.052f, 0.041f, -0.042f), new Pt(7, -0.042f, -0.067f, 0.052f), new Pt(7, 0.042f, 0.041f, 0.052f), new Pt(7, -0.042f, 0.041f, -0.052f),
        new Pt(7, -0.060f, -0.067f, -0.029f), new Pt(7, 0.042f, -0.067f, 0.052f), new Pt(7, 0.067f, -0.067f, -0.000f), new Pt(8, -0.170f, 0.076f, -0.000f), new Pt(8, 0.170f, 0.076f, -0.000f), new Pt(8, 0.000f, 0.076f, 0.170f),
        new Pt(8, -0.000f, 0.076f, -0.170f), new Pt(9, -0.140f, -0.020f, -0.001f), new Pt(9, 0.097f, -0.000f, 0.245f), new Pt(9, 0.136f, -0.003f, -0.024f), new Pt(9, -0.102f, -0.000f, 0.238f), new Pt(9, -0.022f, 0.063f, -0.090f),
        new Pt(9, 0.000f, -0.103f, 0.193f), new Pt(9, -0.000f, 0.102f, 0.238f), new Pt(9, 0.025f, -0.071f, -0.074f), new Pt(9, -0.055f, -0.055f, -0.074f), new Pt(9, 0.029f, -0.007f, -0.123f), new Pt(9, 0.055f, 0.055f, -0.074f),
        new Pt(9, -0.072f, -0.072f, 0.238f), new Pt(9, -0.072f, 0.072f, 0.238f), new Pt(9, 0.072f, -0.072f, 0.238f), new Pt(9, 0.068f, 0.068f, 0.245f), new Pt(9, -0.039f, 0.095f, 0.193f), new Pt(9, -0.029f, -0.007f, -0.123f),
        new Pt(9, 0.019f, -0.095f, 0.245f), new Pt(9, -0.030f, -0.050f, -0.119f), new Pt(9, 0.030f, -0.050f, -0.119f), new Pt(9, -0.140f, 0.020f, 0.001f), new Pt(9, -0.039f, -0.095f, 0.238f), new Pt(9, -0.095f, 0.039f, 0.238f),
        new Pt(9, -0.039f, 0.095f, 0.238f), new Pt(9, 0.095f, -0.039f, 0.238f), new Pt(9, -0.089f, -0.037f, 0.245f), new Pt(9, 0.140f, 0.019f, 0.007f), new Pt(9, 0.022f, 0.063f, -0.090f), new Pt(9, -0.055f, 0.055f, -0.074f),
        new Pt(9, 0.037f, 0.089f, 0.245f), new Pt(10, -0.113f, 0.130f, 0.215f), new Pt(10, 0.209f, 0.081f, -0.162f), new Pt(10, -0.194f, 0.087f, -0.175f), new Pt(10, 0.200f, -0.111f, 0.222f), new Pt(10, -0.092f, -0.141f, 0.282f),
        new Pt(10, 0.170f, 0.166f, 0.098f), new Pt(10, -0.286f, -0.061f, 0.121f), new Pt(10, -0.067f, 0.232f, -0.000f), new Pt(10, 0.295f, -0.015f, 0.031f), new Pt(10, -0.000f, 0.120f, -0.240f), new Pt(10, 0.087f, 0.048f, 0.266f),
        new Pt(10, -0.218f, 0.141f, 0.046f), new Pt(10, -0.289f, 0.015f, -0.030f), new Pt(10, 0.076f, 0.222f, -0.069f), new Pt(10, 0.062f, -0.145f, 0.290f), new Pt(10, 0.246f, 0.112f, -0.000f), new Pt(10, -0.171f, 0.013f, 0.235f),
        new Pt(10, -0.200f, -0.111f, 0.222f), new Pt(10, 0.132f, 0.178f, -0.176f), new Pt(10, 0.023f, 0.141f, 0.222f), new Pt(10, -0.153f, 0.189f, -0.068f), new Pt(10, -0.011f, 0.222f, 0.102f)
    };

    void AboveFloor()
    {
        float y; if (!Floor(root.position + Vector3.down * Mathf.Max(0f, fall - 0.1f), 1.5f, out y)) return;
        bool apart = Clip == "Death_CutInHalf" || Clip == "Death_Quick"; float low = 0f, lowTop = 0f; int gone = loose || Clip == "Death_LostRotor_Start" || Clip == "Death_Quick" ? (Facing > 0 ? ArmR : ArmL) : -1;
        foreach (Pt s in Skin)
        {
            if (gone >= 0 && (s.b == gone || s.b == gone + 1)) continue;
            float d = y - bone[s.b].TransformPoint(s.v).y; bool top = apart && (s.b == Top || s.b == Ant1 || s.b == Ant2); if (top) lowTop = Mathf.Max(lowTop, d); else low = Mathf.Max(low, d);
        }
        if (low > 0f) body.position += Vector3.up * low;
        if (apart && lowTop - low > 0f) { bone[Top].position += Vector3.up * (lowTop - low); bone[Ant1].position += Vector3.up * (lowTop - low); }
    }

    // ------------------------------------------------------------------ lens and chip light

    struct Lamp { public Renderer r; public int slot; public Color full; public bool glows; }
    readonly List<Lamp> lamps = new List<Lamp>(); MaterialPropertyBlock block;
    void FindLights()
    {
        block = new MaterialPropertyBlock();
        foreach (Renderer r in renderers)
        {
            Material[] m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++)
            {
                if (m[i] == null) continue; bool chip = m[i].name.StartsWith("M_Drone_ChipLight"); if (!chip && !m[i].name.StartsWith("M_Drone_Lens")) continue;
                string s = chip ? "_EmissionColor" : "_BaseColor"; if (m[i].HasProperty(s)) lamps.Add(new Lamp { r = r, slot = i, full = m[i].GetColor(s), glows = chip });
            }
        }
    }
    void UpdateLights(float dt)
    {
        Vector2 d; float to = 1f; if (Dark.TryGetValue(Clip, out d)) to = 1f - Mathf.Clamp01((ClipTime - d.x) / (d.y - d.x)); light_ = Mathf.MoveTowards(light_, to, dt / 0.1f); bool all = light_ >= 1f; if (all && !dark) return;
        foreach (Lamp l in lamps) { block.Clear(); if (!all) block.SetColor(l.glows ? "_EmissionColor" : "_BaseColor", l.full * (l.glows ? light_ : 0.15f + 0.85f * light_)); l.r.SetPropertyBlock(all ? null : block, l.slot); }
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
