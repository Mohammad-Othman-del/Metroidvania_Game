using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays Forge's clips and lets one flow into the next. It does not move Forge and it never decides damage: your code does.
/// It works the same way as SparkAnimator.
///
/// Call this once per frame, in Update, after you have worked out the velocity:
///     forge.SetMotion(direction, velocity, grounded);
/// on the frame a dash starts, on the ground or in the air:
///     forge.Dash();        or, when he dashes against the way he runs:  forge.DashBack(facing);
/// and when an attack or ability starts or is cut short:
///     forge.PlayAttack(clipName, duration);      forge.StopAttack();
///     forge.PlayMove("Attack_3");                // the same, at the clip's own length
///     forge.StartBrace();  forge.BraceHit();  forge.HoldUp(true);  forge.EndBrace();
///     forge.GroundSlam();                        // on the ground or in the air. SlamHit fires when the fists reach the floor
///     forge.LiftLoad();  forge.ThrowLoad();  forge.LaunchPartner();
///     forge.StartCharge();  forge.ChargeSmash();  forge.StopCharge();
///     forge.StartHeatShield();  forge.EndHeatShield();
///     forge.ReceiveCharge();  forge.ShockPunch();
///     forge.SetPushing(true);
///     forge.Hit(heavy, fromBehind);  forge.HitFrom(attackerPosition, heavy);  forge.KnockDown();  forge.GetUp();  forge.Die();  forge.Respawn();
///
/// The clips are made for the timings in the timing table. PlayAttack still fits a clip to the duration you pass,
/// so an old, shorter duration would speed it up.
///
/// direction: what the player is pressing, -1 left, 0 nothing, 1 right.
/// Forge turns by himself, so do not rotate or flip this object in your own code.
/// Expects a side-on camera that looks along +Z, with right on screen = +X.
/// Needs an Animator whose controller has one state per clip, named like the clip (Tools > Forge > 1. Build clip controller).
/// </summary>
[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public class ForgeAnimator : MonoBehaviour
{
    public enum State
    {
        Idle, LookAround, CheckArms,
        RunStart, Run, RunStop, Turn,
        Takeoff, Airborne, Land,
        Dash, DashEnd,
        DashBack, DashBackEnd,
        Attack,
        DashAir
    }
    /// <summary>Abilities that last as long as your code wants.</summary>
    public enum Stance { None, Brace, HoldUp, Carry, Heat, Charge, Push }

    [Tooltip("Upward speed at the start of your jump, in m/s. Used to choose between the rise, apex and fall poses.")]
    [SerializeField] float jumpSpeed = 15.56f;
    [Tooltip("How long your dash lasts, in seconds, on the ground and in the air. The dash pose holds for this long.")]
    [SerializeField] float dashTime = 0.22f;
    [Tooltip("Seconds of standing still before Forge looks around or checks his arms.")]
    [SerializeField] float idleWaitMin = 5f;
    [SerializeField] float idleWaitMax = 10f;
    [Tooltip("Degrees Forge turns towards the camera while standing still (0 = stays side-on).")]
    [SerializeField, Range(0f, 90f)] float idleTurnAngle = 45f;
    [Tooltip("Seconds of standing still before he starts turning towards the camera.")]
    [SerializeField, Min(0f)] float idleTurnDelay = 0.35f;
    [Tooltip("Seconds the turn towards the camera takes. Turning back to run is quicker.")]
    [SerializeField, Min(0.01f)] float idleTurnTime = 0.6f;
    [Tooltip("His eyes dim while he is down and go out when he dies. Switch this off if your own script sets their glow.")]
    [SerializeField] bool dimLights = true;
    [Tooltip("Falls of more than this many metres end in the hero landing, on one knee. Measured from the highest point.")]
    [SerializeField, Min(0f)] float heroFallHeight = 6f;
    [Tooltip("What his feet can stand on. Set this to your floor layers. Triggers, characters and anything with a Rigidbody are ignored.")]
    [SerializeField] LayerMask groundLayers = ~0;

    // Facts about the clips. Change these only if the clips change.
    const float Frame = 1f / 60f;
    const float RunClipSpeed = 4.2f;                             // ground speeds at which the feet do not slide
    const float SkidEnds = 0.295f, SkidBrake = 22f;                                // running, he turns round: he slides until here, then he pushes off
    const float BraceWalkSpeed = 1.95f, BraceBlowOver = 0.17f, CarryWalkSpeed = 1.1f, HeatWalkSpeed = 1.35f, PushSpeed = 0.95f, ChargeClipSpeed = 18f;
    const float HeroLow = 0.40f, HeroKneels = 0.55f;             // hero landing: he can act from here on, and until here he is low enough to push off into the run
    const float LauncherInAir = 0.60f;                           // from here on Launcher lands again: wrong if the hit carries him up
    const float LightHitOver = 0.22f, HeavyHitOver = 0.60f, UpAgain = 2.35f;      // from here on a new press ends the hit, or GetUp
    const float FallHangs = 0.45f;                               // hit in the air: Knockdown waits here until he reaches the floor
    const float StillFalling = 1.00f, DeathLying = 2.60f;        // seconds into Knockdown, and where Death goes on from the lying pose
    const float SlamHits = 0.85f, AirHits = 0.05f, Grabs = 0.42f, LetsGo = 0.60f, PartnerLeaves = 1.12f, ChargeRuns = 0.53f, ChargeTaken = 1.10f, ShockHits = 0.78f;      // the moments of his abilities
    const float FaceRight = 90f, FaceLeft = 270f, FaceCamera = 180f;

    Animator animator;
    PoseBlender pose;
    Transform palmL, palmR, fistL, fistR;
    bool carriedUp;             // rising after a launcher hit: he keeps facing his target
    string next;                // what follows this move by itself
    float nextTime;             // and from which second of it
    bool hurt, hurtInAir;       // a hit is playing, or he is getting up
    float clock;                // seconds since the current state started
    float airTime, idleWait, standingTime;
    float idleTurn;             // 0 = side-on, 1 = turned towards the camera by idleTurnAngle
    float attackLength;
    int lastPress;
    float highest = float.NaN, fell;     // highest point since he left the floor, and how far he fell from it
    string moment; float momentTime;     // the moment of the ability that is playing and has not come yet
    bool slamFalls;                      // Ground Slam from the air: he is still on his way down
    bool dashBack; int dashBackFacing;   // the dash that was asked for goes backwards, and the way he faces in it
    float stoodStill;                    // seconds since he last moved inside a lasting ability
    float paused;                        // seconds of HitPause that are left
    bool dashRequested, lookedLast, attacking, mayTurn, onGround = true, failed;
    float pace;                          // forward speed of the object, m/s

    /// <summary>World height of the ground at a point (NaN = none). Leave it empty to use a raycast on Ground Layers. His feet follow it on slopes.</summary>
    public Func<Vector3, float> GroundHeight;
    static readonly RaycastHit[] floorHits = new RaycastHit[8];

    float FloorAt(Vector3 point)
    {
        if (GroundHeight != null) return GroundHeight(point);
        float best = float.NaN; Vector3 me = transform.position; Vector3 from = new Vector3(point.x, me.y + 1.0f, me.z);
        int n = Physics.RaycastNonAlloc(from, Vector3.down, floorHits, 1.6f, groundLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = floorHits[i].collider;
            if (c.attachedRigidbody != null || c is CharacterController || c.transform.root == transform.root || floorHits[i].normal.y < 0.5f) continue;
            if (float.IsNaN(best) || floorHits[i].point.y > best) best = floorHits[i].point.y;
        }
        return best;
    }

    public State Current { get; private set; }
    /// <summary>The lasting ability he is in now. None = nothing, or a normal attack.</summary>
    public Stance Holding { get; private set; }
    /// <summary>The clip on screen right now.</summary>
    public string Clip => pose != null ? pose.Clip : null;
    /// <summary>Seconds into the clip on screen.</summary>
    public float ClipTime => pose != null ? pose.ClipTime : 0f;
    /// <summary>The frame the fists of Ground Slam reach the floor. Position: between his fists.</summary>
    public event Action SlamHit;
    /// <summary>Heavy Throw: the frame he has hold of the load (parent it to LoadPoint from here on), and the frame it leaves his hands.</summary>
    public event Action LoadGrabbed, LoadThrown;
    /// <summary>The frame Spark leaves his palms. Until then Spark stands on LoadPoint.</summary>
    public event Action PartnerLaunched;
    /// <summary>Furnace Charge: the wind-up is over, start moving him now.</summary>
    public event Action ChargeStarted;
    /// <summary>Charged Fists: all the current is in his gauntlets.</summary>
    public event Action FistsCharged;
    /// <summary>Charged Fists: the frame the shock punch arrives.</summary>
    public event Action ShockLanded;
    /// <summary>Between his palms: where the load sits, or where Spark stands.</summary>
    public Vector3 LoadPoint => palmL != null && palmR != null ? (palmL.position + palmR.position) * 0.5f : transform.position;
    /// <summary>Front of each fist, in the world.</summary>
    public Vector3 LeftFist => fistL != null ? fistL.position : transform.position;
    public Vector3 RightFist => fistR != null ? fistR.position : transform.position;
    /// <summary>True for the first 0.40 s of the hero landing. Keep him in place until it is false.</summary>
    public bool IsLandingHard => pose != null && Current == State.Land && pose.Clip == "Land_Hero" && clock < HeroLow;
    /// <summary>Same as the setting in the Inspector.</summary>
    public float HeroFallHeight { get => heroFallHeight; set => heroFallHeight = value; }
    /// <summary>Seconds after the start of this attack at which the next one may start, for these times. The last air hit: when the clip is over.</summary>
    public static float NextAttackAt(string clipName, float startup, float active, float recovery) { return startup + active + (PoseBlender.NextAfter(clipName, out float next) ? next : recovery); }
    /// <summary>1 when Forge faces right, -1 when he faces left.</summary>
    public int Facing { get; private set; } = 1;
    public bool IsAttacking => attacking && !hurt && !IsDown;
    /// <summary>On the floor: from KnockDown or Die until GetUp or Respawn.</summary>
    public bool IsDown { get; private set; }
    public bool IsDead { get; private set; }

    void Awake()
    {
        NewIdleWait();
        Ready();
    }

    /// <summary>Sets the clips up on first use. False if the Animator has no controller with Forge's clips.</summary>
    bool Ready()
    {
        if (pose != null) return true;
        if (failed) return false;
        animator = GetComponent<Animator>();
        if (animator.runtimeAnimatorController == null)
        {
            failed = true;
            Debug.LogWarning("ForgeAnimator: the Animator on " + name + " has no controller. Run Tools > Forge > 1. Build clip controller and assign Forge_Clips.", this);
            return false;
        }
        var made = new PoseBlender(animator);
        if (!made.Has("Idle") || !made.Has("Run_Start") || !made.Has("Idle_Scan"))
        {
            failed = true; animator.enabled = true;
            Debug.LogWarning("ForgeAnimator: the controller on " + name + " does not hold his clips. Run Tools > Forge > 1. Build clip controller and assign Forge_Clips.", this);
            return false;
        }
        pose = made; pose.Ground = FloorAt;
        palmL = pose.Bone("Palm_L"); palmR = pose.Bone("Palm_R"); fistL = pose.Bone("Fist_Hit_L"); fistR = pose.Bone("Fist_Hit_R");
        transform.localRotation = SideOn();
        pose.Play("Idle", 0f, 0.01f, false);
        return true;
    }

    /// <summary>Call on the frame a dash starts, on the ground or in the air: in the air he plays Dash_Air. It ends any attack or ability at once, at any moment of it.</summary>
    public void Dash()
    {
        dashRequested = true; dashBack = false;
    }

    /// <summary>Call on the frame a ground dash starts that goes AGAINST the way he runs. He keeps facing that way, stamps, and hops backwards. Your code moves him back at 12 m/s for 0.22 s.
    /// facing = the way he faces during it (1 or -1): the way he was running. It also works in the first moment of a turn. After it he stands up, runs on, or turns round into the run by himself, from what you pass to SetMotion.</summary>
    public void DashBack(int facing = 0)
    {
        dashRequested = dashBack = true; dashBackFacing = facing < 0 ? -1 : facing > 0 ? 1 : Facing;
    }
    /// <summary>True during the backward dash itself, not while he lands.</summary>
    public bool IsDashingBack => Current == State.DashBack;

    /// <summary>Freezes the pose for this long and then goes on from the same point. Only needed if your hit pause does NOT set Time.timeScale to 0: that freezes him by itself.</summary>
    public void HitPause(float seconds) { paused = Mathf.Max(paused, seconds); }

    /// <summary>Turns Forge at once, for example when he spawns or changes room.</summary>
    public void SnapFacing(int direction)
    {
        Facing = direction < 0 ? -1 : 1;
        transform.localRotation = Turned();
    }

    /// <summary>
    /// Plays an attack clip (a state with this name in the controller), sped up or slowed down so it lasts
    /// exactly <paramref name="duration"/> seconds (the attack's startup + active + recovery). A duration of 0
    /// loops the clip at its own speed until the next call. While it plays,
    /// the run, jump and fall poses don't take over. On the ground every attack plants his feet.
    /// Returns false if there is no such clip yet: the game then shows its placeholder instead.
    /// Pass the player's Facing (1 or -1) if you can: then he always faces the same way as the hitbox. Without it he goes by the last direction pressed.
    /// </summary>
    public bool PlayAttack(string clipName, float duration, int facing = 0)
    {
        if (string.IsNullOrEmpty(clipName) || !Ready() || !pose.Has(clipName)) return false;
        bool loop = duration <= 0f; int before = Facing;
        attacking = true; Holding = Stance.None; moment = null; slamFalls = false;
        attackLength = loop ? float.PositiveInfinity : duration;
        // Without a facing: the same rule as PlayerController.FaceTowards. Between attacks he turns to where the stick points.
        if (facing != 0) Facing = facing < 0 ? -1 : 1;
        else if (lastPress != 0) Facing = lastPress;
        mayTurn = facing == 0;
        next = null; carriedUp = false; hurt = IsDown = IsDead = false;
        if (Facing == before) clipName = pose.Variant(clipName);           // an attack out of the run starts with the foot that is in front
        Go(State.Attack, clipName);
        pose.Speed = loop ? 1f : pose.Length(clipName) / duration;
        return true;
    }

    /// <summary>Plays any move at the speed it was made for: attacks, abilities and so on. Loops run until the next call.</summary>
    public bool PlayMove(string clipName, int facing = 0)
    {
        return !string.IsNullOrEmpty(clipName) && Ready() && pose.Has(clipName) && PlayAttack(clipName, pose.Loops(clipName) ? 0f : pose.Length(clipName), facing);
    }

    bool Then(bool started, string clip, float from = 0f) { if (started) { next = clip; nextTime = from; } return started; }

    void Follow(string clip, float from)
    {
        next = null; attacking = true; mayTurn = false; attackLength = float.PositiveInfinity;
        Go(State.Attack, clip, from); pose.Speed = 1f;
    }

    /// <summary>A clip that belongs to a lasting ability: it starts, and Lasting() decides what comes after it.</summary>
    bool Take(Stance stance, string clip, int facing = 0)
    {
        if (hurt && clock < HeavyHitOver || IsDown || !PlayMove(clip, facing)) return false;
        Holding = stance; attackLength = float.PositiveInfinity; return true;
    }

    void Mark(string name, float time) { moment = name; momentTime = time; }

    // ------------------------------------------------------------------ Shield Brace

    /// <summary>Button down: both forearms go up in front of him. He holds them there until EndBrace and may walk slowly, forwards and backwards. He never turns round while he holds them: he faces the way you pass here. It blocks from 0.20 s on.</summary>
    public bool StartBrace(int facing = 0) { return Take(Stance.Brace, "ShieldBrace_Start", facing); }
    /// <summary>The brace has caught a blow. Your code pushes him back a little (0.20 to 0.30 m within 0.15 s): his feet plough over the floor with it.</summary>
    public bool BraceHit() { return Holding == Stance.Brace && Keep("ShieldBrace_Block"); }
    /// <summary>True: he holds something up over his head, a crusher for example. False: back to the brace.</summary>
    public bool HoldUp(bool up = true, int facing = 0)
    {
        if (up) return Holding == Stance.HoldUp || Take(Stance.HoldUp, "ShieldBrace_HoldUp", facing);
        if (Holding != Stance.HoldUp) return false;
        Holding = Stance.Brace; return Keep("ShieldBrace_Loop");
    }
    /// <summary>Button up.</summary>
    public bool EndBrace() { return (Holding == Stance.Brace || Holding == Stance.HoldUp) && PlayMove("ShieldBrace_End", Facing); }
    public bool IsBracing => Holding == Stance.Brace;

    // ------------------------------------------------------------------ Ground Slam

    /// <summary>On the ground: both fists up, then into the floor. In the air he dives, and lands by himself when SetMotion says he is grounded. SlamHit fires when the fists reach the floor.</summary>
    public bool GroundSlam(int facing = 0)
    {
        if (IsDown) return false;
        if (onGround) { if (!PlayMove("GroundSlam", facing)) return false; Mark("slam", SlamHits); return true; }
        if (!Then(PlayMove("GroundSlam_Air_Start", facing), "GroundSlam_Air_Loop")) return false;
        slamFalls = true; return true;
    }

    // ------------------------------------------------------------------ Heavy Throw

    /// <summary>He takes hold of a load in front of him (0.90 m ahead of his origin) and lifts it over his head. LoadGrabbed fires at 0.42 s. Then he stands or walks with it until ThrowLoad or StopAttack.</summary>
    public bool LiftLoad(int facing = 0) { if (!Take(Stance.Carry, "HeavyThrow_Lift", facing)) return false; Mark("grab", Grabs); return true; }
    /// <summary>He throws it forward. LoadThrown fires at 0.60 s.</summary>
    public bool ThrowLoad(int facing = 0) { if (Holding != Stance.Carry || !PlayMove("HeavyThrow_Throw", facing != 0 ? facing : Facing)) return false; Mark("throw", LetsGo); return true; }
    /// <summary>He holds his palms out for Spark, who can step on from 0.35 s, and throws Spark straight up. PartnerLaunched fires at 1.12 s.</summary>
    public bool LaunchPartner(int facing = 0) { if (IsDown || !PlayMove("HeavyThrow_LaunchPartner", facing)) return false; Mark("launch", PartnerLeaves); return true; }
    /// <summary>Added for the game (not in the delivered script; keep it when the script is replaced): he already has the load,
    /// so he goes straight to holding it over his head, e.g. after a jump or a dash with it.</summary>
    public bool CarryLoad(int facing = 0) { return Take(Stance.Carry, "HeavyThrow_Hold", facing); }
    public bool IsCarrying => Holding == Stance.Carry;

    // ------------------------------------------------------------------ Furnace Charge

    /// <summary>He winds up on the spot for 0.53 s, then ChargeStarted fires: from then on your code moves him. He runs until ChargeSmash, StopCharge or StopAttack.</summary>
    public bool StartCharge(int facing = 0) { if (!Take(Stance.Charge, "FurnaceCharge_Start", facing)) return false; Mark("run", ChargeRuns); return true; }
    /// <summary>He hits a wall and goes through it. His feet fit a stop from 6.5 m/s in 0.11 s, as your PlayerController does it.</summary>
    public bool ChargeSmash() { return Holding == Stance.Charge && PlayMove("FurnaceCharge_Smash", Facing); }
    /// <summary>No wall: he brakes. His feet fit a stop from 6.5 m/s in 0.11 s, as your PlayerController does it.</summary>
    public bool StopCharge() { return Holding == Stance.Charge && PlayMove("FurnaceCharge_Stop", Facing); }
    /// <summary>True from the moment he runs.</summary>
    public bool IsCharging => Holding == Stance.Charge && moment == null;

    // ------------------------------------------------------------------ Heat Shield, Charged Fists, Push

    /// <summary>He closes up against the heat and may walk slowly. Protected from 0.35 s on.</summary>
    public bool StartHeatShield(int facing = 0) { return Take(Stance.Heat, "HeatShield_Start", facing); }
    public bool EndHeatShield() { return Holding == Stance.Heat && PlayMove("HeatShield_End", Facing); }

    /// <summary>Start it on the same frame as Spark's ChargedFists, facing Spark, 3.3 m apart. The current goes over from 0.70 to 1.10 s; FistsCharged fires at the end of it.</summary>
    public bool ReceiveCharge(int facing = 0) { if (IsDown || !PlayMove("ChargedFists_Receive", facing)) return false; Mark("charged", ChargeTaken); return true; }
    /// <summary>One huge shock punch. ShockLanded fires at 0.78 s.</summary>
    public bool ShockPunch(int facing = 0) { if (IsDown || !PlayMove("ChargedFists_Punch", facing)) return false; Mark("shock", ShockHits); return true; }

    /// <summary>While he pushes a heavy load. His steps follow the speed you move him at; standing still he leans on it.</summary>
    public void SetPushing(bool on, int facing = 0)
    {
        if (on && Holding != Stance.Push) Take(Stance.Push, "Push", facing);
        else if (!on && Holding == Stance.Push) StopAttack();
    }

    bool Keep(string clip) { if (!pose.Has(clip)) return false; Stance s = Holding; attacking = true; attackLength = float.PositiveInfinity; Go(State.Attack, clip); pose.Speed = 1f; Holding = s; return true; }

    /// <summary>Standing or walking inside an ability that lasts.</summary>
    void Lasting()
    {
        string now = pose.Clip; bool done = pose.Done; float speed = Mathf.Abs(pace); string stand = null, walk = null; float walkSpeed = 1f;
        switch (Holding)
        {
            case Stance.Brace: Guard(now, done, speed); return;
            case Stance.Carry: stand = "HeavyThrow_Hold"; walk = "HeavyThrow_Walk"; walkSpeed = CarryWalkSpeed; break;
            case Stance.Heat: stand = "HeatShield_Loop"; walk = "HeatShield_Walk"; walkSpeed = HeatWalkSpeed; break;
            case Stance.Charge:
                if (now == "FurnaceCharge_Start" && done) Keep("FurnaceCharge_Loop");
                if (pose.Clip == "FurnaceCharge_Loop") pose.Speed = Mathf.Clamp(speed / ChargeClipSpeed, 0.6f, 1.5f);
                return;
            case Stance.Push: pose.Speed = Mathf.Clamp(speed / PushSpeed, 0f, 1.8f); return;
            default: return;
        }
        if (now != stand && now != walk && !done) return;                                   // the start, or a blow on the brace, plays to its end
        bool walks = onGround && (speed > 0.25f || now == walk && speed > 0.1f);
        if (walks ? now != walk : now != stand) Keep(walks ? walk : stand);
        if (pose.Clip == walk) pose.Speed = Mathf.Clamp(speed / walkSpeed, 0.5f, 1.7f);
    }

    /// <summary>Behind his guard: standing, walking forwards, walking backwards. Which one follows from the way he moves and the way he faces. A change takes over the leg that fits, and the guard stays where it is.</summary>
    void Guard(string now, bool done, float speed)
    {
        const string stand = "ShieldBrace_Loop", ahead = "ShieldBrace_Walk", back = "ShieldBrace_Walk_Back";
        bool walks = now == ahead || now == back, moves = onGround && speed > (walks ? 0.1f : 0.25f);
        stoodStill = moves ? 0f : stoodStill + Time.deltaTime;
        // the start plays to its end, and so does a blow; but if he goes on walking he leaves it as soon as the guard is back
        if (now != stand && !walks && !done && !(now == "ShieldBrace_Block" && moves && pose.ClipTime > BraceBlowOver)) return;
        if (moves)
        {
            string want = pace < 0f ? back : ahead;
            if (now != want) { float from = pose.GuardStep(want); Keep(want); pose.Play(want, from, pose.BlendInto(want), false); }
            pose.Speed = Mathf.Clamp(speed / BraceWalkSpeed, 0.05f, 1.7f);
        }
        else if (now != stand && (!walks || stoodStill > 0.05f)) Keep(stand);       // the speed goes through zero when he changes direction: that is not standing
    }

    // ------------------------------------------------------------------ damage

    /// <summary>He is hit: a knock that hardly moves him, or one heavy step when heavy. fromBehind = the blow came from the side his back is on: then it throws him forward.
    /// It never moves him, your knockback does. Ignored while he is down. StopAttack does not end it.</summary>
    public bool Hit(bool heavy = false, bool fromBehind = false)
    {
        if (IsDown || !PlayMove((heavy ? "Hit_Heavy" : "Hit_Light") + (fromBehind ? "_Back" : ""), Facing)) return false;
        hurt = true; hurtInAir = !onGround; dashRequested = false; return true;
    }

    /// <summary>The same, and it works out by itself whether the blow came from behind. attacker = where it came from, in the world.</summary>
    public bool HitFrom(Vector3 attacker, bool heavy = false) { return Hit(heavy, (attacker.x - transform.position.x) * Facing < 0f); }

    /// <summary>Out of health: he falls on his back and stays there until GetUp, Die or Respawn. In the air he falls first and lands on the floor.</summary>
    public bool KnockDown()
    {
        if (IsDown) return true;
        if (!Then(PlayMove("Knockdown", Facing), "Downed_Loop")) return false;
        attackLength = float.PositiveInfinity; IsDown = true; return true;
    }

    /// <summary>His partner revives him, or your own respawn does it on the spot. The clip lasts 3.1 s; he stands from 2.35 s on, so you can give the controls back then.</summary>
    public bool GetUp()
    {
        if (!IsDown) return false;
        if (!PlayMove("GetUp", Facing)) return false;
        hurt = true; hurtInAir = false; return true;
    }

    /// <summary>He shuts down for good. Works standing, in the air, while he falls and while he lies there. The last pose stays until Respawn.</summary>
    public bool Die()
    {
        if (IsDead) return true;
        if (!Ready() || !pose.Has("Death")) return false;
        bool falling = IsDown && pose.Clip == "Knockdown" && pose.ClipTime < StillFalling;
        if (!IsDown && !onGround) { KnockDown(); falling = true; }
        if (falling) { next = "Death"; nextTime = DeathLying; }
        else if (IsDown) Follow("Death", DeathLying);
        else { PlayMove("Death", Facing); attackLength = float.PositiveInfinity; }
        IsDown = IsDead = true; return true;
    }

    /// <summary>Back on his feet at once, eyes on, without a clip.</summary>
    public void Respawn()
    {
        if (!Ready()) return;
        attacking = hurt = IsDown = IsDead = slamFalls = false; Holding = Stance.None; moment = null; next = null; attackLength = 0f; pose.Speed = 1f; highest = transform.position.y; fell = 0f;
        NewIdleWait(); Go(State.Idle, "Idle", 0f, 0.01f); pose.WakeUp();
    }

    /// <summary>How bright his eyes are right now, 0 to 1. Use it for a real light, if you add one.</summary>
    public float EyeLevel => pose != null ? pose.EyeLevel : 1f;

    /// <summary>The attack or ability was cut short (dodge, landing): the next SetMotion picks the right movement clip.</summary>
    public void StopAttack()
    {
        if (!attacking || hurt || IsDown)       // being hit is not an attack: it ends by itself, or with GetUp and Respawn
            return;
        EndAttack(); attackLength = 0f; pose.Speed = 1f;
    }

    void EndAttack() { attacking = slamFalls = false; Holding = Stance.None; moment = null; next = null; NewIdleWait(); }

    public void SetMotion(float direction, Vector2 velocity, bool grounded)
    {
        if (!Ready()) return;
        bool leftFloor = onGround && !grounded, leftAir = !onGround && grounded;
        airTime = grounded ? 0f : airTime + Time.deltaTime;
        onGround = grounded; pace = velocity.x * Facing;
        float height = transform.position.y / Mathf.Max(0.01f, transform.lossyScale.y);
        if (leftAir) fell = highest - height;
        if (grounded || leftFloor || float.IsNaN(highest)) highest = height; else highest = Mathf.Max(highest, height);

        int press = direction > 0.1f ? 1 : direction < -0.1f ? -1 : 0;
        lastPress = press;
        float speed = Mathf.Abs(velocity.x);

        if (IsDown) dashRequested = false;
        if (hurt)
        {
            // Once the jolt is over he may run, jump or dash out of it. The rest of the clip only plays if he does nothing.
            bool rises = pose.Clip == "GetUp", over = clock >= (rises ? UpAgain : pose.Clip.StartsWith("Hit_Heavy") ? HeavyHitOver : LightHitOver);
            bool acts = press != 0 && velocity.x * press > 1f || leftFloor && velocity.y > 0.5f || hurtInAir && !grounded;
            if (dashRequested && (over || !rises) || over && acts || clock >= attackLength - 1e-4f) { hurt = attacking = false; hurtInAir = false; NewIdleWait(); }
        }
        // A dash ends any attack, and so does a jump. Your code decides when it allows them; the poses can take it at any moment.
        if (attacking && !hurt && !IsDown && (dashRequested || leftFloor && velocity.y > 0.5f && !Launches(pose.Clip) && !pose.Clip.Contains("Air"))) EndAttack();
        if (IsDown && pose.Clip == "Knockdown") pose.Speed = !grounded && pose.ClipTime >= FallHangs ? 0f : 1f;
        if (attacking && slamFalls && grounded) { PlayMove("GroundSlam_Air_Land", Facing); Mark("slam", AirHits); fell = 0f; }
        else if (attacking && Holding != Stance.None && !hurt && !IsDown) Lasting();
        else if (attacking && pose.Clip != null)
        {
            // Touching down ends an air attack, and a hit that carries him up ends the launcher clip before it lands.
            if (grounded && leftAir && pose.Clip.StartsWith("Air_")) { attacking = false; next = null; Current = State.Airborne; }
            // carried up by the launcher: he sinks into the pose he starts the first air hit from
            else if (!grounded && Launches(pose.Clip) && pose.ClipTime > LauncherInAir) { attacking = false; next = null; carriedUp = true; Go(State.Airborne, "Launcher_Rise"); }
            else if (next != null && (IsDown ? pose.Done : clock >= attackLength - 1e-4f)) Follow(next, nextTime);
        }
        if (attacking)
        {
            if (clock < attackLength - 1e-4f)
            {
                // The attack owns the pose until it ends. Only if the direction was pressed on the same frame may he still turn round.
                if (mayTurn && press != 0 && press != Facing && clock <= Time.deltaTime * 1.01f)
                {
                    Facing = press; float keep = pose.Speed;
                    pose.Play(pose.Clip, pose.ClipTime, pose.BlendInto(pose.Clip), WorldSideOn(), true); pose.Speed = keep;
                }
                // With a load or the heat shield he may turn round on the spot. Behind his guard never: there he walks backwards.
                else if (press != 0 && press != Facing && (Holding == Stance.Carry || Holding == Stance.Heat) && pose.Clip != "HeavyThrow_Lift" && clock > 0.2f)
                {
                    Facing = press; float keep = pose.Speed; string clip = pose.Clip; float t = pose.ClipTime;
                    Current = State.Attack; clock = 0f; pose.Play(clip, t, 0.34f, WorldSideOn(), true); pose.Speed = keep;
                }
                return;
            }
            EndAttack();
        }
        pose.Speed = 1f;

        string now = pose.Clip;
        bool ends = pose.Done, cut = Current == State.Attack;      // coming out of an attack
        bool dashing = (Current == State.Dash || Current == State.DashBack || Current == State.DashAir) && clock < dashTime - 1e-4f && !(leftFloor && velocity.y > 0.5f);        // a jump ends it at once
        bool inAir = dashRequested && !grounded && !dashing && pose.Has("Dash_Air"), dashes = dashRequested && grounded && !dashing, backwards = dashes && dashBack; dashRequested = dashBack = false;
        if (grounded) carriedUp = false;
        bool low = grounded && IsLandingHard;                       // the first moment of the hero landing belongs to the landing
        // hit 1 and hit 2 in the air: as long as your code holds him up he hangs there and waits for the next press
        bool hangs = cut && !grounded && !inAir && Mathf.Abs(velocity.y) < 1f && pose.Has(now + "_Hang");
        if (hangs) carriedUp = true;
        bool turns = press != 0 && press != Facing && !dashing && (!carriedUp || inAir) && !low && !backwards;
        if (turns) Facing = press;

        if (backwards) { Facing = dashBackFacing; Go(State.DashBack, pose.Variant("Dash_Back")); }
        else if (dashes) Go(State.Dash, "Dash");
        else if (inAir) { carriedUp = false; Go(State.DashAir, "Dash_Air"); }
        else if (dashing) { }
        else if (hangs) Go(State.Airborne, now + "_Hang", 0f, 0.20f);
        else if (Current == State.DashAir && !grounded && velocity.y < 0.5f) Go(State.Airborne, "Dash_Air_End", 0f, turns ? 0.24f : 0.08f);
        else if (!grounded) Air(now, ends, turns, leftFloor, velocity.y);
        else if (low) { }
        else if (InAir) { if (velocity.y <= 0.1f) { bool hero = fell > heroFallHeight && pose.Has("Land_Hero"); fell = 0f; if (hero) Go(State.Land, "Land_Hero"); else if (press != 0 && speed > 2f) Go(State.Land, "Land_ToRun"); else Go(State.Land, "Land"); } }
        // out of the backward dash he turns round into the run without losing any speed: one clip for each side, so his chest always passes the camera
        else if (Current == State.DashBack) Go(State.DashBackEnd, turns ? Facing < 0 ? "Dash_Back_Turn" : "Dash_Back_Turn_Mirror" : press != 0 ? "Dash_Back_ToRun" : "Dash_Back_End");
        else if (turns)
        {
            // the faster he still goes the wrong way, the longer he slides
            float slides = velocity.x * press < 0f ? speed / SkidBrake : 0f;
            if (slides > 0.09f) Go(State.Turn, Facing > 0 ? "Turn_LeftToRight" : "Turn_RightToLeft", Mathf.Max(0f, SkidEnds - slides));
            else Go(State.RunStart, "Run_Start", 0f, 0.24f);
        }
        else if (Current == State.Dash) Go(State.DashEnd, press != 0 ? "Dash_ToRun" : "Dash_End");
        else if (press != 0) Running(now, ends, cut, speed);
        else Standing(now, ends, cut);
    }

    static bool Launches(string clip) => clip.StartsWith("Launcher") && clip != "Launcher_Rise";
    bool InAir => Current == State.Takeoff || Current == State.Airborne || Current == State.DashAir;

    // ------------------------------------------------------------------ states

    void Air(string now, bool ends, bool turns, bool leftFloor, float velocityY)
    {
        float fast = 0.33f * jumpSpeed;
        string clip = velocityY > fast ? "Jump_Rise" : velocityY > -fast ? "Jump_Apex" : "Jump_Fall";
        // rising from the launcher, or held up between two air hits: he stays in that pose until he really falls
        if (InAir && !turns && (now == "Launcher_Rise" ? velocityY > -fast && !ends : now.EndsWith("_Hang") && Mathf.Abs(velocityY) < 1f)) return;
        if (InAir && now == "Dash_Air_End" && !turns && !ends && velocityY < 0.5f) return;       // his legs swing back under him, then he falls
        if (InAir && now.EndsWith("_Hang")) carriedUp = false;       // he falls: now he may turn round again
        if (!InAir)
        {
            if (velocityY > 0.5f && (leftFloor || Current != State.Attack)) Go(State.Takeoff, "Jump_Takeoff");
            else if (Current == State.Attack || Current == State.Dash || Current == State.DashBack || airTime > 0.06f) Go(State.Airborne, clip);       // out of an air attack, or ran off a ledge
        }
        else if (turns) Go(State.Airborne, clip, 0f, 0.24f);
        else if (Current == State.Takeoff && !ends && velocityY > fast) { }
        else if (now != clip) Go(State.Airborne, clip);
    }

    /// <summary>Every way into the run ends on a known frame of it, so the legs never lose the beat.</summary>
    void Running(string now, bool ends, bool cut, float speed)
    {
        if (cut) Go(State.RunStart, "Run_Start");
        else if (now == "Land_Hero" && clock < HeroKneels) Go(State.Land, "Land_Hero_ToRun");
        else if (now == "Run_Start" || now == "Land_ToRun" || now == "Land_Hero_ToRun" || now == "Dash_ToRun" || now.StartsWith("Dash_Back_T") || now.StartsWith("Turn")) { if (ends) Go(State.Run, "Run", pose.RunFrame() * Frame); }
        else if (now != "Run") Go(State.RunStart, "Run_Start");
        if (pose.Clip == "Run") pose.Speed = Mathf.Clamp(speed / RunClipSpeed, 0.5f, 1.8f);
        // He slides as long as your code brakes. If it lets him go the other way sooner, he shortens the slide and catches up.
        if ((Current == State.Turn || now == "Dash_Back_ToRun") && pose.ClipTime < SkidEnds && pace > 0.5f) pose.Speed = 2.2f;
    }

    void Standing(string now, bool ends, bool cut)
    {
        bool running = now == "Run" || now == "Run_Start" || now == "Land_ToRun" || now == "Land_Hero_ToRun" || now == "Dash_ToRun" || now.StartsWith("Dash_Back_T") || now.StartsWith("Turn");
        if (running)
        {
            // There are two stops, one for each foot. Pick the one that fits the leg he has in front.
            NewIdleWait();
            float f = pose.RunFrame();
            Go(State.RunStop, f > 26f && f < 55f ? "Run_Stop" : "Run_Stop_Mirror");
        }
        else if (cut || (now != "Idle" && ends)) { NewIdleWait(); Go(State.Idle, "Idle"); }
        else if (Current == State.Idle && clock > idleWait)
        {
            lookedLast = !lookedLast;
            if (lookedLast) Go(State.LookAround, "Idle_Scan"); else Go(State.CheckArms, "Idle_SelfCheck");
        }
    }

    void NewIdleWait()
    {
        idleWait = UnityEngine.Random.Range(idleWaitMin, idleWaitMax);
    }

    void Go(State state, string clip, float time = 0f, float blend = -1f)
    {
        Current = state;
        clock = 0f;
        if (!IsStanding) { idleTurn = 0f; standingTime = 0f; }      // side-on again: his body turns back during the blend
        Quaternion rotation = IsStanding ? WorldTurned() : WorldSideOn();
        pose.Play(clip, time, blend < 0f ? pose.BlendInto(clip) : blend, rotation, Quaternion.Angle(rotation, transform.rotation) > 0.1f);
    }

    // ------------------------------------------------------------------ facing

    bool IsStanding => Current == State.Idle || Current == State.LookAround || Current == State.CheckArms;
    float Yaw => Facing > 0 ? FaceRight : FaceLeft;
    Quaternion SideOn() => Quaternion.Euler(0f, Yaw, 0f);
    /// <summary>Standing still, Forge turns part of the way towards the camera. Moving, he is side-on.</summary>
    Quaternion Turned() => Quaternion.Euler(0f, Yaw + (FaceCamera - Yaw) * (idleTurnAngle / 90f) * idleTurn * idleTurn * (3f - 2f * idleTurn), 0f);
    Quaternion WorldSideOn() => transform.parent != null ? transform.parent.rotation * SideOn() : SideOn();
    Quaternion WorldTurned() => transform.parent != null ? transform.parent.rotation * Turned() : Turned();

    // Runs after all movement of this frame.
    void LateUpdate()
    {
        if (!Ready()) return;
        float dt = Time.deltaTime;
        if (paused > 0f) { paused -= Time.unscaledDeltaTime; dt = 0f; }
        clock += dt;
        if (IsStanding)
        {
            standingTime += dt;
            if (standingTime >= idleTurnDelay) idleTurn = Mathf.MoveTowards(idleTurn, 1f, dt / idleTurnTime);
        }
        transform.localRotation = Turned();
        pose.DimLights = dimLights;
        // The height of this object is the floor while he stands on something. In the air there is no floor.
        pose.Tick(dt, onGround ? transform.position.y : transform.position.y - 100f);
        // after the pose, so LoadPoint and the fists are where they are on this very frame
        if (attacking && moment != null && pose.ClipTime >= momentTime)
        {
            string m = moment; moment = null;
            switch (m)
            {
                case "slam": SlamHit?.Invoke(); break;
                case "grab": LoadGrabbed?.Invoke(); break;
                case "throw": LoadThrown?.Invoke(); break;
                case "launch": PartnerLaunched?.Invoke(); break;
                case "run": ChargeStarted?.Invoke(); break;
                case "charged": FistsCharged?.Invoke(); break;
                case "shock": ShockLanded?.Invoke(); break;
            }
        }
    }

    // ==================================================================
    // From here on: how the poses are mixed. Nothing in it needs changing.
    // ==================================================================

    /// <summary>
    /// Plays Forge's clips and lets one flow into the next.
    /// A new clip starts at once, on the frame it is asked for. What is left of the old pose, and the speed it was moving at, fades out on top of it.
    /// Feet that stand on the floor stay where they stand until the new clip lifts them. No foot goes under the floor.
    /// It never moves the game object. It only needs an Animator whose controller has one state per clip, named like the clip.
    /// </summary>
    sealed class PoseBlender
    {
        sealed class Leg
        {
            public Transform upper, mid, lower, foot;
            public Transform[] pointBone;       // heel, ball, tip of the toes, inner edge
            public Vector3[] point;
            public float kneeSide;
            public Vector3 ball, oldBall;       // ball of the foot in the model's space: on screen now, and one frame ago
            public Vector3 off, offSpeed;       // distance from the new clip's foot, fading out
            public bool follow, hold, steer; public float time, hop;
            public float ground, tilt; public Vector3 last;          // height and slope of the ground under this foot
            public float drift, step = -1f, stepFrom, lift;      // attacks: how far the standing foot is from the clip's, because the game moved him
        }

        const float MinFold = 0.533f;           // hip to ankle distance: his knee bends 100 degrees and no more
        const float StepFold = 0.52f;           // a little closer for the moment of a quick step during an attack
        const float Limbs = 0.14f;              // arms and legs never blend faster than this, so they trail the body a little
        const float Carry = 0.6f;               // seconds his weight takes to settle over the planted feet
        const float HeadAside = 32f;            // degrees his head turns towards the camera while he lies on the floor
        const float Frame = 1f / 60f;
        readonly Animator animator;
        readonly Transform model, hips, head;
        readonly Vector3 face;                  // the way his eye points, in the head's own space
        float aside;
        readonly Transform[] bones;
        readonly bool[] limb;
        readonly Quaternion[] poseQ, oldQ;      // what was on screen in the last frame, and in the one before
        readonly Vector3[] poseP, oldP;
        readonly Vector3[] offR, offRSpeed, offP, offPSpeed;
        readonly Leg[] legs;
        readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        readonly int hipsIndex;
        Vector3 lastPosition; float still;
        bool fresh; float lastPace, carrySpeed, carryTime = 9f;       // his weight carrying on when he brakes into an attack
        float blendTime = 1f, blendLength = 1f, limbLength = 1f, lastDt = Frame, floor, size = 1f;

        public string Clip { get; private set; }
        public float ClipTime { get; private set; }
        public float Speed = 1f;
        /// <summary>World height of the ground at a point, or NaN if there is none. His feet follow it, up and down slopes. Null = the ground is as flat as the floor under his feet.</summary>
        public Func<Vector3, float> Ground;
        /// <summary>How far your code moves him forward during a wind-up, in metres, and by when, in seconds. The clips count on it, so the feet stay put.
        /// Other values work too: then he shuffles his feet once.</summary>
        static readonly Dictionary<string, Vector2> Travel = new Dictionary<string, Vector2>
        {
            { "Attack_1", new Vector2(0.32f, 0.27f) }, { "Attack_2", new Vector2(0.22f, 0.27f) }, { "Attack_3", new Vector2(0.55f, 0.54f) },
            { "Launcher", new Vector2(0.3f, 0.34f) }, { "Attack_1_Run", new Vector2(0.42f, 0.27f) }, { "Attack_1_Run_Mirror", new Vector2(0.42f, 0.27f) },
            { "Launcher_Run", new Vector2(0.42f, 0.34f) }, { "Launcher_Run_Mirror", new Vector2(0.42f, 0.34f) }, { "ChargedFists_Punch", new Vector2(0.8f, 0.6f) }
        };
        /// <summary>He is running, so an attack can take its planting step out of the stride.</summary>
        bool Runs { get { return Clip == "Run" || Clip == "Dash_ToRun" || Clip == "Land_ToRun" || (Clip == "Run_Start" || Clip == "Land_Hero_ToRun") && ClipTime > 0.3f || Clip != null && (Clip.StartsWith("Turn") || Clip.StartsWith("Dash_Back_T")) && ClipTime > 0.4f; } }
        /// <summary>Which frame of Run a clip that leads into it is on. The left foot lands at 0, the right one at 29. Those clips are made for 6.5 m/s, Run for 4.2: they go through it 1.55 times as fast.</summary>
        public float RunFrame() { float f = ClipTime / Frame; if (Clip == "Run") return Mathf.Repeat(f, 58f); f *= 1.5476f; return Mathf.Repeat(Clip == "Run_Start" ? f - 0.9f : Clip == "Turn_RightToLeft" ? f + 1f : Clip == "Turn_LeftToRight" ? f + 30f : Clip == "Land_ToRun" ? f + 0.6f : Clip == "Dash_ToRun" ? f + 27.4f : Clip == "Dash_Back_ToRun" ? f + 26.04f : Clip == "Dash_Back_Turn" ? f + 32.94f : Clip == "Dash_Back_Turn_Mirror" ? f + 30.62f : Clip == "Land_Hero_ToRun" ? f - 5f : f, 58f); }
        /// <summary>The clip that fits his legs: out of the run, the foot that is in front or coming down is the planting step.</summary>
        public string Variant(string clip)
        {
            float f = RunFrame(); bool right = f > 13f && f < 42f; string v;          // right = his right foot is in front
            if (clip == "Dash_Back")
            {
                bool strides = Clip == "Run" || Clip != null && (Clip.EndsWith("ToRun") || Clip == "Run_Start" || Clip.StartsWith("Dash_Back_T"));
                if (Clip != null && Clip.StartsWith("Turn")) right = ClipTime < 0.25f ? Clip == "Turn_LeftToRight" : right; else if (!strides) right = false;
                v = right ? "Dash_Back_Mirror" : clip; return clips.ContainsKey(v) ? v : clip;
            }
            if (!Runs || clip != "Attack_1" && clip != "Launcher") return clip;
            v = clip + (right ? "_Run_Mirror" : "_Run");
            return clips.ContainsKey(v) ? v : clip;
        }
        /// <summary>When the next attack may start: seconds into the recovery. Attacks that are not in this list end the combo.</summary>
        static readonly Dictionary<string, float> NextFrom = new Dictionary<string, float>
        {
            { "Attack_1", 0.15f }, { "Attack_2", 0.15f }, { "Attack_3", 0.48f }, { "Air_1", 0.14f }, { "Air_2", 0.14f }, { "Attack_1_Run", 0.15f },
            { "Attack_1_Run_Mirror", 0.15f }
        };
        public static bool NextAfter(string clip, out float recovery) { return NextFrom.TryGetValue(clip, out recovery); }
        static readonly string[] Grounded = { "Attack_", "Launcher", "ShieldBrace", "GroundSlam", "HeavyThrow", "HeatShield", "ChargedFists", "FurnaceCharge_Start", "Hit_" };

        static bool Aloft(string clip) { return clip.StartsWith("Air_") || clip.Contains("_Air") || clip == "Launcher_Rise"; }
        /// <summary>Moves that plant his feet.</summary>
        static bool Plants(string clip) { if (Aloft(clip) || clip.EndsWith("_Walk") || clip.EndsWith("_Walk_Back")) return false; foreach (string g in Grounded) if (clip.StartsWith(g)) return true; return false; }
        static float Moved(string clip, float time) { Vector2 t; return Travel.TryGetValue(clip, out t) ? t.x * Mathf.Clamp01(time / t.y) : 0f; }
        public Transform Bone(string name) { return Find(model, name); }
        public float Length(string clip) { return clips[clip].length; }
        public bool Has(string clip) { return clips.ContainsKey(clip); }
        public bool Loops(string clip) { return clips[clip].isLooping; }
        public bool Done { get { return !Loops(Clip) && ClipTime >= clips[Clip].length - 1e-4f; } }

        /// <summary>How long the old pose takes to fade when this clip starts, in seconds.</summary>
        public float BlendInto(string clip)
        {
            if (clip.StartsWith("Idle")) return 0.28f;
            if (clip.StartsWith("GroundSlam_Air")) return clip.EndsWith("_Land") ? 0.05f : 0.08f;
            switch (clip)
            {
                case "Dash": return 0.11f;
                case "Dash_Air": return 0.09f;
                case "Dash_Air_End": return 0.08f;
                case "Dash_Back": case "Dash_Back_Mirror": return 0.09f;
                case "Dash_Back_End": case "Dash_Back_ToRun": case "Dash_Back_Turn": case "Dash_Back_Turn_Mirror": return 0.08f;
                case "Launcher_Rise": return 0.14f;
                case "Launcher": return Clip != null && Clip.StartsWith("Attack_") ? 0.22f : 0.16f;
                case "Jump_Takeoff": return Clip != null && Plants(Clip) ? 0.15f : 0.10f;
                case "Hit_Light": case "Hit_Heavy": case "Hit_Light_Back": case "Hit_Heavy_Back": case "Knockdown": case "ShieldBrace_Block": return 0.08f;
                case "Land_Hero": return 0.09f;
                case "Land_Hero_ToRun": return 0.14f;
                case "FurnaceCharge_Loop": return 0.08f;
                case "FurnaceCharge_Smash": case "FurnaceCharge_Stop": return 0.12f;
                case "GetUp": return Clip == "Death" ? 0.45f : 0.16f;
                case "Land": case "Land_ToRun": case "Run": return 0.14f;
                case "Jump_Apex": case "Jump_Fall": return 0.20f;
                case "ShieldBrace_HoldUp": return 0.30f;
                case "ShieldBrace_Loop": return Clip == "ShieldBrace_HoldUp" ? 0.30f : 0.20f;
                case "ShieldBrace_Walk": case "ShieldBrace_Walk_Back": case "HeavyThrow_Walk": case "HeatShield_Walk": case "HeavyThrow_Hold": case "HeatShield_Loop": return 0.24f;
                case "Push": return 0.26f;
            }
            if (Plants(clip) || Aloft(clip)) return Clip != null && (Plants(Clip) || Aloft(Clip)) ? 0.12f : 0.16f;      // out of the move before it the poses match already
            return 0.18f;
        }

        public PoseBlender(Animator animator)
        {
            this.animator = animator;
            model = animator.transform;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.enabled = false;       // evaluated by hand in Tick, so the order is always clip, blend, legs
            foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips) clips[c.name] = c;

            Transform root = Find(model, "Root");
            if (root == null) throw new Exception("Forge: no bone called Root under " + model.name);
            var list = new List<Transform>();
            Collect(root, list);
            bones = list.ToArray(); int n = bones.Length;
            poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n];
            offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n]; limb = new bool[n];
            for (int i = 0; i < n; i++) for (Transform t = bones[i]; t != null && t != root; t = t.parent) if (t.name.StartsWith("Shoulder") || t.name.StartsWith("UpperArm") || t.name.StartsWith("UpperLeg")) limb[i] = true;
            hips = Find(root, "Hips");
            hipsIndex = Array.IndexOf(bones, hips);
            head = Find(root, "Head"); Evaluate("Idle", 0f); face = Quaternion.Inverse(head.rotation) * model.forward;
            FindLights();
            lastPosition = model.position;
            legs = new[] { MakeLeg(root, "L"), MakeLeg(root, "R") };
        }

        public void Play(string clip, float time = 0f, bool turn = false) { Play(clip, time, BlendInto(clip), turn); }

        /// <summary>Where a walk behind the guard has to start so that its feet are closest to where his feet are now.</summary>
        public float GuardStep(string clip)
        {
            if (!clips.ContainsKey(clip)) return 0f;
            float best = float.MaxValue, at = 0f, length = Length(clip);
            for (float t = 0f; t < length - 0.01f; t += 2f * Frame)
            {
                Evaluate(clip, t); float cost = 0f;
                var low = new[] { Low(legs[0]), Low(legs[1]) }; foreach (Leg l in legs) { Vector3 off = Ball(l) - l.ball; off.y *= 1.5f; cost += off.sqrMagnitude; }
                Evaluate(clip, t + 0.05f); for (int j = 0; j < 2; j++) if (low[j] > 0.008f && Low(legs[j]) < low[j]) cost += 0.06f;      // a foot that stands now may lift, but it cannot be on its way down
                if (cost < best) { best = cost; at = t; }
            }
            for (int i = 0; i < bones.Length; i++) { bones[i].localRotation = poseQ[i]; bones[i].localPosition = poseP[i]; }
            return at;
        }

        /// <summary>Start a clip. turn = the caller wants the model to face the other way from now on.</summary>
        public void Play(string clip, float time, float blend, bool turn) { Play(clip, time, blend, turn ? Quaternion.AngleAxis(180f, Vector3.up) * model.rotation : model.rotation, turn); }

        /// <summary>Start a clip and set the model's rotation. His body stays as it is in the world and turns to the new rotation during the blend.</summary>
        public void Play(string clip, float time, float blend, Quaternion rotation, bool turn)
        {
            if (!clips.ContainsKey(clip)) { Debug.LogWarning("Forge has no clip called " + clip); return; }
            if (Clip == null)
            {
                Clip = clip; ClipTime = time; model.rotation = rotation; lastPosition = model.position; Evaluate(clip, time); blendTime = blendLength = limbLength = 1f;
                foreach (Leg l in legs) { l.kneeSide = KneeSide(l); l.ball = l.oldBall = Ball(l); }
                for (int i = 0; i < bones.Length; i++) { poseQ[i] = oldQ[i] = bones[i].localRotation; poseP[i] = oldP[i] = bones[i].localPosition; }
                return;
            }
            if (turn && !clip.StartsWith("Turn") && !clip.StartsWith("Dash_Back")) blend = Mathf.Max(blend, clip == "Dash_Air" ? 0.20f : 0.26f);          // all that weight does not spin round in an instant
                else if (!clip.StartsWith("Turn") && !clip.StartsWith("Dash_Back") && !clip.StartsWith("Run") && (Clip.StartsWith("Turn") && ClipTime < 0.35f || Clip.StartsWith("Dash_Back_Turn") && ClipTime < 0.25f)) blend = Mathf.Max(blend, 0.24f);          // the same when something stops him halfway round
                else if (Clip == "Dash" && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.22f);
                else if (Clip == "Dash_Air" && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.18f);
                else if ((Clip == "Dash_Back" || Clip == "Dash_Back_Mirror") && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.18f);
                int count = bones.Length; float T = Mathf.Max(0.001f, blend), TL = Mathf.Max(T, Limbs), g = Frame / Mathf.Max(lastDt, 1e-4f);
            for (int i = 0; i < count; i++) { bones[i].localRotation = poseQ[i]; bones[i].localPosition = poseP[i]; }
            float[] stoodAt = { Low(legs[0]), Low(legs[1]) };
            var nowQ = (Quaternion[])poseQ.Clone(); var nowP = (Vector3[])poseP.Clone(); var wasQ = (Quaternion[])oldQ.Clone(); var wasP = (Vector3[])oldP.Clone();
            var nowBall = new[] { legs[0].ball, legs[1].ball }; var wasBall = new[] { legs[0].oldBall, legs[1].oldBall };
            if (turn)       // the game object turns round. The hips carry the turn, so his body stays as it was in the world.
            {
                Transform root = hips.parent; Quaternion q0 = root.rotation * nowQ[hipsIndex], q1 = root.rotation * wasQ[hipsIndex];
                Vector3 p0 = root.TransformPoint(nowP[hipsIndex]), p1 = root.TransformPoint(wasP[hipsIndex]);
                for (int j = 0; j < 2; j++) { nowBall[j] = model.TransformPoint(nowBall[j]); wasBall[j] = model.TransformPoint(wasBall[j]); }
                model.rotation = rotation;
                Quaternion back = Quaternion.Inverse(root.rotation);
                nowQ[hipsIndex] = back * q0; wasQ[hipsIndex] = back * q1; nowP[hipsIndex] = root.InverseTransformPoint(p0); wasP[hipsIndex] = root.InverseTransformPoint(p1);
                for (int j = 0; j < 2; j++) { nowBall[j] = model.InverseTransformPoint(nowBall[j]); wasBall[j] = model.InverseTransformPoint(wasBall[j]); }
            }

            bool onGround = Mathf.Abs(floor) < 0.01f, plants = Plants(clip); fresh = plants && !clip.StartsWith("Hit_"); if (!fresh) carrySpeed = 0f;
            still = 0f; foreach (Leg l in legs) { l.drift = 0f; l.step = -1f; l.lift = 0f; }

            // where the new clip is now, one frame later, and what its feet do in the next quarter of a second
            var later = new float[2, 5]; var ball0 = new Vector3[2]; var ball1 = new Vector3[2]; var nextQ = new Quaternion[count]; var nextP = new Vector3[count];
            for (int k = 1; k <= 4; k++) { Evaluate(clip, time + 0.06f * k); for (int j = 0; j < 2; j++) later[j, k] = Low(legs[j]); }
            Evaluate(clip, time + Frame);
            for (int i = 0; i < count; i++) { nextQ[i] = bones[i].localRotation; nextP[i] = bones[i].localPosition; }
            for (int j = 0; j < 2; j++) ball1[j] = Ball(legs[j]);
            Evaluate(clip, time);
            for (int j = 0; j < 2; j++) { ball0[j] = Ball(legs[j]); later[j, 0] = Low(legs[j]); }

            for (int i = 0; i < count; i++)
            {
                Quaternion q = Short(nowQ[i] * Quaternion.Inverse(bones[i].localRotation));
                if (i == hipsIndex && turn && q.w < 0.3f)       // about half a turn either way: always turn his chest past the camera (camera looks along +Z)
                {
                    float up = (hips.parent.rotation * new Vector3(q.x, q.y, q.z)).y;
                    if (up * model.forward.x < 0f) q = Minus(q);
                }
                Quaternion onward = Exp(Log(Short(nowQ[i] * Quaternion.Inverse(wasQ[i]))) * g) * nowQ[i];          // the old movement, one frame further
                Quaternion q2 = onward * Quaternion.Inverse(nextQ[i]);
                if (q.x * q2.x + q.y * q2.y + q.z * q2.z + q.w * q2.w < 0f) q2 = Minus(q2);
                float t = limb[i] ? TL : T;
                offR[i] = Log(q); offRSpeed[i] = Calm(offR[i], (Log(q2) - offR[i]) / Frame, t, 0.4f);
                offP[i] = nowP[i] - bones[i].localPosition; offPSpeed[i] = Calm(offP[i], (nowP[i] + (nowP[i] - wasP[i]) * g - nextP[i] - offP[i]) / Frame, t, 0.12f);
            }

            bool landing = clip.StartsWith("Land") && clip != "Land_Hero_ToRun";
            for (int j = 0; j < 2; j++)
            {
                Leg l = legs[j]; l.follow = l.hold = false; l.time = l.hop = 0f;
                l.off = nowBall[j] - ball0[j]; l.offSpeed = Calm(l.off, (nowBall[j] + (nowBall[j] - wasBall[j]) * g - ball1[j] - l.off) / Frame, T, 0.12f);
                float far = Mathf.Sqrt(l.off.x * l.off.x + l.off.z * l.off.z); bool stood = landing || stoodAt[j] - floor < 0.02f, down = later[j, 0] < 0.01f, lifts = false;
                for (int k = 1; k <= 4; k++) if (later[j, k] > 0.01f) lifts = true;
                if (plants && onGround)     // attacks: a standing foot stays where it is in the world, even while the game moves him
                {
                    l.follow = !(far > 0.30f && later[j, 1] > 0.01f);               // far away and about to lift: swing it round with the leg instead
                    if (!l.follow) l.hop = 0.08f;
                    else if (stood && down && far < 0.5f) { l.drift = l.off.z; l.off.y = l.off.z = 0f; l.offSpeed = Vector3.zero; }
                    else if (far > 0.04f) l.hop = Mathf.Min(0.08f, 0.012f + far * 0.3f);
                }
                else if (clip == "Dash") l.hop = stood ? 0.06f : 0f;                     // he shoots off: both feet leave the ground
                else if (stood && down && lifts && far < 0.34f) { l.follow = l.hold = true; l.offSpeed = Vector3.zero; l.off.y = 0f; }
                else if (far <= 0.04f || (landing && down))                         // already in the right place: follow the clip's foot exactly
                {
                    l.follow = true;
                    if (down || later[j, 1] < 0.01f) l.offSpeed = Vector3.zero;
                    if (landing && down) l.off.y = 0f;
                }
                else l.hop = Mathf.Min(0.11f, 0.012f + far * 0.4f);                 // too far away: a small step
            }
            for (int i = 0; i < count; i++) { bones[i].localRotation = nowQ[i]; bones[i].localPosition = nowP[i]; }          // on screen nothing has changed yet; that matters while time stands still
            Clip = clip; ClipTime = time; blendTime = 0f; blendLength = T; limbLength = TL;
        }

        /// <summary>Call once a frame, after the movement. floorY = world height of the ground under him.</summary>
        public void Tick(float dt, float floorY)
        {
            if (dt <= 0f) return;
            UpdateLights(dt);
            size = model.lossyScale.y; float moved = Vector3.Dot(model.position - lastPosition, model.forward) / size; lastPosition = model.position;
            if (Mathf.Abs(moved) > 1f) moved = 0f;                      // teleported
            floor = (floorY - model.position.y) / size; bool onGround = Mathf.Abs(floor) < 0.01f;
            float expected = Clip == "ShieldBrace_Block" ? moved : Moved(Clip, ClipTime + dt * Speed) - Moved(Clip, ClipTime);        // a blow on the brace shoves him back: there his feet plough over the floor with him
            ClipTime += dt * Speed; blendTime += dt; lastDt = dt;
            if (fresh)          // he was running: his weight carries on for a moment over the planted feet
            {
                fresh = false; float brake = lastPace - moved / dt;
                if (Mathf.Abs(brake) > 0.8f && onGround) { carrySpeed = Mathf.Clamp(brake, -4.5f, 4.5f); carryTime = 0f; }
            }
            lastPace = moved / dt; carryTime += dt;
            float carry = carryTime < Carry ? carrySpeed * carryTime * Mathf.Pow(1f - carryTime / Carry, 3f) : 0f;
            Evaluate(Clip, ClipTime);
            bool act = Plants(Clip), stand = act && onGround;
            still = Mathf.Abs(moved) < 0.1f * dt ? still + dt : 0f;
            for (int j = 0; j < 2; j++)
            {
                Leg l = legs[j]; l.oldBall = l.ball; l.lift = 0f; float low = Low(l); Vector3 ball = Ball(l);
                // the game moves him while he attacks (the step forward): a foot on the floor stays there, and steps up again once he has stopped
                if (!stand) { l.drift = 0f; l.step = -1f; }
                else if (l.step >= 0f)
                {
                    l.step += dt / 0.20f; float part = Mathf.Min(1f, l.step), m = Mathf.Clamp01((part - 0.12f) / 0.72f), s = Mathf.Sin(Mathf.PI * part);
                    l.drift = l.stepFrom * (1f - m * m * (3f - 2f * m)); l.lift = 0.05f * s * s;
                    if (part >= 1f) l.step = -1f;
                }
                else if (low < 0.006f)
                {
                    l.drift = Mathf.Clamp(l.drift - (moved - expected), -0.6f, 0.6f);
                    if ((still > 0.04f && Mathf.Abs(l.drift) > 0.06f || Mathf.Abs(l.drift) > 0.32f) && legs[1 - j].step < 0f) { l.step = 0f; l.stepFrom = l.drift; }
                }
                else l.drift *= Mathf.Max(0f, 1f - dt / 0.05f);
                if (l.hold && low > 0.008f) l.hold = false;
                if (!l.hold) l.time += dt;
                float a, b; if (Fade(l.time, limbLength, out a, out b)) l.follow = false;
                l.steer = l.follow || l.drift != 0f || carry != 0f;
                if (!l.steer) continue;
                ball.z += l.drift; ball += l.off * a + l.offSpeed * b;
                l.ball = ball;
            }
            float bodyA, bodyB, limbA, limbB; Fade(blendTime, blendLength, out bodyA, out bodyB); Fade(blendTime, limbLength, out limbA, out limbB);
            for (int i = 0; i < bones.Length; i++)
            {
                oldQ[i] = poseQ[i]; oldP[i] = poseP[i];
                float a = limb[i] ? limbA : bodyA, b = limb[i] ? limbB : bodyB;
                if (a > 0f) { bones[i].localRotation = Exp(offR[i] * a + offRSpeed[i] * b) * bones[i].localRotation; bones[i].localPosition += offP[i] * a + offPSpeed[i] * b; }
            }

            if (carry != 0f) hips.position += model.forward * (carry * size);
            float k = Mathf.Min(1f, blendTime / (act ? limbLength : blendLength)), arc = k < 1f ? Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.75f)) : 0f; arc *= arc;
            bool even = Mathf.Abs(model.lossyScale.x - size) < 0.02f * size;                    // squashed flat (the placeholder for being down): leave the legs alone
            if (even) foreach (Leg l in legs)
            {
                if (l.steer) Move(l, model.TransformPoint(l.ball) - l.pointBone[1].TransformPoint(l.point[1]));
                float low = Low(l) - floor, want = Mathf.Max(l.hop * arc, l.lift), up = Mathf.Max(low < want ? want - Mathf.Max(low, 0f) : 0f, low < 0f ? -low : 0f);
                if (up > 1e-5f) Move(l, Vector3.up * (up * size), l.step >= 0f || act && l.hop > 0f ? StepFold : MinFold);
            }
            float under = Mathf.Min(Low(legs[0]), Low(legs[1])) - floor;
            if (under < 0f) hips.position += Vector3.up * (-under * size);       // a leg that cannot fold further lifts the body instead

            for (int i = 0; i < bones.Length; i++) { poseQ[i] = bones[i].localRotation; poseP[i] = bones[i].localPosition; }
            foreach (Leg l in legs) l.ball = Ball(l);
            if (even) Slope(onGround && Ground != null && !Lies(Clip, ClipTime), dt, floorY);          // after the pose is remembered: the next move starts from the level pose
            // lying down he lets his head fall towards the camera (it looks along +Z), whichever way he faces: that is where his eye goes out
            bool lies = Lies(Clip, ClipTime);
            aside = Mathf.MoveTowards(aside, lies ? 1f : 0f, dt / 0.7f);
            if (aside > 0f)
            {
                Vector3 up = head.rotation * Vector3.up; float to = Vector3.Dot(Vector3.Cross(up, head.rotation * face), new Vector3(0f, 0f, -1f)) > 0f ? 1f : -1f;
                head.rotation = Quaternion.AngleAxis(to * HeadAside * aside * aside * (3f - 2f * aside), up) * head.rotation;
            }
        }

        static bool Lies(string clip, float t) { return clip == "Downed_Loop" || clip == "Knockdown" && t > 0.7f || clip == "Death" && t > 1.8f || clip == "GetUp" && t < 0.5f; }

        /// <summary>Puts each foot on the ground that is really under it and lays its sole along the slope. His body sinks a little, so the lower foot still gets there.</summary>
        void Slope(bool walks, float dt, float floorY)
        {
            float want = 0f; Vector3 ahead = model.forward * (0.16f * size);
            foreach (Leg l in legs)
            {
                float y = 0f, tilt = 0f;
                if (walks)
                {
                    Vector3 at = l.pointBone[1].TransformPoint(l.point[1]); y = (At(at, floorY) - floorY) / size;
                    float a = At(at + ahead, floorY), b = At(at - ahead, floorY); tilt = Mathf.Abs(a - b) > 0.32f * size ? 0f : Mathf.Atan2(a - b, 0.32f * size) * 180f / Mathf.PI;       // a step is not a slope
                }
                Vector3 here = l.pointBone[1].TransformPoint(l.point[1]); float quick = (here - l.last).magnitude / size / dt; l.last = here; float rate = quick > 60f ? 1000f : 1.5f + 0.7f * quick; l.ground = Mathf.MoveTowards(l.ground, y, rate * dt); l.tilt = Mathf.MoveTowards(l.tilt, tilt, 300f * dt); want = Mathf.Min(want, l.ground);
            }
            sink = Mathf.MoveTowards(sink, want, (0.8f + 0.5f * Mathf.Abs(lastPace)) * dt);
            if (sink > -1e-4f && legs[0].ground < 1e-4f && legs[1].ground < 1e-4f && Mathf.Abs(legs[0].tilt) + Mathf.Abs(legs[1].tilt) < 0.05f) return;
            var spot = new Vector3[2]; var down = new float[2];
            for (int j = 0; j < 2; j++) { Leg l = legs[j]; down[j] = 1f - Mathf.Clamp01((Low(l) - floor) / 0.14f); spot[j] = l.pointBone[1].TransformPoint(l.point[1]) + Vector3.up * (l.ground * size); }
            hips.position += Vector3.up * (sink * size);
            for (int pass = 0; pass < 3; pass++)
            {
                float up = 0f;
                for (int j = 0; j < 2; j++)
                {
                    Leg l = legs[j]; if (pass == 0) l.lower.rotation = Quaternion.AngleAxis(-l.tilt * down[j], model.right) * l.lower.rotation;
                    Move(l, spot[j] - l.pointBone[1].TransformPoint(l.point[1]), StepFold); up = Mathf.Max(up, spot[j].y - l.pointBone[1].TransformPoint(l.point[1]).y);
                }
                if (up < 0.002f * size) break;
                hips.position += Vector3.up * up;           // uphill a knee cannot fold any further: his body gives way upward
            }
        }
        float sink;

        float At(Vector3 point, float floorY)
        {
            float y = Ground != null ? Ground(point) : floorY;
            return float.IsNaN(y) || Mathf.Abs(y - floorY) > 0.45f * size ? floorY : y;             // over a ledge: he holds the foot level
        }

        void Evaluate(string clip, float time)
        {
            AnimationClip c = clips[clip]; float t = c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
            animator.Play(clip, 0, Mathf.Min(t / c.length, 0.99999f));
            animator.Update(0f);
        }

        /// <summary>Weights for the old pose (a) and its speed (b). Both end softly at zero. Returns true when done.</summary>
        static bool Fade(float time, float length, out float a, out float b)
        {
            float k = Mathf.Min(1f, time / length), c = (1f - k) * (1f - k) * (1f - k);
            a = c * (1f + 3f * k + 6f * k * k); b = c * k * (1f + 3f * k) * length; return k >= 1f;
        }

        /// <summary>The speed the old movement may keep: enough to flow on, never so much that it runs past the new pose.</summary>
        static Vector3 Calm(Vector3 x, Vector3 v, float T, float cap)
        {
            float n = x.magnitude; Vector3 d = n > 1e-7f ? x * (1f / n) : Vector3.zero; float p = Vector3.Dot(v, d); Vector3 o = v - d * p; float w = o.magnitude;
            p = Mathf.Clamp(p, -Mathf.Max(2.5f * n, cap) / T, cap / T);
            return d * p + o * Mathf.Min(1f, cap / T / Mathf.Max(w, 1e-9f));
        }

        static Quaternion Minus(Quaternion q) { return new Quaternion(-q.x, -q.y, -q.z, -q.w); }
        static Quaternion Short(Quaternion q) { return q.w < 0f ? Minus(q) : q; }
        static Vector3 Log(Quaternion q)
        {
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z), k = n > 1e-7f ? 2f * Mathf.Atan2(n, q.w) / n : 2f;
            return new Vector3(q.x * k, q.y * k, q.z * k);
        }
        static Quaternion Exp(Vector3 v)
        {
            float a = v.magnitude, k = a > 1e-7f ? Mathf.Sin(a * 0.5f) / a : 0.5f;
            return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(a * 0.5f));
        }

        Vector3 Ball(Leg l) { return model.InverseTransformPoint(l.pointBone[1].TransformPoint(l.point[1])); }

        /// <summary>Height of the lowest point of a foot above the model's origin.</summary>
        float Low(Leg l)
        {
            float y = float.MaxValue;
            for (int i = 0; i < l.point.Length; i++) y = Mathf.Min(y, l.pointBone[i].TransformPoint(l.point[i]).y);
            return (y - model.position.y) / size;
        }

        static float KneeSide(Leg l) { return Mathf.Sign(Vector3.Dot(Vector3.Cross(l.lower.position - l.upper.position, l.mid.position - l.upper.position), l.mid.right)); }

        /// <summary>Moves the lower leg and foot by bending hip and knee. Both keep their angle.</summary>
        void Move(Leg l, Vector3 by, float fold = MinFold)
        {
            Vector3 h = l.upper.position, k = l.mid.position, t = l.lower.position, t2 = t + by;
            float a = Vector3.Distance(k, h), b = Vector3.Distance(t, k), d = Vector3.Distance(t2, h), d2 = Mathf.Min(Mathf.Max(d, fold * size), (a + b) * 0.999f);
            t2 = h + (t2 - h) * (d2 / d);
            Vector3 axis = (t2 - h) / d2, n = Vector3.Cross(t - h, k - h), hinge = l.mid.right * l.kneeSide;
            if (Vector3.Dot(n, hinge) <= 1e-3f) n = hinge;
            Vector3 side = Vector3.Cross(n, axis).normalized;
            float x = (a * a - b * b + d2 * d2) / (2f * d2);
            Vector3 k2 = h + axis * x + side * Mathf.Sqrt(Mathf.Max(a * a - x * x, 0f));
            Quaternion lowerRot = l.lower.rotation, midRot = l.mid.rotation;
            l.upper.rotation = Quaternion.FromToRotation(k - h, k2 - h) * l.upper.rotation;
            l.mid.rotation = Quaternion.FromToRotation(t - k, t2 - k2) * midRot;
            l.lower.rotation = lowerRot;
        }

        static Leg MakeLeg(Transform root, string s)
        {
            var l = new Leg { upper = Find(root, "UpperLeg_" + s), mid = Find(root, "LowerLeg_" + s), lower = Find(root, "Foot_" + s), foot = Find(root, "Foot_" + s) }; Transform toe = Find(root, "Toe_" + s);
            l.pointBone = new[] { l.foot, toe, toe, l.foot };
            l.point = s == "L" ? PointsL : PointsR;
            return l;
        }
        // lowest points of heel, ball, toes and the inner edge, each in its own bone
        static readonly Vector3[] PointsL = { new Vector3(-0.0634f, 0.0705f, 0.2388f), new Vector3(-0.0250f, 0.0449f, 0.0727f), new Vector3(0.0696f, 0.3542f, 0.0667f), new Vector3(0.1012f, 0.1579f, 0.0714f) };
        static readonly Vector3[] PointsR = { new Vector3(0.0634f, 0.0705f, 0.2388f), new Vector3(0.0250f, 0.0449f, 0.0727f), new Vector3(-0.0696f, 0.3542f, 0.0667f), new Vector3(-0.1012f, 0.1579f, 0.0714f) };

        // ------------------------------------------------------------------ his eyes

        // brightness over time: second, brightness, second, brightness, ...
        static readonly Dictionary<string, float[]> Lights = new Dictionary<string, float[]>
        {
            { "Knockdown", new[] { 0f, 1f, 0.1f, 0.5f, 0.35f, 0.85f, 0.65f, 0.3f, 0.95f, 0.55f, 1.87f, 0.4f } },
            { "Downed_Loop", new[] { 0f, 0.4f, 1.7f, 0.65f, 2.4f, 0.5f, 3.5f, 0.35f, 4f, 0.4f } },
            { "GetUp", new[] { 0f, 0.4f, 0.2f, 0.15f, 0.35f, 0.7f, 0.5f, 0.45f, 0.8f, 1f, 3.1f, 1f } },
            { "Death", new[] { 0f, 1f, 0.6f, 0.85f, 1.2f, 0.7f, 1.9f, 0.4f, 2.6f, 0.5f, 3.0f, 0.35f, 3.35f, 0.55f, 3.6f, 0.3f, 4.0f, 0f, 4.2f, 0f } }
        };
        const string EyeMaterial = "M_Forge_Eye";
        sealed class Lamp { public Renderer on; public int slot; public Color full; }
        readonly List<Lamp> lamps = new List<Lamp>();
        float level = 1f;
        MaterialPropertyBlock block;
        bool dimmed;

        /// <summary>Head straight and eyes on at once, for a respawn.</summary>
        public void WakeUp() { aside = 0f; level = 1f; }

        void FindLights()
        {
            block = new MaterialPropertyBlock();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++)
                    if (m[i] != null && m[i].name.StartsWith(EyeMaterial) && m[i].HasProperty("_EmissionColor"))
                            lamps.Add(new Lamp { on = r, slot = i, full = m[i].GetColor("_EmissionColor") });
            }
        }

        /// <summary>False = leave the glow of his materials alone.</summary>
        public bool DimLights = true;
        public float EyeLevel { get { return level; } }

        void UpdateLights(float dt)
        {
            float[] curve; Lights.TryGetValue(Clip, out curve); float now = Loops(Clip) ? Mathf.Repeat(ClipTime, Length(Clip)) : ClipTime;
            level = Mathf.MoveTowards(level, curve == null ? 1f : Curve(curve, now), dt / 0.12f); bool all = level >= 1f;
            if (!DimLights || all && !dimmed) return;
            foreach (Lamp l in lamps)
            {
                block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * level);
                l.on.SetPropertyBlock(all ? null : block, l.slot);
            }
            dimmed = !all;
        }

        static float Curve(float[] c, float t)
        {
            for (int i = 2; i < c.Length; i += 2)
                if (t < c[i]) { float k = Mathf.Clamp01((t - c[i - 2]) / (c[i] - c[i - 2])); return c[i - 1] + (c[i + 1] - c[i - 1]) * k * k * (3f - 2f * k); }
            return c[c.Length - 1];
        }

        static void Collect(Transform t, List<Transform> into) { into.Add(t); for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), into); }
        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { Transform r = Find(t.GetChild(i), name); if (r != null) return r; }
            return null;
        }
    }
}
