using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Only for trying Spark's clips on a flat floor. It is not the player controller and touches none of your scripts.
/// It chooses the clips exactly like SparkAnimator: the first part of this file is a copy of it. At the bottom is a small stand-in for the game.
/// A / D or arrows run. Run one way and press the other: he hops and comes round. Space jumps, Left Shift dashes: with the run, against it (backwards), or in the air (once per jump). Tab switches slow motion.
/// J attacks: J J J J is the whole combo, on the ground and in the air. W + J, or U, is the launcher.
/// 1, 2 the extra idles, 3 (hold) Power Surge, 4 throw the sword, 5 catch it, 6 (hold) Cut Through, 7 Charged Fists, 8 hang on a wall in the air (Space jumps off). 3, 4 and 5 work in the air too.
/// 9 small hit, 0 big hit, O and P the same from behind, N falls (N again: gets up), M dies (M again: back on his feet).
/// T drops him from 8 m: the hero landing. Hold a direction to run on out of it.
/// Put it on the model itself. Look at him with a camera that points along +Z.
/// </summary>
[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public class SparkClipTester : MonoBehaviour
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
    SparkPoseBlender pose;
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
    public static float NextAttackAt(string clipName, float startup, float active, float recovery) { return startup + active + (SparkPoseBlender.NextAfter(clipName, out float next) ? next : recovery); }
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
            Debug.LogWarning("SparkClipTester: the Animator on " + name + " has no controller. Run Tools > Spark > 1. Build clip controller and assign Spark_Clips.", this);
            return false;
        }
        var made = new SparkPoseBlender(animator);
        if (!made.Has("Idle") || !made.Has("Run_Start") || !made.Has("Idle_Scan"))
        {
            failed = true; animator.enabled = true;
            Debug.LogWarning("SparkClipTester: the controller on " + name + " does not hold the new clips. Run Tools > Spark > 1. Build clip controller and assign Spark_Clips.", this);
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
    // The stand-in for your game. It moves him with your numbers (SO_Movement_Spark, 1 January 2027) and calls the same methods as your own code.
    // ==================================================================

    [Header("Stand-in movement (your own controller replaces this)")]
    public float runSpeed = 7.9f;
    public float gasOnGround = 110f, stopOnGround = 120f, turnOnGround = 24f, gasInAir = 80f;
    public float jumpVelocity = 18.1f, gravity = 43f, fallGravity = 1.5f;
    public float dashSpeed = 20f, airDashSpeed = 24f;
    public float launchHeight = 2.5f, launchTime = 0.30f, holdTime = 0.55f;
    public float floorY = 0f;
    public Transform followCamera;

    static readonly Dictionary<string, Vector4> Moves = new Dictionary<string, Vector4>        // wind-up, swing, recovery, step forward
    {
        { "Attack_1", new Vector4(0.24f, 0.15f, 0.43f, 0.5f) },
        { "Attack_2", new Vector4(0.22f, 0.15f, 0.43f, 0.42f) },
        { "Attack_3", new Vector4(0.24f, 0.16f, 0.5f, 0.36f) },
        { "Attack_4", new Vector4(0.5f, 0.2f, 0.85f, 0.8f) },
        { "Launcher", new Vector4(0.26f, 0.16f, 0.5f, 0.25f) },
        { "Air_1", new Vector4(0.2f, 0.14f, 0.34f, 0f) },
        { "Air_2", new Vector4(0.24f, 0.17f, 0.34f, 0f) },
        { "Air_3", new Vector4(0.25f, 0.16f, 0.34f, 0f) },
        { "Air_4", new Vector4(0.48f, 0.18f, 0.6f, 0f) }
    };

    float x, y, vx, vy, dash, attackTime, buffer, hold, airDash, coil, sinceTurn = 9f, launchFrom;
    int face = 1, dashWay = 1; bool air, airDashed, back, ranFast, spent, wall, started;
    string attack = "", wanted = "", held = "";

    string NextHit(string now, bool up)
    {
        switch (now)
        {
            case "": return air ? (spent || up ? "" : "Air_1") : up ? "Launcher" : "Attack_1";
            case "Attack_1": return up ? "Launcher" : "Attack_2";
            case "Attack_2": return up ? "Launcher" : "Attack_3";
            case "Attack_3": return up ? "Launcher" : "Attack_4";
            case "Attack_4": return up ? "" : "Attack_1";
            case "Launcher": return air && !up ? "Air_1" : "";
            case "Air_1": return "Air_2"; case "Air_2": return "Air_3"; case "Air_3": return "Air_4";
        }
        return "";
    }

    void StartHit(string hit) { attack = hit; attackTime = hold = buffer = 0f; Vector4 m = Moves[hit]; PlayAttack(hit, m.x + m.y + m.z, face); }

    void Update()
    {
        int d = 0, key = 0; bool jump = false, dashKey = false, slow = false, holdKey = false, hit = false, up = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k != null)
        {
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) d++;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) d--;
            jump = k.spaceKey.wasPressedThisFrame; dashKey = k.leftShiftKey.wasPressedThisFrame; slow = k.tabKey.wasPressedThisFrame; holdKey = k.digit6Key.isPressed || k.digit3Key.isPressed;
            hit = k.jKey.wasPressedThisFrame; up = k.wKey.isPressed || k.upArrowKey.isPressed; if (k.uKey.wasPressedThisFrame) hit = up = true;
            key = k.digit1Key.wasPressedThisFrame ? 1 : k.digit2Key.wasPressedThisFrame ? 2 : k.digit3Key.wasPressedThisFrame ? 3 : k.digit4Key.wasPressedThisFrame ? 4 : k.digit5Key.wasPressedThisFrame ? 5 : k.digit6Key.wasPressedThisFrame ? 6 : k.digit7Key.wasPressedThisFrame ? 7 : k.digit8Key.wasPressedThisFrame ? 8 : k.digit9Key.wasPressedThisFrame ? 9 : k.digit0Key.wasPressedThisFrame ? 10 : k.oKey.wasPressedThisFrame ? 11 : k.pKey.wasPressedThisFrame ? 12 : k.nKey.wasPressedThisFrame ? 13 : k.mKey.wasPressedThisFrame ? 14 : k.tKey.wasPressedThisFrame ? 15 : 0;
        }
