using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays Spark's clips and lets one flow into the next. It does not move Spark and it never decides damage: your code does.
///
/// Call this once per frame, in Update, after you have worked out the velocity:
///     spark.SetMotion(direction, velocity, grounded);
/// on the frame a dash starts, on the ground or in the air:
///     spark.Dash();        or, when he dashes against the way he runs:  spark.DashBack(facing);
/// and when an attack or ability starts or is cut short:
///     spark.PlayAttack(clipName, duration);      spark.StopAttack();
///     spark.PlayMove("ChargedFists");            // the same, at the clip's own length
///     spark.HitPause(seconds);                   // only if your hit pause does not set Time.timeScale to 0
///     spark.StartPowerSurge();                   // button down, on the ground or in the air
///     int phase = spark.ReleasePowerSurge();     // button up: 1, 2 or 3. SurgeFired tells you when the bolt leaves the cutter
///     spark.Hit(heavy, fromBehind);  spark.HitFrom(attackerPosition, heavy);  spark.KnockDown();  spark.GetUp();  spark.Die();  spark.Respawn();
///     spark.ThrowSpike();  spark.CatchSpike();  spark.StartCut();  spark.ReleaseCut();  spark.GrabWall();  spark.WallJump();
///
/// One attack button: Attack_1 to Attack_4, Launcher, Air_1 to Air_4. He picks the version that fits by himself: out of the run, out of a turn, after another hit.
/// Changing direction: at full speed he hops backwards, lands, and comes round into the run. Slowly he just turns. Both follow from what you pass to SetMotion.
///
/// The clips are made for the timings in the timing table. PlayAttack still fits a clip to the duration you pass,
/// so an old, shorter duration would speed it up.
///
/// direction: what the player is pressing, -1 left, 0 nothing, 1 right.
/// Spark turns by himself, so do not rotate or flip this object in your own code.
/// Expects a side-on camera that looks along +Z, with right on screen = +X.
/// Needs an Animator whose controller has one state per clip, named like the clip (Tools > Spark > 1. Build clip controller).
/// </summary>
[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public class SparkAnimator : MonoBehaviour
{
    public enum State
    {
        Idle, LookAround, CheckArms,
        RunStart, Run, RunStop, Turn,
        Takeoff, Airborne, Land,
        Dash, DashEnd,
        Hop, HopEnd,
        DashBack, DashBackEnd, DashAir,
        Attack
    }

    [Tooltip("Upward speed at the start of your jump, in m/s. Used to choose between the rise, apex and fall poses.")]
    [SerializeField] float jumpSpeed = 12.6f;
    [Tooltip("How long your dash lasts, in seconds, on the ground and in the air. The dash pose holds for this long.")]
    [SerializeField] float dashTime = 0.20f;
    [Tooltip("Seconds of standing still before Spark looks around or checks his arms.")]
    [SerializeField] float idleWaitMin = 4f;
    [SerializeField] float idleWaitMax = 8f;
    [Tooltip("Degrees Spark turns towards the camera while standing still (0 = stays side-on).")]
    [SerializeField, Range(0f, 90f)] float idleTurnAngle = 45f;
    [Tooltip("Seconds of standing still before he starts turning towards the camera.")]
    [SerializeField, Min(0f)] float idleTurnDelay = 0.25f;
    [Tooltip("Seconds the turn towards the camera takes. Turning back to run is quicker.")]
    [SerializeField, Min(0.01f)] float idleTurnTime = 0.35f;
    [Tooltip("His eye, core and nozzle dim while he is down and go out when he dies. Switch this off if your own script sets their glow.")]
    [SerializeField] bool dimLights = true;
    [Tooltip("Falls of more than this many metres end in the hero landing, on one knee. Measured from the highest point.")]
    [SerializeField, Min(0f)] float heroFallHeight = 6f;
    [Tooltip("Highest phase Power Surge can reach, 1 to 3. For upgrades or a nearly empty battery.")]
    [SerializeField, Range(1, 3)] int maxSurgePhase = 3;
    [Tooltip("What the sword tip can lie on. Set this to your floor layers. Triggers, characters and anything with a Rigidbody are ignored.")]
    [SerializeField] LayerMask groundLayers = ~0;

    // Facts about the clips. Change these only if the clips change.
    const float Frame = 1f / 60f;
    const float RunClipSpeed = 4.9f;                            // ground speed at which the feet do not slide
    const float SpikeLeavesHand = 0.38f, SpikeInHand = 0.25f;   // seconds into SpikeThrow and SpikeCatch, on the ground and in the air
    const float WaveLeaves = 0.317f;                             // seconds into CutThrough_Slash
    const float SurgeTap = 0.28f, SurgePhase2 = 0.60f, SurgePhase3 = 1.40f;       // seconds held: a tap fires from here on, and where the phases begin
    static readonly float[] SurgeShot = { 0f, 0.07f, 0.08f, 0.10f };               // seconds into each Fire clip
    const float HeroLow = 0.35f, HeroKneels = 0.62f;             // hero landing: he can act from here on, and until here he is low enough to push off into the run
    const float LauncherInAir = 0.525f;                          // from here on Launcher lands again: wrong if the hit carries him up
    const float HopTime = 0.20f, HopSpeed = 3f, TurnedBy = 0.17f; // the hop; slower than this he turns without a slide; and from here on he has come round and may slide again
    const float SlideShort = 0.12f;                              // the slide shows at least this long, even if your code has already turned him round
    const float LightHitOver = 0.20f, HeavyHitOver = 0.50f, UpAgain = 2.00f;      // from here on a new press ends the hit, or GetUp
    const float FallHangs = 0.50f;                               // hit in the air: Knockdown waits here until he reaches the floor
    const float StillFalling = 1.00f, DeathLying = 2.20f;        // seconds into Knockdown, and where Death goes on from the lying pose
    const float FaceRight = 90f, FaceLeft = 270f, FaceCamera = 180f;

    Animator animator;
    PoseBlender pose;
    Renderer arc, spike;
    bool carriedUp;             // rising after a launcher hit: he keeps facing his target
    string next;                // what follows this move by itself
    float nextTime;             // and from which second of it
    bool hurt, hurtInAir;       // a hit is playing, or he is getting up
    float emptyHand;
    float clock;                // seconds since the current state started
    float airTime, idleWait, standingTime;
    float idleTurn;             // 0 = side-on, 1 = turned towards the camera by idleTurnAngle
    float attackLength;
    int lastPress;
    bool surging, surgeLet;     // Power Surge is held; the button is up but the shot is still coming
    int surgeShot;              // phase of the shot that has not left the cutter yet
    float surgeHeld, highest = float.NaN, fell;     // seconds held; highest point since he left the floor, and how far he fell from it
    bool wavePending;
    bool dashBack; int dashBackFacing;   // the dash that was asked for goes backwards, and the way he faces in it
    int hopPress;               // the last direction pressed during the slide: that is where he goes after it
    float pace;                 // his speed one frame ago, + is right
    float paused;               // seconds of HitPause that are left
    bool dashRequested, lookedLast, attacking, mayTurn, onGround = true, failed;

    /// <summary>World height of the ground at a point (NaN = none). Leave it empty to use a raycast on Ground Layers.</summary>
    public Func<Vector3, float> GroundHeight;
    /// <summary>True while the tip of the sword scrapes or rests on the floor, and where it is. For the scrape sparks: use them while he also moves.</summary>
    public bool TipOnFloor => pose != null && pose.TipOnFloor;
    public Vector3 TipPosition => pose != null ? pose.Tip : transform.position;
    static readonly RaycastHit[] floorHits = new RaycastHit[8];

    float FloorAt(Vector3 point)
    {
        if (GroundHeight != null) return GroundHeight(point);
        float best = float.NaN; Vector3 me = transform.position; Vector3 from = new Vector3(point.x, me.y + 1.3f, me.z);
        int n = Physics.RaycastNonAlloc(from, Vector3.down, floorHits, 2.6f, groundLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = floorHits[i].collider;
            if (c.attachedRigidbody != null || c is CharacterController || c.transform.root == transform.root || floorHits[i].normal.y < 0.5f) continue;
            if (float.IsNaN(best) || floorHits[i].point.y > best) best = floorHits[i].point.y;
        }
        return best;
    }

    public State Current { get; private set; }
    /// <summary>The clip on screen right now.</summary>
    public string Clip => pose != null ? pose.Clip : null;
    /// <summary>False while the spike is away. The mesh is hidden and his left hand relaxes.</summary>
    public bool HasSpike { get; private set; } = true;
    /// <summary>The frame the spike leaves his hand (spawn the flying one here), and the frame it is back in it.</summary>
    public event Action SpikeThrown, SpikeCaught;
    /// <summary>The frame the Power Surge bolt leaves the cutter, with its phase (1 to 3). Spawn it at CutterPosition, flying in the direction he faces.</summary>
    public event Action<int> SurgeFired;
    /// <summary>The frame the slash wave of Cut Through leaves the sword. Spawn it at WavePosition, flying in the direction he faces.</summary>
    public event Action WaveReleased;
    /// <summary>Point of the cutter, and where the slash wave starts, in the world.</summary>
    public Vector3 CutterPosition => pose != null ? pose.CutterTip : transform.position;
    public Vector3 WavePosition => transform.position + new Vector3(Facing * 2.1f, 1.6f, 0f) * transform.lossyScale.y;
    /// <summary>Power Surge while it is held: the phase he is in now, 1 to 3. 0 = he is not charging.</summary>
    public int SurgePhase => surging ? Phase() : 0;
    /// <summary>True for the first 0.35 s of the hero landing. Keep him in place until it is false.</summary>
    public bool IsLandingHard => pose != null && Current == State.Land && pose.Clip == "Land_Hero" && clock < HeroLow;
    /// <summary>Same as the setting in the Inspector.</summary>
    public float HeroFallHeight { get => heroFallHeight; set => heroFallHeight = value; }
    public int MaxSurgePhase { get => maxSurgePhase; set => maxSurgePhase = Mathf.Clamp(value, 1, 3); }
    /// <summary>Seconds after the start of this attack at which the next one may start, for these times. Hit 4 on the ground: a new combo. The last air hit: when the clip is over.</summary>
    public static float NextAttackAt(string clipName, float startup, float active, float recovery) { return startup + active + (PoseBlender.NextAfter(clipName, out float next) ? next : recovery); }
    /// <summary>1 when Spark faces right, -1 when he faces left.</summary>
    public int Facing { get; private set; } = 1;
    public bool IsAttacking => attacking && !hurt && !IsDown;
    /// <summary>On the floor: from KnockDown or Die until GetUp or Respawn.</summary>
    public bool IsDown { get; private set; }
    public bool IsDead { get; private set; }

    void Awake()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Arc_Mesh") arc = r;
            else if (r.name == "Spike_Mesh") spike = r;
        }
        SetPower(false);
        NewIdleWait();
        Ready();
    }

    /// <summary>Sets the clips up on first use. False if the Animator has no controller with Spark's clips.</summary>
    bool Ready()
    {
        if (pose != null) return true;
        if (failed) return false;
        animator = GetComponent<Animator>();
        if (animator.runtimeAnimatorController == null)
        {
            failed = true;
            Debug.LogWarning("SparkAnimator: the Animator on " + name + " has no controller. Run Tools > Spark > 1. Build clip controller and assign Spark_Clips.", this);
            return false;
        }
        var made = new PoseBlender(animator);
        if (!made.Has("Idle") || !made.Has("Run_Start") || !made.Has("Idle_Scan"))
        {
            failed = true; animator.enabled = true;
            Debug.LogWarning("SparkAnimator: the controller on " + name + " does not hold the new clips. Run Tools > Spark > 1. Build clip controller and assign Spark_Clips.", this);
            return false;
        }
        pose = made; pose.Ground = FloorAt;
        transform.localRotation = SideOn();
        pose.Play("Idle", 0f, 0.01f, false);
        return true;
    }

    /// <summary>Shows or hides the electric arc on the cutter, if the model has one.</summary>
    public void SetPower(bool on)
    {
        if (arc != null) arc.enabled = on;
    }

    /// <summary>Call on the frame a dash starts, on the ground or in the air: in the air he plays Dash_Air. It ends any attack at once, at any moment of it.</summary>
    public void Dash()
    {
        dashRequested = true; dashBack = false;
    }
    /// <summary>Call on the frame a ground dash starts that goes AGAINST the way he runs. He keeps facing that way, pushes off once, and leaps back behind his sword. Your code moves him back at 20 m/s for 0.20 s.
    /// facing = the way he faces during it (1 or -1): the way he was running. It also works at any moment of the slide he changes direction with. After it he stands up, runs on, or turns round into the run by himself, from what you pass to SetMotion.</summary>
    public void DashBack(int facing = 0)
    {
        dashRequested = dashBack = true; dashBackFacing = facing < 0 ? -1 : facing > 0 ? 1 : Facing;
    }
    /// <summary>True during the backward dash itself, not while he lands.</summary>
    public bool IsDashingBack => Current == State.DashBack;
    /// <summary>True from the press until he has come round: in the slide he still faces the way he was running, and Facing says so.</summary>
    public bool IsChangingDirection => Current == State.Hop || pose != null && pose.ClipTime < TurnedBy && (Current == State.HopEnd && (pose.Clip.StartsWith("Turn_Hop_ToRun") || pose.Clip.StartsWith("Turn_Slide_ToRun")) || Current == State.DashBackEnd && pose.Clip.StartsWith("Dash_Back_Turn") || Current == State.Turn);

    /// <summary>Freezes the pose for this long and then goes on from the same point. Only needed if your hit pause does NOT set Time.timeScale to 0: that freezes him by itself.</summary>
    public void HitPause(float seconds) { paused = Mathf.Max(paused, seconds); }

    /// <summary>Turns Spark at once, for example when he spawns or changes room. Ignored while he slides to a stop: there he turns by himself at the end of it.</summary>
    public void SnapFacing(int direction)
    {
        if (Current == State.Hop && direction != 0) { hopPress = direction < 0 ? -1 : 1; return; }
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
        if (string.IsNullOrEmpty(clipName) || !Ready()) return false;
        if (clipName == "PowerSurge" && !pose.Has(clipName)) { if (!StartPowerSurge(facing)) return false; ReleasePowerSurge(); return true; }       // the old one-clip call: a tap
        if (!pose.Has(clipName)) return false;
        surging = false; surgeShot = 0; wavePending = clipName == "CutThrough_Slash";
        bool loop = duration <= 0f;
        attacking = true;
        attackLength = loop ? float.PositiveInfinity : duration;
        // Without a facing: the same rule as PlayerController.FaceTowards. Between attacks he turns to where the stick points.
        int faced = Facing;
        if (facing != 0) Facing = facing < 0 ? -1 : 1;
        else if (lastPress != 0) Facing = lastPress;
        mayTurn = facing == 0;
        next = null; carriedUp = false; hurt = IsDown = IsDead = false;
        clipName = pose.Variant(clipName, Facing != faced);           // out of the run, out of a turn, after another hit: the version that starts from there
        Go(State.Attack, clipName);
        pose.Speed = loop ? 1f : pose.Length(clipName) / duration;
        return true;
    }
    static bool Launches(string clip) => clip.StartsWith("Launcher") && clip != "Launcher_Rise";

    /// <summary>Plays any move at the speed it was made for: attacks, AirDash, PowerSurge, ChargedFists and so on. Loops run until the next call.</summary>
    public bool PlayMove(string clipName, int facing = 0)
    {
        if (clipName == "PowerSurge") return PlayAttack(clipName, 1f, facing);
        return !string.IsNullOrEmpty(clipName) && Ready() && pose.Has(clipName) && PlayAttack(clipName, pose.Loops(clipName) ? 0f : pose.Length(clipName), facing);
    }

    /// <summary>Throws the sword, on the ground or in the air. SpikeThrown fires when it leaves his hand; the mesh is hidden from then on.</summary>
    public bool ThrowSpike(int facing = 0) { return HasSpike && !Playing("SpikeThrow") && PlayMove(onGround ? "SpikeThrow" : "SpikeThrow_Air", facing); }

    /// <summary>Call this 0.25 s before the sword is back, on the ground or in the air. SpikeCaught fires when he has it.</summary>
    public bool CatchSpike(int facing = 0) { return !HasSpike && !Playing("SpikeCatch") && PlayMove(onGround ? "SpikeCatch" : "SpikeCatch_Air", facing); }
    bool Playing(string clip) { return attacking && Clip != null && Clip.StartsWith(clip); }

    // ------------------------------------------------------------------ Power Surge

    /// <summary>Button down, on the ground or in the air. He charges, and goes on to phase 2 after 0.6 s and phase 3 after 1.4 s. He holds it until ReleasePowerSurge.</summary>
    public bool StartPowerSurge(int facing = 0)
    {
        if (IsDown || hurt || !PlayAttack(onGround ? "PowerSurge_Charge" : "PowerSurge_Air_Charge", 0f, facing)) return false;
        surging = true; surgeLet = false; surgeHeld = 0f; return true;
    }

    /// <summary>Button up: he fires, at once or, after a quick tap, 0.35 s after the button went down. Returns the phase, 1 to 3 (0 = he was not charging).</summary>
    public int ReleasePowerSurge()
    {
        if (!surging) return 0;
        if (!surgeLet) { surgeLet = true; surgeShot = Phase(); }
        return surgeShot;
    }

    int Phase() { return Mathf.Min(maxSurgePhase, surgeLet && surgeShot > 0 ? surgeShot : surgeHeld >= SurgePhase3 ? 3 : surgeHeld >= SurgePhase2 ? 2 : 1); }

    /// <summary>The clip that fits how long he has held it, and the moment of it. He starts to sink into the next phase a little before it counts.</summary>
    string SurgeClip(out float time)
    {
        float h = surgeHeld;
        if (!onGround) { time = h < 0.35f ? h : h - 0.35f; return h < 0.35f ? "PowerSurge_Air_Charge" : "PowerSurge_Air_Hold"; }
        if (h < 0.35f) { time = h; return "PowerSurge_Charge"; }
        if (h < 0.45f || maxSurgePhase < 2) { time = h - 0.35f; return "PowerSurge_Hold1"; }
        if (h < 0.75f) { time = h - 0.45f; return "PowerSurge_To2"; }
        if (h < 1.05f || maxSurgePhase < 3) { time = h - 0.75f; return "PowerSurge_Hold2"; }
        if (h < 1.50f) { time = h - 1.05f; return "PowerSurge_To3"; }
        time = h - 1.50f; return "PowerSurge_Hold3";
    }

    void Surge()
    {
        if (surgeLet && surgeHeld >= SurgeTap)
        {
            int phase = surgeShot; PlayMove((onGround ? "PowerSurge_Fire" : "PowerSurge_Air_Fire") + phase, Facing); surgeShot = phase; return;
        }
        string clip = SurgeClip(out float time);
        if (clip != pose.Clip) Go(State.Attack, clip, time);
        pose.Speed = !onGround && maxSurgePhase < 3 && surgeHeld > (maxSurgePhase == 1 ? 0.6f : 1.2f) ? 0f : 1f;       // not allowed any further: he stays coiled as far as he is
    }

    /// <summary>Puts the spike in his hand or takes it away at once, without a clip (respawn, or a throw that was cancelled).</summary>
    public void SetSpike(bool inHand)
    {
        if (HasSpike == inHand) return;
        HasSpike = inHand;
        if (spike != null) spike.enabled = inHand;
        (inHand ? SpikeCaught : SpikeThrown)?.Invoke();
    }

    /// <summary>Cut Through: he lowers the sword behind him, feeds it from the cutter and holds it until ReleaseCut. He needs the sword for it.</summary>
    public bool StartCut(int facing = 0) { return HasSpike && Then(PlayMove("CutThrough_Charge", facing), "CutThrough_Hold"); }
    public bool ReleaseCut() { return PlayMove("CutThrough_Slash", Facing); }

    /// <summary>Wall Cling: pass the player's Facing, which points away from the wall. He grabs, then hangs until WallJump or StopAttack.</summary>
    public bool GrabWall(int facing = 0) { return Then(PlayMove("WallCling_Grab", facing), "WallCling_Loop"); }
    /// <summary>He coils for 0.20 s and pushes off. Start moving him away from the wall after that.</summary>
    public bool WallJump(int facing = 0) { return PlayMove("WallJump", facing); }

    bool Then(bool started, string clip, float from = 0f) { if (started) { next = clip; nextTime = from; } return started; }

    void Follow(string clip, float from)
    {
        next = null; attacking = true; mayTurn = false; attackLength = float.PositiveInfinity;
        Go(State.Attack, clip, from); pose.Speed = 1f;
    }

    // ------------------------------------------------------------------ damage

    /// <summary>He is hit: one jolt, or thrown a step when heavy. fromBehind = the blow came from the side his back is on: then it throws him forward.
    /// It never moves him, your knockback does. Ignored while he is down. StopAttack does not end it.</summary>
    public bool Hit(bool heavy = false, bool fromBehind = false)
    {
        if (IsDown || !PlayMove((heavy ? "Hit_Heavy" : "Hit_Light") + (fromBehind ? "_Back" : ""), Facing)) return false;
        hurt = true; hurtInAir = !onGround; dashRequested = dashBack = false; return true;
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

    /// <summary>His partner revives him, or your own respawn does it on the spot. The clip lasts 2.7 s; he stands from 2.0 s on, so you can give the controls back then.</summary>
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

    /// <summary>Back on his feet at once, lights on, without a clip.</summary>
    public void Respawn()
    {
        if (!Ready()) return;
        attacking = hurt = IsDown = IsDead = surging = wavePending = dashRequested = dashBack = false; surgeShot = 0; paused = 0f; next = null; attackLength = 0f; pose.Speed = 1f; highest = transform.position.y; fell = 0f;
        NewIdleWait(); Go(State.Idle, "Idle", 0f, 0.01f); SetSpike(true); pose.WakeUp();
    }

    /// <summary>How bright a lamp is right now, 0 to 1 (0 eye, 1 core, 2 nozzle). Use it for a real light, if you add one.</summary>
    public float LightLevel(int lamp) { return pose != null ? pose.LightLevel(lamp) : 1f; }

    /// <summary>The attack was cut short (dodge, hit, landing): the next SetMotion picks the right movement clip.</summary>
    public void StopAttack()
    {
        if (!attacking || hurt || IsDown)       // being hit is not an attack: it ends by itself, or with GetUp and Respawn
            return;
        attacking = surging = wavePending = false;
        attackLength = 0f; surgeShot = 0;
        next = null;
        pose.Speed = 1f;
        NewIdleWait();
    }

    public void SetMotion(float direction, Vector2 velocity, bool grounded)
    {
        if (!Ready()) return;
        bool leftFloor = onGround && !grounded, leftAir = !onGround && grounded;
        airTime = grounded ? 0f : airTime + Time.deltaTime;
        onGround = grounded;
        float height = transform.position.y / Mathf.Max(0.01f, transform.lossyScale.y);
        if (leftAir) fell = highest - height;
        if (grounded || leftFloor || pose.Clip.StartsWith("Wall") || float.IsNaN(highest)) highest = height; else highest = Mathf.Max(highest, height);

        int press = direction > 0.1f ? 1 : direction < -0.1f ? -1 : 0;
        lastPress = press;
        float speed = Mathf.Abs(velocity.x);

        float before = pace; pace = velocity.x;
        if (IsDown) dashRequested = dashBack = false;
        if (hurt)
        {
            // Once the jolt is over he may run, jump or dash out of it. The rest of the clip only plays if he does nothing.
            bool rises = pose.Clip == "GetUp", over = clock >= (rises ? UpAgain : pose.Clip.StartsWith("Hit_Heavy") ? HeavyHitOver : LightHitOver);
            bool acts = press != 0 && velocity.x * press > 1f || leftFloor && velocity.y > 0.5f || hurtInAir && !grounded;
            if (dashRequested && (over || !rises) || over && acts || clock >= attackLength - 1e-4f) { hurt = attacking = false; hurtInAir = false; NewIdleWait(); }
        }
        // A dash ends any attack, and so does a jump. Your code decides when it allows them; the poses can take it at any moment.
        if (attacking && !hurt && !IsDown && (dashRequested || leftFloor && velocity.y > 0.5f && (pose.Clip.StartsWith("Attack_") || pose.Clip.StartsWith("CutThrough") || pose.Clip == "ChargedFists"))) { attacking = surging = wavePending = false; surgeShot = 0; next = null; NewIdleWait(); }
        if (IsDown && pose.Clip == "Knockdown") pose.Speed = !grounded && pose.ClipTime >= FallHangs ? 0f : 1f;
        if (attacking && surging && !hurt && !IsDown) Surge();
        else if (attacking && leftAir && pose.Clip.Contains("_Air"))
        {
            // He lands in the middle of a throw, a catch or a shot. If the moment itself is still to come, the clip for the ground takes over at the same second. If not, he just lands.
            string clip = pose.Clip.Replace("_Air", ""); float time = pose.ClipTime;
            if (time < (clip == "SpikeThrow" ? SpikeLeavesHand : clip == "SpikeCatch" ? SpikeInHand : surgeShot > 0 ? SurgeShot[surgeShot] : 0f)) { Go(State.Attack, clip, time, 0.16f); clock = time; attackLength = pose.Length(clip); }
            else { attacking = false; next = null; Current = State.Airborne; }
        }
        else if (attacking && pose.Clip != null)
        {
            // Touching down ends an air attack, and a hit that carries him up ends the launcher clip before it lands.
            if (grounded && leftAir && pose.Clip.StartsWith("Air_")) { attacking = false; next = null; Current = State.Airborne; }
            // carried up by the launcher: he sinks into the pose the first air hit starts from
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
                return;
            }
            attacking = false;
            NewIdleWait();
        }
        pose.Speed = 1f;

        string now = pose.Clip;
        bool ends = pose.Done, cut = Current == State.Attack;      // coming out of an attack
        bool leaps = leftFloor && velocity.y > 0.5f;                 // a jump ends the hop and either dash at once
        bool dashing = (Current == State.Dash || Current == State.DashBack || Current == State.DashAir) && clock < dashTime - 1e-4f && !leaps;
        bool inAir = dashRequested && !grounded && !dashing && pose.Has("Dash_Air"), dashes = dashRequested && grounded && !dashing, backwards = dashes && dashBack; dashRequested = dashBack = false;
        if (grounded) carriedUp = false;
        // air hits 1 to 3: as long as your code holds him up he hangs there and waits for the next press
        bool hangs = cut && !grounded && !inAir && Mathf.Abs(velocity.y) < 1f && pose.Has(now + "_Hang");
        if (hangs) carriedUp = true;
        bool low = grounded && IsLandingHard;                       // the first moment of the hero landing belongs to the landing

        if (Current == State.Hop)
        {
            if (press != 0) hopPress = press;
            // He slides behind his sword for as long as your code still carries him the old way. Pressing the old direction again lets him run on at once.
            bool slides = now.StartsWith("Turn_Slide"), flies = slides ? press != Facing && (clock < SlideShort - 1e-4f || velocity.x * Facing > 0.05f) : clock < HopTime - 1e-4f;
            if (flies && grounded && !dashes) return;               // he finishes the slide he is in
            if (!backwards)
            {
                string mirror = now.EndsWith("_Mirror") ? "_Mirror" : ""; bool round = hopPress != Facing;
                if (round) Facing = -Facing;
                if (!dashes && grounded)
                {
                    string way = slides ? "Turn_Slide" : "Turn_Hop";
                    if (press != 0) Go(State.HopEnd, way + (round ? "_ToRun" : "_Continue") + mirror);
                    else if (slides) { NewIdleWait(); if (round) Go(State.HopEnd, "Turn_Slide_End" + mirror); else Go(State.RunStop, "Run_Stop" + mirror); }
                    else Go(State.HopEnd, (round ? "Turn_Hop_End" : "Dash_Back_End") + mirror);
                    return;
                }
                if (!dashes && !inAir && !leaps) { Go(State.Airborne, "Jump_Apex", 0f, 0.28f); return; }        // he slid off a ledge
            }
        }
        // landed to stand still, and the first direction is pressed before he came round: he runs on instead
        if (Current == State.HopEnd && now.StartsWith("Turn_Hop_End") && pose.ClipTime < 0.1f && press != 0 && press != Facing && grounded && !dashes) { Facing = press; Go(State.HopEnd, now.EndsWith("_Mirror") ? "Turn_Hop_Continue_Mirror" : "Turn_Hop_Continue", pose.ClipTime); return; }
        if (Current == State.HopEnd && now.StartsWith("Turn_Slide_End") && pose.ClipTime < 0.1f && press != 0 && press != Facing && grounded && !dashes) { Facing = press; Go(State.HopEnd, now.EndsWith("_Mirror") ? "Turn_Slide_Continue_Mirror" : "Turn_Slide_Continue", pose.ClipTime); return; }
        bool comesRound = Current != State.Hop && IsChangingDirection && !dashes && !inAir;     // landed, and not round yet: that comes first
        bool turns = press != 0 && press != Facing && !dashing && (!carriedUp || inAir) && !low && !backwards && !comesRound;
        bool fast = (Mathf.Abs(before) > HopSpeed ? before : velocity.x) * Facing > HopSpeed;
        if (turns && grounded && !dashes && !InAir && Current != State.DashBack && !cut && fast)
        {
            hopPress = press; Go(State.Hop, pose.Variant(pose.Has("Turn_Slide") ? "Turn_Slide" : "Turn_Hop")); return;
        }
        if (turns) Facing = press;

        if (backwards) { Facing = dashBackFacing; bool air = now.StartsWith("Turn_Hop"); Go(State.DashBack, pose.Variant("Dash_Back"), air ? 1.5f * Frame : 0f); }
        else if (dashes) Go(State.Dash, pose.Variant("Dash"));
        else if (inAir) { carriedUp = false; Go(State.DashAir, "Dash_Air"); }
        else if (dashing) { }
        else if (hangs) Go(State.Airborne, now + "_Hang");
        else if (Current == State.DashAir && !grounded && velocity.y < 0.5f) Go(State.Airborne, "Dash_Air_End", 0f, turns ? 0.24f : 0.07f);
        else if (!grounded) Air(now, ends, turns, leftFloor, velocity.y);
        else if (low) { }
        else if (InAir) { if (velocity.y <= 0.1f) { bool hero = fell > heroFallHeight && pose.Has("Land_Hero"); fell = 0f; if (hero) Go(State.Land, "Land_Hero"); else if (press != 0 && speed > 2f) Go(State.Land, "Land_ToRun"); else Go(State.Land, "Land"); } }
        else if (Current == State.DashBack) { string mirror = now.EndsWith("_Mirror") ? "_Mirror" : ""; Go(State.DashBackEnd, (turns ? "Dash_Back_Turn" : press != 0 ? "Dash_Back_ToRun" : "Dash_Back_End") + mirror); }
        else if (turns) Go(State.Turn, "Turn_Quick");
        else if (Current == State.Dash) Go(State.DashEnd, (press != 0 ? "Dash_ToRun" : "Dash_End") + (now.EndsWith("_Mirror") ? "_Mirror" : ""));
        else if (press != 0) Running(now, ends, cut, speed);
        else Standing(now, ends, cut);
    }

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
            if (velocityY > 0.5f && (leftFloor || Current != State.Attack)) Go(State.Takeoff, pose.Variant("Jump_Takeoff"));
            else if (Current == State.Attack || Current == State.Dash || Current == State.DashBack || airTime > 0.06f) Go(State.Airborne, clip);       // out of an air attack, or ran off a ledge
        }
        else if (turns) Go(State.Airborne, clip, 0f, 0.18f);
        else if (Current == State.Takeoff && !ends && velocityY > fast) { }
        else if (now != clip) Go(State.Airborne, clip);
    }

    /// <summary>Every way into the run ends on a known frame of it, so the legs never lose the beat.</summary>
    void Running(string now, bool ends, bool cut, float speed)
    {
        if (cut) Go(State.RunStart, "Run_Start");
        else if ((now.StartsWith("Run_Stop") || now.StartsWith("Dash_End")) && pose.ClipTime < 0.22f) Go(State.Run, "Run", pose.StepInto("Run"));       // he had only just begun to stop: on he runs, on the leg that fits
        else if (now == "Land_Hero" && clock < HeroKneels) Go(State.Land, "Land_Hero_ToRun");
        else if (now == "Land_Hero_ToRun") { if (ends) Go(State.Run, "Run", 28f * Frame); }
        else if (pose.RunFrame() >= 0f && now != "Run") { if (ends) Go(State.Run, "Run", pose.RunFrame() * Frame); }
        else if (now != "Run") Go(State.RunStart, "Run_Start");
        // Run and the older clips into it are made for 4.9 m/s, the slide and the backward dash for his full speed
        if (pose.Clip == "Run") pose.Speed = Mathf.Clamp(speed / RunClipSpeed, 0.5f, 1.65f);
        else if (!pose.FullSpeed) pose.Speed = Mathf.Clamp(speed / RunClipSpeed, 1f, 1.65f);
    }

    void Standing(string now, bool ends, bool cut)
    {
        float f = pose.RunFrame();
        if (f >= 0f && pose.ClipTime < 0.09f && (now == "Turn_Quick" || now.StartsWith("Turn_Hop_ToRun") || now.StartsWith("Turn_Slide_ToRun") || now.StartsWith("Dash_Back_Turn")))
        {
            string way = now.StartsWith("Turn_Slide") ? "Turn_Slide_End" : "Turn_Hop_End";
            NewIdleWait(); Go(State.HopEnd, now.EndsWith("_Mirror") ? way + "_Mirror" : way, pose.ClipTime, 0.16f);        // let go halfway round: he finishes the turn and stands
        }
        else if (f >= 0f)
        {
            // There are two stops, one for each foot. Pick the one that fits the leg he has in front.
            NewIdleWait();
            Go(State.RunStop, f > 31f || f < 5f ? "Run_Stop" : "Run_Stop_Mirror");
        }
        else if (cut || (now != "Idle" && ends)) { NewIdleWait(); Go(State.Idle, "Idle"); }
        else if (Current == State.Idle && clock > idleWait)
        {
            lookedLast = !lookedLast;
            if (lookedLast || !HasSpike) Go(State.LookAround, "Idle_Scan"); else Go(State.CheckArms, "Idle_SelfCheck");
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
    /// <summary>Standing still, Spark turns part of the way towards the camera. Moving, he is side-on.</summary>
    Quaternion Turned() => Quaternion.Euler(0f, Yaw + (FaceCamera - Yaw) * (idleTurnAngle / 90f) * idleTurn * idleTurn * (3f - 2f * idleTurn), 0f);
    Quaternion WorldSideOn() => transform.parent != null ? transform.parent.rotation * SideOn() : SideOn();
    Quaternion WorldTurned() => transform.parent != null ? transform.parent.rotation * Turned() : Turned();

    // Runs after all movement of this frame.
    void LateUpdate()
    {
        if (!Ready()) return;
        float dt = Time.deltaTime;
        if (paused > 0f) { paused -= Time.unscaledDeltaTime; dt = 0f; }
        clock += dt; if (surging) surgeHeld += dt;
        if (IsStanding)
        {
            standingTime += dt;
            if (standingTime >= idleTurnDelay) idleTurn = Mathf.MoveTowards(idleTurn, 1f, dt / idleTurnTime);
        }
        if (attacking && HasSpike && pose.Clip.StartsWith("SpikeThrow") && pose.ClipTime >= SpikeLeavesHand) SetSpike(false);
        if (attacking && !HasSpike && pose.Clip.StartsWith("SpikeCatch") && pose.ClipTime >= SpikeInHand) SetSpike(true);
        emptyHand = Mathf.MoveTowards(emptyHand, HasSpike ? 0f : 1f, dt / 0.15f); pose.EmptyHand = emptyHand;
        transform.localRotation = Turned();
        pose.DimLights = dimLights;
        // The height of this object is the floor while he stands on something. In the air there is no floor.
        pose.Tick(dt, onGround ? transform.position.y : transform.position.y - 100f);
        // after the pose, so CutterPosition is where the cutter is on this very frame
        if (attacking && surgeShot > 0 && !surging && pose.ClipTime >= SurgeShot[surgeShot]) { int phase = surgeShot; surgeShot = 0; SurgeFired?.Invoke(phase); }
        if (attacking && wavePending && pose.Clip == "CutThrough_Slash" && pose.ClipTime >= WaveLeaves) { wavePending = false; WaveReleased?.Invoke(); }
    }

    // ==================================================================
    // From here on: how the poses are mixed. Nothing in it needs changing.
    // ==================================================================

    /// <summary>
    /// Plays Spark's clips and lets one flow into the next.
    /// A new clip starts at once, on the frame it is asked for. What is left of the old pose, and the speed it was moving at, fades out on top of it.
    /// Feet that stand on the floor stay where they stand until the new clip lifts them. No foot goes under the floor.
    /// It never moves the game object. It only needs an Animator whose controller has one state per clip, named like the clip.
    /// </summary>
    sealed class PoseBlender
    {
        sealed class Leg
        {
            public Transform upper, mid, lower, foot;
            public Transform[] pointBone;       // heel and ball on the foot, then one under each claw
            public Vector3[] point;
            public float kneeSide;
            public Vector3 ball, oldBall;       // ball of the foot in the model's space: on screen now, and one frame ago
            public Vector3 off, offSpeed;       // distance from the new clip's foot, fading out
            public bool follow, hold, steer; public float time, hop;
            public float ground, tilt; public Vector3 last;      // slopes: height of the ground under this foot and how it leans, and where the foot was
            public float drift, step = -1f, stepFrom, lift;      // attacks: how far the standing foot is from the clip's, because the game moved him
        }

        const float MinFold = 0.32f;            // hip to hock distance the leg cannot fold below
        const float StepFold = 0.26f;           // a little closer for the moment of a quick step during an attack
        const float SwordOut = 0.26f;           // the sword arm, when he breaks off an attack
        const float Limbs = 0.11f;              // arms and legs never blend faster than this, so they trail the body a little
        const float Carry = 0.5f;               // seconds his weight takes to settle over the planted feet
        const float HeadAside = 50f;            // degrees his head turns towards the camera while he lies on the floor
        const float Frame = 1f / 60f;
        readonly Animator animator;
        readonly Transform model, hips, head;
        readonly Vector3 face;                  // the way his eye points, in the head's own space
        float aside;
        readonly Transform[] bones;
        readonly bool[] limb, swordArm;
        readonly Quaternion[] poseQ, oldQ;      // what was on screen in the last frame, and in the one before
        readonly Vector3[] poseP, oldP;
        readonly Vector3[] offR, offRSpeed, offP, offPSpeed;
        readonly Leg[] legs;
        readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        readonly int hipsIndex;
        readonly Transform[] fingers; readonly Quaternion[] openHand; float fingersOpen;
        readonly Transform sword, wrist, cutter; readonly Transform[] leftArm; readonly Quaternion[] armA;
        float clipTip, scrape, wristTurn;      // the clip's own blade above the floor, how firmly the tip is held down, and what the wrist gives for it, in degrees
        Vector3 lastPosition; float still;
        bool fresh; float lastPace, carrySpeed, carryTime = 9f;       // his weight carrying on when he brakes into an attack
        float blendTime = 1f, blendLength = 1f, limbLength = 1f, swordLength = 1f, lastDt = Frame, floor, size = 1f;

        public string Clip { get; private set; }
        public float ClipTime { get; private set; }
        public float Speed = 1f;
        /// <summary>1 = nothing in his left hand: the fingers relax. 0 = they close round the spike.</summary>
        public float EmptyHand;
        /// <summary>World height of the ground at a point, or NaN if there is none. The sword tip follows it. Null = the ground is as flat as the floor under his feet.</summary>
        public Func<Vector3, float> Ground;
        /// <summary>True while the sword's tip lies on the floor.</summary>
        public bool TipOnFloor { get { return scrape > 0.5f; } }
        /// <summary>Where the tip is right now, in the world. For scrape sparks.</summary>
        public Vector3 Tip { get { return sword != null ? sword.TransformPoint(Blade[0]) : model.position; } }

        /// <summary>Point of the arc cutter, in the world.</summary>
        public Vector3 CutterTip { get { return cutter != null ? cutter.position : model.position; } }

        /// <summary>How far your code moves him forward during a wind-up, in metres, and by when, in seconds. The clips count on it, so the feet stay put.
        /// Other values work too: then he shuffles his feet once.</summary>
        static readonly Dictionary<string, Vector2> Travel = new Dictionary<string, Vector2>
        {
            { "Attack_1", new Vector2(0.5f, 0.24f) }, { "Attack_1_Run", new Vector2(0.5f, 0.24f) }, { "Attack_1_Run_Mirror", new Vector2(0.5f, 0.24f) },
            { "Attack_1_After_4", new Vector2(0.5f, 0.24f) }, { "Attack_1_Dash", new Vector2(0.5f, 0.24f) }, { "Attack_2", new Vector2(0.42f, 0.22f) },
            { "Attack_3", new Vector2(0.36f, 0.24f) }, { "Attack_4", new Vector2(0.8f, 0.5f) }, { "Attack_4_Late", new Vector2(0.8f, 0.5f) },
            { "Attack_2_Late", new Vector2(0.42f, 0.22f) }, { "Attack_3_Late", new Vector2(0.36f, 0.24f) }, { "Launcher", new Vector2(0.25f, 0.26f) },
            { "Launcher_Run", new Vector2(0.25f, 0.26f) }, { "Launcher_Run_Mirror", new Vector2(0.25f, 0.26f) }, { "Launcher_After_1", new Vector2(0.25f, 0.26f) },
            { "Launcher_After_2", new Vector2(0.25f, 0.26f) }, { "Launcher_After_3", new Vector2(0.25f, 0.26f) }, { "Launcher_Dash", new Vector2(0.25f, 0.26f) },
            { "Attack_1_Turn", new Vector2(0.5f, 0.24f) }, { "Launcher_Turn", new Vector2(0.25f, 0.26f) }, { "Attack_1_Turn_Mirror", new Vector2(0.5f, 0.24f) },
            { "Launcher_Turn_Mirror", new Vector2(0.25f, 0.26f) }
        };
        // the end of the blade in the sword bone: the point, and the corner of the cutting edge
        static readonly Vector3[] Blade = { new Vector3(0.0475f, 1.198f, 0f), new Vector3(-0.0475f, 1.108f, 0f) };
        const float TipTouches = 0.02f;         // a clip whose blade is this close to the floor means it to lie on it
        const float WristGives = 50f;           // degrees

        /// <summary>The clips that take him into the run: which frame of Run they begin on, and how many of its frames they go through in one. The newer ones are made for his real speed, 7.9 m/s; Run itself for 4.9.</summary>
        static readonly Dictionary<string, Vector2> Leads = new Dictionary<string, Vector2>
        {
            { "Run_Start", new Vector2(53f, 1f) }, { "Land_ToRun", new Vector2(0f, 1f) }, { "Dash_ToRun", new Vector2(26f, 1f) },
            { "Dash_ToRun_Mirror", new Vector2(53f, 1f) }, { "Land_Hero_ToRun", new Vector2(49f, 1f) }, { "Turn_Hop_ToRun", new Vector2(27f, 1.6122f) },
            { "Turn_Hop_ToRun_Mirror", new Vector2(0f, 1.6122f) }, { "Turn_Hop_Continue", new Vector2(49.1633f, 1.6122f) }, { "Turn_Hop_Continue_Mirror", new Vector2(22.1633f, 1.6122f) },
            { "Dash_Back_ToRun", new Vector2(30.0367f, 1.6122f) }, { "Dash_Back_ToRun_Mirror", new Vector2(3.0367f, 1.6122f) }, { "Dash_Back_Turn", new Vector2(27f, 1.6122f) },
            { "Dash_Back_Turn_Mirror", new Vector2(0f, 1.6122f) }, { "Turn_Quick", new Vector2(33.5837f, 1.6122f) },
            { "Turn_Slide_ToRun", new Vector2(27f, 1.6122f) }, { "Turn_Slide_ToRun_Mirror", new Vector2(0f, 1.6122f) }, { "Turn_Slide_Continue", new Vector2(1f, 1.6122f) },
            { "Turn_Slide_Continue_Mirror", new Vector2(28f, 1.6122f) }
        };
        /// <summary>Frame of Run that fits his legs now. The left foot lands at 0, the right one at 27. -1 = he is not running.</summary>
        public float RunFrame()
        {
            if (Clip == "Run") return Mathf.Repeat(ClipTime / Frame, 54f);
            Vector2 a; return Clip != null && Leads.TryGetValue(Clip, out a) ? Mathf.Repeat(a.x + a.y * ClipTime / Frame, 54f) : -1f;
        }
        /// <summary>A clip that ends in the run and is made for full speed.</summary>
        public bool FullSpeed { get { Vector2 a; return Clip != null && Leads.TryGetValue(Clip, out a) && a.y > 1.2f; } }

        /// <summary>He is dragging the sword behind him, so a jump can start from there.</summary>
        public bool Drags { get { return Clip == "Run" || Dashes(Clip) || Clip == "Dash_ToRun" || Clip == "Land_ToRun" || RunFrame() >= 0f && ClipTime > 0.2f; } }
        /// <summary>Hit 2, 3 or 4, or the launcher, right after the hit before it: the two clips are made to run into each other. Later he has already gone back to his stance.</summary>
        bool Follows(string before) { float next; return Clip != null && Clip.StartsWith(before) && !Clip.EndsWith("_Late") | Clip == before + "_Late" && NextAfter(Clip, out next) && ClipTime < clips[Clip].length - Recovery(Clip) + next + 0.13f; }
        static float Recovery(string clip) { return clip.StartsWith("Attack_1") ? 0.43f : clip.StartsWith("Attack_2") ? 0.43f : clip.StartsWith("Attack_3") ? 0.5f : 0.85f; }

        /// <summary>The version of a clip that fits the pose he is in. turned = he faces the other way from this moment on.</summary>
        public string Variant(string clip, bool turned = false)
        {
            string v = clip, mirror = Clip != null && Clip.EndsWith("_Mirror") ? "_Mirror" : "";
            bool strides = RunFrame() >= 0f, comesRound = turned && (Hops || strides && !TurnsUntil(0.22f) || Clip == "Idle" || Dashes(Clip)) || !turned && TurnsUntil(Halfway);          // his body still faces the old way
            if (clip == "Jump_Takeoff") v = EmptyHand <= 0.5f && Drags && !comesRound ? clip + "_Run" : clip;
            else if (clip == "Attack_1" || clip == "Launcher")
            {
                if (comesRound) v = (strides || Dashes(Clip)) && !TurnsUntil(Halfway) ? Closest(clip + "_Turn", clip + "_Turn_Mirror", true) : clip + "_Turn" + mirror;
                else if (Clip == "Dash" || Clip == "Dash_ToRun" && ClipTime < 0.06f) v = clip + "_Dash";
                else if (turned && Clip == "Turn_Quick" && ClipTime < 0.12f) v = clip;
                else if (strides || Clip == "Dash_Mirror" || (Clip.StartsWith("Run_Stop") || Clip.StartsWith("Dash_End")) && ClipTime < 0.18f) v = Closest(clip + "_Run", clip + "_Run_Mirror");
                else if (clip == "Attack_1" && Follows("Attack_4")) v = "Attack_1_After_4";
                else if (clip == "Launcher") for (int i = 1; i <= 3; i++) if (Follows("Attack_" + i)) v = "Launcher_After_" + i;
            }
            else if (clip == "Attack_2" || clip == "Attack_3" || clip == "Attack_4") v = Follows("Attack_" + (clip[7] - '1')) && !(turned && clip == "Attack_4") ? clip : clip + "_Late";
            else if (clip == "Dash") v = Closest("Dash", "Dash_Mirror");
            else if (clip == "Turn_Hop" || clip == "Turn_Slide") v = Closest(clip, clip + "_Mirror");
            else if (clip == "Dash_Back") v = Hops || TurnsUntil(Halfway) ? clip + mirror : Closest("Dash_Back", "Dash_Back_Mirror");
            return clips.ContainsKey(v) ? v : clip;
        }
        static bool Dashes(string clip) { return clip == "Dash" || clip == "Dash_Mirror"; }
        /// <summary>He stops to change direction: the slide, or the older hop.</summary>
        bool Hops { get { return Clip == "Turn_Hop" || Clip == "Turn_Hop_Mirror" || Slides(Clip); } }
        static bool Slides(string clip) { return clip == "Turn_Slide" || clip == "Turn_Slide_Mirror"; }
        /// <summary>Up to this second of a turn an attack or a dash still starts from his back.</summary>
        float Halfway { get { return Clip != null && Clip.StartsWith("Turn_Slide") ? 0.15f : 0.10f; } }
        /// <summary>He has stopped and is coming round, up to this second.</summary>
        bool TurnsUntil(float second) { return Clip != null && ClipTime < second && (Clip.StartsWith("Turn_Hop_ToRun") || Clip.StartsWith("Turn_Hop_End") || Clip.StartsWith("Turn_Slide_ToRun") || Clip.StartsWith("Turn_Slide_End") || Clip.StartsWith("Dash_Back_Turn") || Clip == "Turn_Quick"); }

        /// <summary>Which of two clips starts with the feet closest to where they are now.</summary>
        string Closest(string a, string b, bool turned = false)
        {
            if (!clips.ContainsKey(a) || !clips.ContainsKey(b)) return a;
            float costA = Away(a, turned), costB = Away(b, turned); Restore();
            return costB < costA ? b : a;
        }
        float Away(string clip, bool turned)
        {
            float cost = 0f; Evaluate(clip, 0f);
            foreach (Leg l in legs) { Vector3 off = Ball(l) - (turned ? new Vector3(-l.ball.x, l.ball.y, -l.ball.z) : l.ball); off.y *= 1.5f; cost += off.sqrMagnitude; }
            return cost;
        }
        /// <summary>Where in the run the feet are closest to where they are now.</summary>
        public float StepInto(string clip)
        {
            float best = float.MaxValue, at = 0f;
            for (float t = 0f; t < clips[clip].length - 0.01f; t += 2f * Frame)
            {
                Evaluate(clip, t); float cost = 0f; var low = new[] { Low(legs[0]), Low(legs[1]) };
                foreach (Leg l in legs) { Vector3 off = Ball(l) - l.ball; off.y *= 1.5f; cost += off.sqrMagnitude; }
                Evaluate(clip, t + 0.05f); for (int j = 0; j < 2; j++) if (low[j] > 0.008f && Low(legs[j]) < low[j] && legs[j].ball.y < 0.06f) cost += 0.06f;      // a foot that stands now may lift, but it cannot be on its way down
                if (cost < best) { best = cost; at = t; }
            }
            Restore(); return at;
        }
        void Restore() { for (int i = 0; i < bones.Length; i++) { bones[i].localRotation = poseQ[i]; bones[i].localPosition = poseP[i]; } }

        /// <summary>When the next attack may start: seconds into the recovery. Attacks that are not in this list end the combo.</summary>
        static readonly Dictionary<string, float> NextFrom = new Dictionary<string, float>
        {
            { "Attack_1", 0.1f }, { "Attack_1_After_4", 0.1f }, { "Attack_1_Dash", 0.1f }, { "Attack_1_Run", 0.1f }, { "Attack_1_Run_Mirror", 0.1f },
            { "Attack_2", 0.1f }, { "Attack_3", 0.12f }, { "Attack_4", 0.42f }, { "Attack_4_Late", 0.42f }, { "Attack_2_Late", 0.1f },
            { "Attack_3_Late", 0.12f }, { "Air_1", 0.1f }, { "Air_2", 0.1f }, { "Air_3", 0.1f }, { "Attack_1_Turn", 0.1f },
            { "Attack_1_Turn_Mirror", 0.1f }
        };
        public static bool NextAfter(string clip, out float recovery) { return NextFrom.TryGetValue(clip, out recovery); }
        /// <summary>Clips that play once up to this second and then repeat only what comes after it: in the air he winds up tighter and tighter, then he holds it.</summary>
        static float LoopFrom(string clip) { return clip == "PowerSurge_Air_Hold" ? 1.05f : -1f; }
        static readonly string[] Grounded = { "Attack_", "Launcher", "PowerSurge", "SpikeThrow", "SpikeCatch", "CutThrough", "ChargedFists", "Hit_" };

        static bool Aloft(string clip) { return clip.StartsWith("Air") || clip.Contains("_Air") || clip == "Launcher_Rise"; }
        /// <summary>Moves that plant his feet.</summary>
        static bool Plants(string clip) { if (Aloft(clip)) return false; foreach (string g in Grounded) if (clip.StartsWith(g)) return true; return false; }
        static float Moved(string clip, float time)
        {
            Vector2 t; if (Travel.TryGetValue(clip, out t)) return t.x * Mathf.Clamp01(time / t.y);
            if (!Strides(clip)) return 0f;
            const float V = 4.9f, A = 40f;                  // the run and the older clips around it
            if (clip == "Run_Start") return time < V / A ? 0.5f * A * time * time : V * (time - 0.5f * V / A);
            if (clip.StartsWith("Run_Stop")) { float s = Mathf.Min(time, V / A); return V * s - 0.5f * A * s * s; }
            if (clip == "Run" || clip == "Land_ToRun" || clip.StartsWith("Dash_ToRun")) return V * time;
            if (clip.StartsWith("Turn_Hop_End") || clip.StartsWith("Turn_Slide_End") || Slides(clip)) return 0f;
            if (clip == "Turn_Hop" || clip == "Turn_Hop_Mirror") return Reversing(time);
            if (clip.StartsWith("Turn_Hop") || clip.StartsWith("Turn_Slide_Continue") || clip.StartsWith("Dash_Back_Turn")) return Full * time;
            if (clip == "Turn_Quick" || clip.StartsWith("Turn_Slide_ToRun")) return time < Full / Gas ? 0.5f * Gas * time * time : Full * (time - 0.5f * Full / Gas);
            if (clip.StartsWith("Dash_Back_ToRun")) return -Reversing(time);
            if (clip.StartsWith("Dash_Back_End")) { float s = Mathf.Min(time, Full / Stop); return -(Full * s - 0.5f * Stop * s * s); }
            return -DashBackSpeed * time;
        }
        // How the game moves him, as the hop and the backward dash expect it: his full speed, and how fast he brakes, turns round, starts and stops (m/s, m/s2).
        // Other values work too: a standing foot then stays where it is on the floor, and only the poses fit a little less well.
        const float Full = 7.9f, Brake = 176f, Gas = 110f, Stop = 120f, DashBackSpeed = 20f;
        static float Reversing(float t) { float a = Full / Brake, b = Full / Gas; return t < a ? Full * t - 0.5f * Brake * t * t : t < a + b ? 0.5f * Full * a - 0.5f * Gas * (t - a) * (t - a) : 0.5f * Full * (a - b) - Full * (t - a - b); }
        /// <summary>The hop, the quick turn and the backward dash: their feet count on the speed of the game.</summary>
        static bool Strides(string clip) { return clip.StartsWith("Turn_") || clip.StartsWith("Dash_Back") || clip == "Run" || clip.StartsWith("Run_St") || clip == "Land_ToRun" || clip.StartsWith("Dash_ToRun"); }
        public float Length(string clip) { return clips[clip].length; }
        public bool Has(string clip) { return clips.ContainsKey(clip); }
        public bool Loops(string clip) { return clips[clip].isLooping || LoopFrom(clip) >= 0f; }
        public bool Done { get { return !Loops(Clip) && ClipTime >= clips[Clip].length - 1e-4f; } }

        /// <summary>How long the old pose takes to fade when this clip starts, in seconds.</summary>
        public float BlendInto(string clip)
        {
            if (clip.StartsWith("Idle")) return 0.22f;
            if (clip.StartsWith("Turn_Slide")) return Slides(clip) ? 0.09f : 0.07f;
            if (clip.StartsWith("Turn_Hop") || clip.StartsWith("Dash_Back")) return clip == "Turn_Hop" || clip == "Turn_Hop_Mirror" ? 0.09f : clip == "Dash_Back" || clip == "Dash_Back_Mirror" ? 0.08f : 0.07f;
            if (clip.Contains("_Turn")) return 0.12f;
            if (clip.EndsWith("_Hang")) return 0.14f;
            if (clip.EndsWith("_Late")) return 0.14f;
            switch (clip)
            {
                case "Turn_Quick": return 0.12f;
                case "Launcher_Rise": return 0.12f;
                case "AirDash": return 0.05f;
                case "Dash_Air": case "Dash_Air_End": return 0.07f;
                case "WallJump": return 0.06f;
                case "Dash": case "Dash_Mirror": case "Jump_Takeoff": case "Jump_Takeoff_Run": return 0.07f;
                case "Hit_Light": case "Hit_Heavy": case "Hit_Light_Back": case "Hit_Heavy_Back": case "Knockdown": return 0.08f;
                case "Land_Hero": return 0.08f;
                case "Land_Hero_ToRun": return 0.12f;
                case "PowerSurge_Fire1": case "PowerSurge_Fire2": case "PowerSurge_Fire3": return Clip == "PowerSurge_To2" || Clip == "PowerSurge_To3" ? 0.14f : 0.10f;
                case "GetUp": return Clip == "Death" ? 0.40f : 0.14f;
                case "WallCling_Grab": return 0.08f;
                case "WallCling_Loop": case "CutThrough_Hold": case "CutThrough_Slash": return 0.10f;
                case "Land": case "Land_ToRun": case "Run": return 0.12f;
                case "Jump_Apex": case "Jump_Fall": return 0.18f;
            }
            if (Plants(clip) || Aloft(clip)) return Clip != null && (Plants(Clip) || Aloft(Clip)) ? 0.11f : 0.14f;      // out of the move before it the poses match already
            return 0.16f;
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
            if (root == null) throw new Exception("Spark: no bone called Root under " + model.name);
            var list = new List<Transform>();
            Collect(root, list);
            bones = list.ToArray(); int n = bones.Length;
            poseQ = new Quaternion[n]; oldQ = new Quaternion[n]; poseP = new Vector3[n]; oldP = new Vector3[n];
            offR = new Vector3[n]; offRSpeed = new Vector3[n]; offP = new Vector3[n]; offPSpeed = new Vector3[n]; limb = new bool[n]; swordArm = new bool[n];
            for (int i = 0; i < n; i++) for (Transform t = bones[i]; t != null && t != root; t = t.parent) if (t.name.StartsWith("Shoulder") || t.name.StartsWith("UpperArm") || t.name.StartsWith("UpperLeg")) { limb[i] = true; if (t.name == "UpperArm_L") swordArm[i] = true; }
            hips = Find(root, "Hips");
            hipsIndex = Array.IndexOf(bones, hips);
            var hand = new List<Transform>(); foreach (Transform t in bones) if (t.name.EndsWith("_L") && (t.name.StartsWith("Index") || t.name.StartsWith("Middle") || t.name.StartsWith("Ring") || t.name.StartsWith("Pinky") || t.name.StartsWith("Thumb"))) hand.Add(t);
            fingers = hand.ToArray(); openHand = new Quaternion[fingers.Length];
            if (clips.ContainsKey("SpikeThrow")) { Evaluate("SpikeThrow", 0.75f); for (int i = 0; i < fingers.Length; i++) openHand[i] = fingers[i].localRotation; }
            sword = Find(root, "Spike"); wrist = Find(root, "Hand_L"); cutter = Find(root, "Cutter_Tip");
            var arm = new List<Transform>(); Transform upperArm = Find(root, "UpperArm_L"); if (upperArm != null) Collect(upperArm, arm); arm.Remove(sword); arm.RemoveAll(t => t.name == "Spike_Tip");
            leftArm = arm.ToArray(); armA = new Quaternion[leftArm.Length];
            head = Find(root, "Head"); Evaluate("Idle", 0f); face = Quaternion.Inverse(head.rotation) * model.forward;
            FindLights();
            lastPosition = model.position;
            legs = new[] { MakeLeg(root, "L"), MakeLeg(root, "R") };
        }

        public void Play(string clip, float time = 0f, bool turn = false) { Play(clip, time, BlendInto(clip), turn); }

        /// <summary>Start a clip. turn = the caller wants the model to face the other way from now on.</summary>
        public void Play(string clip, float time, float blend, bool turn) { Play(clip, time, blend, turn ? Quaternion.AngleAxis(180f, Vector3.up) * model.rotation : model.rotation, turn); }

        /// <summary>Start a clip and set the model's rotation. His body stays as it is in the world and turns to the new rotation during the blend.</summary>
        public void Play(string clip, float time, float blend, Quaternion rotation, bool turn)
        {
            if (!clips.ContainsKey(clip)) { Debug.LogWarning("Spark has no clip called " + clip); return; }
            if (Clip == null)
            {
                Clip = clip; ClipTime = time; model.rotation = rotation; lastPosition = model.position; Evaluate(clip, time); blendTime = blendLength = limbLength = swordLength = 1f;
                foreach (Leg l in legs) { l.kneeSide = KneeSide(l); l.ball = l.oldBall = Ball(l); }
                for (int i = 0; i < bones.Length; i++) { poseQ[i] = oldQ[i] = bones[i].localRotation; poseP[i] = oldP[i] = bones[i].localPosition; }
                return;
            }
            // He does not spin round in an instant. Clips that hold the turn themselves need no help; anything else that turns him, or stops him halfway round, gets the time for it.
            bool round = clip.StartsWith("Turn") || clip.Contains("_Turn") || clip.StartsWith("Dash_Back");
            if (!round && turn) blend = Mathf.Max(blend, clip == "Dash_Air" ? 0.18f : 0.28f);
            else if (!round && TurnsUntil(0.22f) && clip != "Run") blend = Mathf.Max(blend, 0.24f);
            else if (Dashes(Clip) && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.20f);
            else if (Clip == "Dash_Air" && !clip.StartsWith("Dash")) blend = Mathf.Max(blend, 0.16f);
            else if (Dashes(clip) && Plants(Clip)) blend = Mathf.Max(blend, 0.13f);
            else if (!round && (Hops || Clip == "Dash_Back" || Clip == "Dash_Back_Mirror") && !clip.StartsWith("Run")) blend = Mathf.Max(blend, 0.18f);
            int count = bones.Length; float T = Mathf.Max(0.001f, blend), TL = Mathf.Max(T, Dashes(clip) ? 0.13f : Limbs), g = Frame / Mathf.Max(lastDt, 1e-4f);
            float TS = Moves(clip) && !Moves(Clip) || Clip == "PowerSurge_To3" && clip != "PowerSurge_Hold3" ? Mathf.Max(TL, SwordOut) : TL;            // cut out of an attack: the heavy sword takes longer to come round than he does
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
                float t = swordArm[i] ? TS : limb[i] ? TL : T;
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
                    l.follow = !(far > 0.25f && later[j, 1] > 0.01f);               // far away and about to lift: swing it round with the leg instead
                    if (!l.follow) l.hop = 0.08f;
                    else if (stood && down && far < 0.45f) { l.drift = l.off.z; l.off.y = l.off.z = 0f; l.offSpeed = Vector3.zero; }
                    else if (far > 0.04f) l.hop = Mathf.Min(0.08f, 0.012f + far * 0.3f);
                }
                else if ((clip == "Turn_Hop" || clip == "Turn_Hop_Mirror" || Slides(clip)) && onGround && later[j, 1] < 0.006f)       // the foot he throws himself back from comes down where it is
                {
                    l.follow = true; l.drift = Mathf.Clamp(l.off.z, -0.35f, 0.3f); l.off.z -= l.drift; l.offSpeed = Vector3.zero;
                }
                else if (Dashes(clip)) l.hop = Mathf.Clamp(far * 0.14f, stood ? 0.06f : 0f, 0.13f);                     // he shoots off: both feet leave the ground
                else if (stood && down && lifts && far < 0.26f) { l.follow = l.hold = true; l.offSpeed = Vector3.zero; l.off.y = 0f; }
                else if (far <= 0.04f || landing && down && far < 0.12f)                         // already in the right place: follow the clip's foot exactly
                {
                    l.follow = true;
                    if (down || later[j, 1] < 0.01f) l.offSpeed = Vector3.zero;
                    if (landing && down) l.off.y = 0f;
                }
                else l.hop = Mathf.Min(0.11f, 0.012f + far * 0.4f);                 // too far away: a small step
            }
            for (int i = 0; i < count; i++) { bones[i].localRotation = nowQ[i]; bones[i].localPosition = nowP[i]; }          // on screen nothing has changed yet; that matters while time stands still
            Clip = clip; ClipTime = time; blendTime = 0f; blendLength = T; limbLength = TL; swordLength = TS;
        }

        /// <summary>Call once a frame, after the movement. floorY = world height of the ground under him.</summary>
        public void Tick(float dt, float floorY)
        {
            if (dt <= 0f) return;
            UpdateLights(dt);
            size = model.lossyScale.y; float moved = Vector3.Dot(model.position - lastPosition, model.forward) / size; lastPosition = model.position;
            if (Mathf.Abs(moved) > 1f) moved = 0f;                      // teleported
            floor = (floorY - model.position.y) / size; bool onGround = Mathf.Abs(floor) < 0.01f;
            float expected = Clip == "PowerSurge_Fire3" || Slides(Clip) ? moved : Moved(Clip, ClipTime + dt * Speed) - Moved(Clip, ClipTime);        // the third shot throws him back, and he slides to change direction: there his feet plough over the floor with him
            ClipTime += dt * Speed; blendTime += dt; lastDt = dt;
            if (fresh)          // he was running: his weight carries on for a moment over the planted feet
            {
                fresh = false; float brake = lastPace - moved / dt;
                if (Mathf.Abs(brake) > 0.8f && onGround) { carrySpeed = Mathf.Clamp(brake, -4.5f, 4.5f); carryTime = 0f; }
            }
            lastPace = moved / dt; carryTime += dt;
            float carry = carryTime < Carry ? carrySpeed * carryTime * Mathf.Pow(1f - carryTime / Carry, 3f) : 0f;
            Evaluate(Clip, ClipTime); clipTip = BladeLow() / size;
            bool act = Plants(Clip), strides = Strides(Clip), stand = (act || strides) && onGround;
            still = Mathf.Abs(moved) < 0.1f * dt ? still + dt : 0f;
            for (int j = 0; j < 2; j++)
            {
                Leg l = legs[j]; l.oldBall = l.ball; l.lift = 0f; float low = Low(l); Vector3 ball = Ball(l);
                // the game moves him while he attacks (the step forward): a foot on the floor stays there, and steps up again once he has stopped
                if (!stand) { l.drift = 0f; l.step = -1f; }
                else if (l.step >= 0f)
                {
                    l.step += dt / 0.15f; float part = Mathf.Min(1f, l.step), m = Mathf.Clamp01((part - 0.12f) / 0.72f), s = Mathf.Sin(Mathf.PI * part);
                    l.drift = l.stepFrom * (1f - m * m * (3f - 2f * m)); l.lift = 0.05f * s * s;
                    if (part >= 1f) l.step = -1f;
                }
                else if (low < (strides ? 0.016f : 0.006f))
                {
                    l.drift = Mathf.Clamp(l.drift - (moved - expected), strides ? -0.35f : -0.6f, strides ? 0.35f : 0.6f);
                    if (!strides && (still > 0.04f && Mathf.Abs(l.drift) > 0.06f || Mathf.Abs(l.drift) > 0.32f) && legs[1 - j].step < 0f) { l.step = 0f; l.stepFrom = l.drift; }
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
            float bodyA, bodyB, limbA, limbB, armsA, armsB; Fade(blendTime, swordLength, out armsA, out armsB); Fade(blendTime, blendLength, out bodyA, out bodyB); Fade(blendTime, limbLength, out limbA, out limbB);
            for (int i = 0; i < bones.Length; i++)
            {
                oldQ[i] = poseQ[i]; oldP[i] = poseP[i];
                float a = swordArm[i] ? armsA : limb[i] ? limbA : bodyA, b = swordArm[i] ? armsB : limb[i] ? limbB : bodyB;
                if (a > 0f) { bones[i].localRotation = Exp(offR[i] * a + offRSpeed[i] * b) * bones[i].localRotation; bones[i].localPosition += offP[i] * a + offPSpeed[i] * b; }
            }

            if (carry != 0f) hips.position += model.forward * (carry * size);
            float k = Mathf.Min(1f, blendTime / (act ? limbLength : blendLength)), arc = k < 1f ? Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.75f)) : 0f; arc *= arc;
            bool even = Mathf.Abs(model.lossyScale.x - size) < 0.02f * size;                    // squashed flat (the placeholder for being down): leave the legs alone
            float flying = Dashes(Clip) || Clip == "Dash_Back" || Clip == "Dash_Back_Mirror" ? Mathf.Min(0.03f, ClipTime * 1.5f) * Mathf.Clamp01((0.20f - ClipTime) / 0.03f) : 0f;          // no foot drags on the floor while he shoots off
            if (even) foreach (Leg l in legs)
            {
                if (l.steer) Move(l, model.TransformPoint(l.ball) - l.pointBone[1].TransformPoint(l.point[1]));
                float low = Low(l) - floor, want = Mathf.Max(Mathf.Max(l.hop * arc, l.lift), flying), up = Mathf.Max(low < want ? want - Mathf.Max(low, 0f) : 0f, low < 0f ? -low : 0f);
                if (up > 1e-5f) Move(l, Vector3.up * (up * size), l.step >= 0f || act && l.hop > 0f ? StepFold : MinFold);
            }
            float under = Mathf.Min(Low(legs[0]), Low(legs[1])) - floor;
            if (under < flying) hips.position += Vector3.up * ((flying - under) * size);       // a leg that cannot fold further lifts the body instead

            TipToGround(dt, onGround, floorY);
            for (int i = 0; i < bones.Length; i++) { poseQ[i] = bones[i].localRotation; poseP[i] = bones[i].localPosition; }
            foreach (Leg l in legs) l.ball = Ball(l);
            // after the pose is remembered: the next move starts from the level pose
            if (even && Slope(onGround && Ground != null && !Lies(Clip, ClipTime), dt, floorY)) { float keep = wristTurn; TipToGround(0f, onGround, floorY); wristTurn = keep; }
            // lying down he lets his head fall towards the camera (it looks along +Z), whichever way he faces: that is where his eye goes out
            bool lies = Lies(Clip, ClipTime);
            aside = Mathf.MoveTowards(aside, lies ? 1f : 0f, dt / 0.7f);
            if (aside > 0f)
            {
                Vector3 up = head.rotation * Vector3.up; float to = Vector3.Dot(Vector3.Cross(up, head.rotation * face), new Vector3(0f, 0f, -1f)) > 0f ? 1f : -1f;
                head.rotation = Quaternion.AngleAxis(to * HeadAside * aside * aside * (3f - 2f * aside), up) * head.rotation;
            }
            fingersOpen = Mathf.MoveTowards(fingersOpen, !Clip.StartsWith("SpikeThrow") && !Clip.StartsWith("SpikeCatch") && !Moves(Clip) ? EmptyHand : 0f, dt / 0.15f);
            if (fingersOpen > 0f) for (int i = 0; i < fingers.Length; i++) fingers[i].localRotation = Quaternion.Slerp(fingers[i].localRotation, openHand[i], 0.6f * fingersOpen);
        }

        static bool Lies(string clip, float t) { return clip == "Downed_Loop" || clip == "Knockdown" && t > 0.7f || clip == "Death" && t > 1.9f || clip == "GetUp" && t < 0.2f; }

        /// <summary>Puts each foot on the ground that is really under it and lays its sole along the slope. His body sinks a little, so the lower foot still gets there. Returns false on level ground.</summary>
        bool Slope(bool walks, float dt, float floorY)
        {
            float want = 0f; Vector3 ahead = model.forward * (0.13f * size);
            if (Vector3.Dot(model.forward, leanedTo) < 0f) foreach (Leg l in legs) l.tilt = -l.tilt;        // he turned round: what leaned forward now leans back
            leanedTo = model.forward;
            foreach (Leg l in legs)
            {
                float y = 0f, tilt = 0f; Vector3 here = l.pointBone[1].TransformPoint(l.point[1]);
                if (walks)
                {
                    y = (FootAt(here, floorY) - floorY) / size;
                    float a = FootAt(here + ahead, floorY), b = FootAt(here - ahead, floorY); tilt = Mathf.Abs(a - b) > 0.26f * size ? 0f : Mathf.Atan2(a - b, 0.26f * size) * 180f / Mathf.PI;       // a step is not a slope
                }
                float quick = (here - l.last).magnitude / size / dt, rate = quick > 60f ? 1000f : 1.5f + 0.9f * quick; l.last = here;
                l.ground = Mathf.MoveTowards(l.ground, y, rate * dt); l.tilt = Mathf.MoveTowards(l.tilt, tilt, 360f * dt); want = Mathf.Min(want, l.ground);
            }
            sink = Mathf.MoveTowards(sink, want, (0.8f + 0.5f * Mathf.Abs(lastPace)) * dt);
            if (sink > -1e-4f && Mathf.Abs(legs[0].ground) < 1e-4f && Mathf.Abs(legs[1].ground) < 1e-4f && Mathf.Abs(legs[0].tilt) + Mathf.Abs(legs[1].tilt) < 0.05f) return false;
            var spot = new Vector3[2]; var down = new float[2];
            for (int j = 0; j < 2; j++) { Leg l = legs[j]; down[j] = 1f - Mathf.Clamp01((Low(l) - floor) / 0.14f); spot[j] = l.pointBone[1].TransformPoint(l.point[1]) + Vector3.up * (l.ground * size); }
            hips.position += Vector3.up * (sink * size);
            for (int pass = 0; pass < 3; pass++)
            {
                float up = 0f;
                for (int j = 0; j < 2; j++)
                {
                    Leg l = legs[j]; if (pass == 0) l.foot.rotation = Quaternion.AngleAxis(-l.tilt * down[j], model.right) * l.foot.rotation;
                    Move(l, spot[j] - l.pointBone[1].TransformPoint(l.point[1]), StepFold); up = Mathf.Max(up, spot[j].y - l.pointBone[1].TransformPoint(l.point[1]).y);
                }
                if (up < 0.002f * size) break;
                hips.position += Vector3.up * up;           // uphill a knee cannot fold any further: his body gives way upward
            }
            return true;
        }
        float sink; Vector3 leanedTo;
        float FootAt(Vector3 point, float floorY)
        {
            float y = Ground(point);
            return float.IsNaN(y) || Mathf.Abs(y - floorY) > 0.45f * size ? floorY : y;             // over a ledge: he holds the foot level
        }

        /// <summary>The blade never goes through the ground, and where a clip lays its tip on the floor it stays on the floor: during blends, up and down slopes. His wrist gives.</summary>
        void TipToGround(float dt, bool onGround, float floorY)
        {
            bool lies = onGround && sword != null && EmptyHand < 0.5f && Mathf.Abs(clipTip) < TipTouches;
            scrape = Mathf.MoveTowards(scrape, lies ? 1f : 0f, dt / 0.08f);
            if (!onGround || sword == null || EmptyHand >= 0.5f) { wristTurn = 0f; return; }
            float hold = scrape * scrape * (3f - 2f * scrape), stab = Mathf.Clamp01((clipTip + 0.06f) / 0.04f), left = WristGives;       // a clip that drives the blade into the floor may do so
            float total = 0f, lowest = wristTurn - 700f * dt;              // up at once, so the blade is never in the ground; down a step it sinks quickly but softly
            for (int n = 0; n < 4; n++)
            {
                Vector3 a = sword.TransformPoint(Blade[0]), b = sword.TransformPoint(Blade[1]), low = a.y - At(a, floorY) < b.y - At(b, floorY) ? a : b, arm = low - wrist.position, ahead = new Vector3(arm.x, 0f, arm.z);
                float r = arm.magnitude, give = Mathf.Max(0f, left), flat = ahead.magnitude; if (r < 1e-3f) break;
                if (flat > 1e-3f) ahead = ahead * (1f / flat);
                float ground = At(low, floorY), rises = 0f;
                if (Ground != null) { rises = (ground - At(low - ahead * (0.3f * size), floorY)) / (0.3f * size); if (Mathf.Abs(rises) > 1.2f) rises = 0f; }     // a step is not a slope
                float gap = low.y - ground, share = gap < 0f ? stab : hold;
                if (share <= 0f || Mathf.Abs(gap) < 1e-4f) break;
                if (n == 0 && gap < 0f && flat < 0.5f * r)          // hanging almost straight down it goes round on his left, so it never flips from front to back
                {
                    float down = Mathf.Clamp((ground - wrist.position.y) / r, -0.999f, 0.999f), need = Mathf.Sqrt(1f - down * down), part = flat / r, side = Mathf.Clamp01((0.5f - part) / 0.4f); side = side * side * (3f - 2f * side) * share;
                    if (need > part && side > 0f)
                    {
                        Vector3 to = ahead * part - model.right * ((need - part) * side), sw = (to.normalized * need + Vector3.up * down) * r; sw = arm + (sw - arm) * side;
                        Quaternion q = Quaternion.FromToRotation(arm, sw); total += Quaternion.Angle(Quaternion.identity, q); left -= 0.5f * total; wrist.rotation = q * wrist.rotation; continue;
                    }
                }
                float now = Mathf.Asin(Mathf.Clamp(arm.y / r, -1f, 1f)), want = Mathf.Atan2(rises, 1f) + Mathf.Asin(Mathf.Clamp((ground - rises * flat - wrist.position.y) / (r * Mathf.Sqrt(1f + rises * rises)), -0.999f, 0.999f));
                float turn = Mathf.Clamp((want - now) * 180f / Mathf.PI * (n == 0 || gap < 0f ? share : hold > 0.999f ? 1f : 0f), -give, gap < 0f ? Mathf.Max(0f, left + 35f) : give);
                if (gap > 0f && total + turn < lowest) turn = Mathf.Min(0f, lowest - total);
                if (Mathf.Abs(turn) < 1e-3f) break;
                left -= Mathf.Abs(turn); total += turn; wrist.rotation = Quaternion.AngleAxis(turn, Vector3.Cross(arm, Vector3.up).normalized) * wrist.rotation;
            }
            wristTurn = total;
        }

        float At(Vector3 point, float floorY)
        {
            float y = Ground != null ? Ground(point) : floorY;
            return float.IsNaN(y) || Mathf.Abs(y - floorY) > 1.2f * size ? floorY : y;              // over a ledge: he holds it level
        }

        float BladeLow() { return sword == null ? 1f : Mathf.Min(sword.TransformPoint(Blade[0]).y, sword.TransformPoint(Blade[1]).y) - model.position.y; }

        /// <summary>Standing, running, jumping, landing, dashing. Without the sword his left arm then moves as in Idle_Empty and Run_Empty.</summary>
        static bool Moves(string clip) { return clip != null && (clip.StartsWith("Idle") || clip.StartsWith("Run") || clip.StartsWith("Turn") || clip.StartsWith("Land") || clip.StartsWith("Jump") || clip.StartsWith("Dash")); }

        /// <summary>How much a movement clip is running (0 to 1) and which second of Run it matches.</summary>
        float RunPart(string clip, float time, out float at)
        {
            float t = Mathf.Clamp01(time / clips[clip].length); at = time; Vector2 a;
            if (clip == "Run_Stop") { at = time + 51f * Frame; return Mathf.Clamp01(1f - 1.6f * t); }
            if (clip == "Run_Stop_Mirror") { at = time + 24f * Frame; return Mathf.Clamp01(1f - 1.6f * t); }
            if (Leads.TryGetValue(clip, out a)) { at = (a.x + a.y * time / Frame) * Frame; return clip.StartsWith("Turn") ? 1f : t; }
            if (clip == "Turn_Hop" || clip == "Turn_Hop_Mirror") { at = (clip == "Turn_Hop" ? 2f : 29f) * Frame; return 1f; }
            if (Slides(clip)) { at = (clip == "Turn_Slide" ? 2f : 29f) * Frame; return 1f; }
            if (clip.StartsWith("Turn_Slide_End")) { at = (clip == "Turn_Slide_End" ? 27f : 0f) * Frame; return 1f - t; }
            if (clip.StartsWith("Turn_Hop_End")) { at = (clip == "Turn_Hop_End" ? 27f : 0f) * Frame; return 1f - t; }
            if (clip.StartsWith("Dash_Back")) { at = 2f * Frame; return clip.StartsWith("Dash_Back_End") ? 0f : 1f - t; }
            return clip == "Run" ? 1f : 0f;
        }

        /// <summary>Other moves without the sword: how far his left arm hangs as in Idle_Empty, or holds on to the wall itself.</summary>
        static float EmptyPart(string clip, float t, out bool wall)
        {
            wall = clip.StartsWith("Wall");
            if (clip == "WallCling_Grab") return Mathf.Clamp01(t / 0.2f);
            if (clip == "WallCling_Loop") return 1f;
            if (clip == "WallJump") { wall = t < 0.2f; return wall ? 1f - Mathf.Clamp01((t - 0.1f) / 0.1f) : Mathf.Clamp01((t - 0.2f) / 0.2f); }
            if (clip == "GetUp") return Mathf.Clamp01((t - 0.5f) / 0.4f);
            if (clip == "Death") return 1f - Mathf.Clamp01((t - 1.2f) / 0.4f);
            if (clip == "Knockdown") return 1f - Mathf.Clamp01((t - 0.3f) / 0.3f);
            return clip.StartsWith("PowerSurge") || clip.StartsWith("Hit_") || clip == "ChargedFists" || clip == "AirDash" ? 1f : 0f;
        }

        void Evaluate(string clip, float time)
        {
            if (EmptyHand <= 0f || leftArm == null || clip.EndsWith("_Empty") || !clips.ContainsKey("Idle_Empty") || !clips.ContainsKey("Run_Empty")) { Raw(clip, time); return; }
            float at, part = 1f;
            if (Moves(clip))
            {
                float run = RunPart(clip, time, out at);
                if (run > 0f) { Raw("Run_Empty", at); for (int i = 0; i < leftArm.Length; i++) armA[i] = leftArm[i].localRotation; }
                if (run < 1f) { Raw("Idle_Empty", time); for (int i = 0; i < leftArm.Length; i++) armA[i] = run > 0f ? Quaternion.Slerp(leftArm[i].localRotation, armA[i], run * run * (3f - 2f * run)) : leftArm[i].localRotation; }
            }
            else
            {
                bool wall; part = EmptyPart(clip, time, out wall); part = part * part * (3f - 2f * part);
                if (part <= 0f || wall && !clips.ContainsKey("WallCling_Empty")) { Raw(clip, time); return; }
                Raw(wall ? "WallCling_Empty" : "Idle_Empty", wall && clip != "WallCling_Loop" ? 0f : time); for (int i = 0; i < leftArm.Length; i++) armA[i] = leftArm[i].localRotation;
            }
            Raw(clip, time);
            for (int i = 0; i < leftArm.Length; i++) leftArm[i].localRotation = Quaternion.Slerp(leftArm[i].localRotation, armA[i], EmptyHand * part);
        }

        void Raw(string clip, float time)
        {
            AnimationClip c = clips[clip];
            float from = LoopFrom(clip), t = from >= 0f ? (time < from ? Mathf.Max(0f, time) : from + Mathf.Repeat(time - from, c.length - from)) : c.isLooping ? Mathf.Repeat(time, c.length) : Mathf.Clamp(time, 0f, c.length);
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
            Vector3 axis = (t2 - h) / d2, n = l.mid.right * l.kneeSide;            // the knee bends about its own hinge, so it can never flip over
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
            var l = new Leg { upper = Find(root, "UpperLeg_" + s), mid = Find(root, "MidLeg_" + s), lower = Find(root, "LowerLeg_" + s), foot = Find(root, "Foot_" + s) };
            l.pointBone = new[] { l.foot, l.foot, Find(root, "Claw_Outer_" + s), Find(root, "Claw_Middle_" + s), Find(root, "Claw_Inner_" + s) };
            l.point = s == "L" ? PointsL : PointsR;
            return l;
        }
        // lowest points of heel, ball and the three claw tips, each in its own bone
        static readonly Vector3[] PointsL = { new Vector3(-0.0365f, -0.0092f, 0.1946f), new Vector3(0.0430f, 0.1593f, 0.0386f), new Vector3(-0.0002f, 0.1199f, 0.0018f), new Vector3(-0.0002f, 0.1199f, 0.0018f), new Vector3(0.0002f, 0.1199f, 0.0018f) };
        static readonly Vector3[] PointsR = { new Vector3(0.0365f, -0.0092f, 0.1946f), new Vector3(-0.0430f, 0.1593f, 0.0386f), new Vector3(0.0002f, 0.1199f, 0.0018f), new Vector3(0.0002f, 0.1199f, 0.0018f), new Vector3(-0.0002f, 0.1199f, 0.0018f) };


        // ------------------------------------------------------------------ his lights

        // brightness over time for the eye, the core and the nozzle: second, brightness, second, brightness, ...
        static readonly Dictionary<string, float[][]> Lights = new Dictionary<string, float[][]>
        {
            { "Knockdown", new[] { new[] { 0f, 1f, 0.1f, 0.55f, 0.3f, 0.9f, 0.6f, 0.35f, 0.8f, 0.6f, 1.6f, 0.45f }, new[] { 0f, 1f, 0.6f, 0.7f, 0.75f, 0.3f, 1.6f, 0.25f }, new[] { 0f, 1f, 0.15f, 0.4f, 0.6f, 0f, 1.6f, 0f } } },
            { "Downed_Loop", new[] { new[] { 0f, 0.45f, 1.5f, 0.75f, 2.1f, 0.6f, 3.2f, 0.4f, 3.6f, 0.45f }, new[] { 0f, 0.25f, 1.5f, 0.45f, 3.2f, 0.22f, 3.6f, 0.25f }, new[] { 0f, 0f, 3.6f, 0f } } },
            { "GetUp", new[] { new[] { 0f, 0.45f, 0.25f, 0.3f, 0.55f, 0.9f, 0.8f, 1f, 2.7f, 1f }, new[] { 0f, 0.25f, 0.3f, 0.9f, 0.5f, 1f, 2.7f, 1f }, new[] { 0f, 0f, 0.5f, 0f, 0.75f, 1f, 2.7f, 1f } } },
            { "Death", new[] { new[] { 0f, 1f, 0.7f, 0.8f, 1f, 0.6f, 1.6f, 0.35f, 2.2f, 0.45f, 2.55f, 0.75f, 3f, 0.3f, 3.2f, 0.4f, 3.55f, 0f, 3.9f, 0f }, new[] { 0f, 1f, 0.75f, 0.7f, 1.1f, 0.4f, 1.6f, 0.25f, 2.2f, 0.25f, 2.7f, 0f, 3.9f, 0f }, new[] { 0f, 1f, 0.15f, 0.3f, 0.4f, 0f, 3.9f, 0f } } }
        };
        static readonly string[] LightNames = { "M_Spark_Eye", "M_Spark_Core", "M_Spark_Nozzle" };
        sealed class Lamp { public Renderer on; public int slot, kind; public Color full; }
        readonly List<Lamp> lamps = new List<Lamp>();
        readonly float[] level = { 1f, 1f, 1f };
        MaterialPropertyBlock block;
        bool dimmed;

        /// <summary>Head straight and all lights on at once, for a respawn.</summary>
        public void WakeUp() { aside = 0f; level[0] = level[1] = level[2] = 1f; }

        void FindLights()
        {
            block = new MaterialPropertyBlock();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++)
                    for (int k = 0; k < 3; k++)
                        if (m[i] != null && m[i].name.StartsWith(LightNames[k]) && m[i].HasProperty("_EmissionColor"))
                            lamps.Add(new Lamp { on = r, slot = i, kind = k, full = m[i].GetColor("_EmissionColor") });
            }
        }

        /// <summary>False = leave the glow of his materials alone.</summary>
        public bool DimLights = true;
        public float LightLevel(int lamp) { return level[lamp]; }

        void UpdateLights(float dt)
        {
            float[][] curves; Lights.TryGetValue(Clip, out curves); bool all = true; float now = Loops(Clip) ? Mathf.Repeat(ClipTime, Length(Clip)) : ClipTime;
            for (int k = 0; k < 3; k++)
            {
                level[k] = Mathf.MoveTowards(level[k], curves == null ? 1f : Curve(curves[k], now), dt / 0.12f);
                if (level[k] < 1f) all = false;
            }
            if (!DimLights || all && !dimmed) return;
            foreach (Lamp l in lamps)
            {
                block.Clear(); if (!all) block.SetColor("_EmissionColor", l.full * level[l.kind]);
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