#else
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) d++;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) d--;
        jump = Input.GetKeyDown(KeyCode.Space); dashKey = Input.GetKeyDown(KeyCode.LeftShift); slow = Input.GetKeyDown(KeyCode.Tab); holdKey = Input.GetKey(KeyCode.Alpha6) || Input.GetKey(KeyCode.Alpha3);
        hit = Input.GetKeyDown(KeyCode.J); up = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow); if (Input.GetKeyDown(KeyCode.U)) hit = up = true;
        for (int i = 1; i <= 9; i++) if (Input.GetKeyDown(KeyCode.Alpha0 + i)) key = i;
        if (Input.GetKeyDown(KeyCode.Alpha0)) key = 10; if (Input.GetKeyDown(KeyCode.O)) key = 11; if (Input.GetKeyDown(KeyCode.P)) key = 12; if (Input.GetKeyDown(KeyCode.N)) key = 13; if (Input.GetKeyDown(KeyCode.M)) key = 14; if (Input.GetKeyDown(KeyCode.T)) key = 15;
#endif
        if (slow) Time.timeScale = Time.timeScale < 1f ? 1f : 0.2f;
        Step(Time.deltaTime, d, jump, dashKey, hit, up, key, holdKey);
        if (followCamera != null) { Vector3 c = followCamera.position; c.x = Mathf.Lerp(c.x, transform.position.x, 1f - Mathf.Exp(-6f * Time.deltaTime)); followCamera.position = c; }
    }

    void Step(float dt, int d, bool jump, bool dashKey, bool hit, bool up, int key, bool holdKey)
    {
        if (dt <= 0f || !Ready()) return;
        if (!started) { started = true; x = transform.position.x; y = floorY; GroundHeight = p => floorY; }
        if (hit) { wanted = up ? "U" : "A"; buffer = 0.345f; } else buffer = Mathf.Max(0f, buffer - dt);
        if (IsLandingHard) { d = 0; jump = dashKey = false; }

        // everything that is not an attack
        bool free = attack == "" && dash <= 0f && !IsAttacking && !IsDown && !hurt;
        if (key >= 9 && key <= 12) { attack = ""; dash = 0f; Hit(key == 10 || key == 12, key >= 11); }
        else if (key == 13) { attack = ""; dash = 0f; if (IsDown && !IsDead) GetUp(); else KnockDown(); }
        else if (key == 14) { attack = ""; dash = 0f; if (IsDead) Respawn(); else Die(); }
        else if (key == 15 && free) { y = floorY + 8f; vy = 0f; air = true; }
        else if (free && !air && key == 1) Go(State.LookAround, "Idle_Scan");
        else if (free && !air && key == 2) Go(State.CheckArms, "Idle_SelfCheck");
        else if (free && key == 3) { if (d != 0) face = d; StartPowerSurge(face); }
        else if (free && key == 4) ThrowSpike(face);
        else if (free && key == 5) CatchSpike(face);
        else if (free && !air && key == 6) StartCut(face);
        else if (free && !air && key == 7) PlayMove("ChargedFists", face);
        else if (free && air && key == 8) { GrabWall(face); wall = true; }
        if (surging && !holdKey) ReleasePowerSurge();
        if (Clip == "CutThrough_Hold" && !holdKey) ReleaseCut();
        if (wall && jump && coil <= 0f) { WallJump(face); coil = 0.20f; }

        // a dash ends an attack at any moment, a jump its wind-up and its recovery
        bool move = IsAttacking && attack == "";
        if ((jump || dashKey) && !air && !IsDown && (attack != "" || move) && (dashKey || attack == "" || attackTime < Moves[attack].x || attackTime >= Moves[attack].x + Moves[attack].y)) { StopAttack(); attack = ""; move = false; }
        else if (attack != "" || IsDown) jump = false;

        attackTime += dt; bool isNew = false; hold = air ? Mathf.Max(0f, hold - dt) : 0f;
        if (attack != "")
        {
            Vector4 m = Moves[attack]; float total = m.x + m.y + m.z, opens = attack == "Launcher" ? m.x + m.y + launchTime : SparkPoseBlender.NextAfter(attack, out float next) ? m.x + m.y + next : 99f; string then = buffer > 0f ? NextHit(attack, wanted == "U") : "";
            if (!IsAttacking && attack != "Launcher" && attackTime < total - 0.02f) attack = "";
            else if (then != "" && attackTime >= opens) { if (d != 0) face = d; StartHit(then); isNew = true; }
            else if (attackTime >= total) { if (attack == "Air_4") spent = true; else if (attack.StartsWith("Air_")) { hold = holdTime; held = attack; } attack = ""; StopAttack(); }
        }
        else if (buffer > 0f && !move && dash <= 0f && !IsDown && !hurt && !IsLandingHard) { string then = NextHit(hold > 0f ? held : "", wanted == "U"); if (then != "") { if (d != 0) face = d; StartHit(then); isNew = true; } }
        bool stuck = attack != "" || IsAttacking || IsDown || hurt && clock < (Clip.StartsWith("Hit_Light") ? LightHitOver : Clip == "GetUp" ? UpAgain : HeavyHitOver);

        // for a moment after he changed direction his body still faces the old way: a dash goes backwards if it goes against that
        sinceTurn += dt;
        if (!stuck && dash <= 0f && d != 0 && d != face) { ranFast = !air && vx * face > 2f; sinceTurn = air ? 9f : 0f; face = d; }
        if (dashKey && air && !airDashed && !wall && !stuck && dash <= 0f) { airDashed = true; if (d != 0) face = d; dashWay = face; back = false; dash = 0.20f; Dash(); }
        else if (dashKey && !air && dash <= 0f && !IsDown && !hurt)
        {
            dashWay = d != 0 ? d : face; int body = ranFast && sinceTurn <= 0.28f ? -face : face; dash = 0.20f;
            back = dashWay == -body; face = back ? body : dashWay; if (back) DashBack(face); else Dash(); sinceTurn = 9f;
        }

        if (dash > 0f) { vx = dashWay * dashSpeed; dash -= dt; if (dash <= 1e-5f) { dash = 0f; vx = dashWay * runSpeed; } }
        else if (airDash > 0f) { airDash -= dt; vx = airDash > 0.30f ? 0f : face * airDashSpeed; vy = 0f; }
        else if (wall) { vx = 0f; if (coil > 0f) { coil -= dt; if (coil <= 0f) { wall = false; vx = face * 7f; vy = jumpVelocity; } } }
        else if (attack != "" && !air) { Vector4 m = Moves[attack]; vx = attackTime < m.x ? face * m.w / m.x : 0f; }
        else if (stuck) vx = air ? Mathf.MoveTowards(vx, 0f, 40f * dt) : 0f;
        else vx = Mathf.MoveTowards(vx, d * runSpeed, (air ? (d == 0 ? 40f : gasInAir) : d == 0 ? stopOnGround : d * vx < 0f ? turnOnGround : gasOnGround) * dt);
        if (IsLandingHard) vx = 0f;
        x += vx * dt;

        float rises = attack == "Launcher" ? attackTime - Moves[attack].x - 0.06f : -1f;
        if (rises >= 0f && !air) { air = true; launchFrom = y; vy = 0f; }
        if (jump && !air && !stuck) { vy = jumpVelocity; air = true; dash = 0f; }
        if (air)
        {
            if (airDash > 0f || dash > 0f) vy = 0f;
            else if (wall) { vy = -1f; y += vy * dt; }
            else if (rises >= 0f && rises < launchTime) { float q = 1f - rises / launchTime; vy = 0f; y = Mathf.Max(y, launchFrom + launchHeight * (1f - q * q)); }
            else if (hold > 0f || rises >= launchTime && rises < launchTime + 0.45f || attack.StartsWith("Air_") && !(attack == "Air_4" && attackTime > Moves[attack].x + Moves[attack].y)) vy = 0f;
            else { vy = Mathf.Max(-18f, vy - gravity * (vy < 0f ? fallGravity : 1f) * dt); y += vy * dt; }
            if (y <= floorY) { y = floorY; vy = 0f; air = airDashed = wall = spent = false; airDash = 0f; if (attack.StartsWith("Air_") || attack == "Launcher") attack = ""; if (Clip.StartsWith("Wall") || Clip == "AirDash") StopAttack(); }
        }
        if (Clip == "AirDash" && airDash <= 0f && d != 0) StopAttack();
        transform.position = new Vector3(x, y, transform.position.z);
        SetMotion(stuck && !isNew ? 0 : d, new Vector2(vx, vy), !air);
    }
}
