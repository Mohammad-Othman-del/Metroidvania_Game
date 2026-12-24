using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays Spark's clips and blends between them. It does not move Spark: your movement code does.
///
/// Call this once per frame, in Update, after you have worked out the velocity:
///     spark.SetMotion(direction, velocity, grounded);
/// and this on the frame a ground dash starts:
///     spark.Dash();
///
/// direction: what the player is pressing, -1 left, 0 nothing, 1 right.
/// Spark turns by himself, so do not rotate or flip this object in your own code.
/// Expects a side-on camera that looks along +Z, with right on screen = +X.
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
        Attack
    }

    [Tooltip("Upward speed at the start of your jump, in m/s. Used to choose between the rise, apex and fall poses.")]
    [SerializeField] float jumpSpeed = 12.6f;
    [Tooltip("How long your ground dash lasts, in seconds. The Dash pose holds for this long.")]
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

    // Facts about the clips. Change these only if the clips change.
    const float RunClipSpeed = 4.9f;      // ground speed at which the feet do not slide
    const float RunLength = 0.60f;
    const float RunStartLength = 0.30f, RunStartJoinsRunAt = 0.240f;
    const float RunStopLength = 0.50f;
    const float TurnClipLength = 22f / 60f, TurnLength = 0.36f, TurnBegins = 0.05f, TurnTakes = 0.23f;
    const float TurnLeftJoinsRunAt = 0.270f, TurnRightJoinsRunAt = 0.570f;
    const float TakeoffLength = 0.18f, LandLength = 0.44f, DashEndLength = 0.32f;
    const float LookAroundLength = 4.0f, CheckArmsLength = 5.4f;
    const float ToeHeight = 0.0412f, ClawHeight = 0.0434f;      // height of these joints when the foot is flat on the floor
    const float FaceRight = 90f, FaceLeft = 270f;      // 180 between them looks at the camera

    static readonly int VelocityYId = Animator.StringToHash("VelocityY");
    static readonly int RunRateId = Animator.StringToHash("RunRate");
    static readonly int IdleId = Animator.StringToHash("Idle");
    static readonly int LookAroundId = Animator.StringToHash("Idle_LookAround");
    static readonly int CheckArmsId = Animator.StringToHash("Idle_CheckArms");
    static readonly int RunStartId = Animator.StringToHash("Run_Start");
    static readonly int RunId = Animator.StringToHash("Run");
    static readonly int RunStopId = Animator.StringToHash("Run_Stop");
    static readonly int RunStopMirrorId = Animator.StringToHash("Run_Stop_Mirror");
    static readonly int TurnLeftId = Animator.StringToHash("Turn_RightToLeft");
    static readonly int TurnRightId = Animator.StringToHash("Turn_LeftToRight");
    static readonly int TakeoffId = Animator.StringToHash("Jump_Takeoff");
    static readonly int AirborneId = Animator.StringToHash("Airborne");
    static readonly int LandId = Animator.StringToHash("Land");
    static readonly int DashId = Animator.StringToHash("Dash");
    static readonly int DashEndId = Animator.StringToHash("Dash_End");

    Animator animator;
    Renderer arc;
    Transform hips;
    readonly List<Transform> toes = new List<Transform>();
    readonly List<Transform> claws = new List<Transform>();
    float clock;            // seconds since the current state started
    float airTime;
    float idleWait;
    bool dashRequested;
    bool lookedLast;
    float yaw = FaceRight, yawFrom = FaceRight, yawTo = FaceRight, yawClock, yawDelay, yawLength = 0.01f;
    bool attacking;         // an attack clip is playing: the movement states wait
    float attackLength;
    float standingTime;     // seconds spent standing still
    float idleTurn;         // 0 = side-on, 1 = turned towards the camera by idleTurnAngle
    const float FaceCamera = 180f;

    public State Current { get; private set; }
    /// <summary>1 when Spark faces right, -1 when he faces left.</summary>
    public int Facing { get; private set; } = 1;

    void Awake()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (r.name == "Arc_Mesh") arc = r;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Hips") hips = t;
            else if (t.name.StartsWith("Toe_")) toes.Add(t);
            else if (t.name.StartsWith("Claw_")) claws.Add(t);
        }
        SetPower(false);
        NewIdleWait();
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>Shows or hides the electric arc on the cutter.</summary>
    public void SetPower(bool on)
    {
        if (arc != null) arc.enabled = on;
    }

    /// <summary>Call on the frame a ground dash starts. It is ignored in the air.</summary>
    public void Dash()
    {
        dashRequested = true;
    }

    /// <summary>Turns Spark at once, for example when he spawns or changes room.</summary>
    public void SnapFacing(int direction)
    {
        Facing = direction < 0 ? -1 : 1;
        yaw = yawFrom = yawTo = Facing > 0 ? FaceRight : FaceLeft;
        transform.localRotation = Quaternion.Euler(0f, yaw + (FaceCamera - yaw) * (idleTurnAngle / 90f) * idleTurn, 0f);
    }

    /// <summary>
    /// Plays an attack clip (a state with this name in Spark_Animator), sped up or slowed down so it lasts
    /// exactly <paramref name="duration"/> seconds (the attack's startup + active + recovery). A duration of 0
    /// loops the clip at its own speed until the next call (the air slam's falling loop). While it plays,
    /// the run, jump and fall poses don't take over. Returns false if there is no such clip yet: the game
    /// then shows its placeholder instead, and the movement clips carry on.
    /// </summary>
    public bool PlayAttack(string clipName, float duration)
    {
        if (animator == null || string.IsNullOrEmpty(clipName))
            return false;
        int hash = Animator.StringToHash(clipName);
        if (!animator.HasState(0, hash))
            return false;

        float length = ClipLength(clipName);
        bool loop = duration <= 0f;
        animator.speed = !loop && length > 0f ? length / duration : 1f;
        attacking = true;
        attackLength = loop ? float.PositiveInfinity : duration;
        Current = State.Attack;
        clock = 0f;
        animator.CrossFadeInFixedTime(hash, 0.04f, 0, 0f);
        return true;
    }

    /// <summary>The attack was cut short (dodge, hit, landing): back to the movement clips.</summary>
    public void StopAttack()
    {
        if (!attacking)
            return;
        attacking = false;
        animator.speed = 1f;
        NewIdleWait();
        Play(State.Idle, IdleId, 0.12f); // the next SetMotion moves on to run or air if needed
    }

    public bool IsAttacking => attacking;

    float ClipLength(string clipName)
    {
        RuntimeAnimatorController controller = animator.runtimeAnimatorController;
        if (controller == null)
            return 0f;
        foreach (AnimationClip clip in controller.animationClips)
            if (clip != null && clip.name == clipName)
                return clip.length;
        return 0f;
    }

    public void SetMotion(float direction, Vector2 velocity, bool grounded)
    {
        float dt = Time.deltaTime;
        clock += dt;
        airTime = grounded ? 0f : airTime + dt;

        if (attacking)
        {
            // The attack clip owns the pose until it ends; facing changes wait too.
            animator.SetFloat(VelocityYId, Mathf.Clamp(velocity.y / jumpSpeed, -1f, 1f), 0.05f, dt);
            if (clock < attackLength)
                return;
            attacking = false;
            animator.speed = 1f;
            NewIdleWait();
            if (!grounded)
                Play(State.Airborne, AirborneId, 0.12f);
            else if (Mathf.Abs(direction) > 0.1f)
                Play(State.Run, RunId, 0.12f);
            else
                Play(State.Idle, IdleId, 0.15f);
            return;
        }

        int press = direction > 0.1f ? 1 : direction < -0.1f ? -1 : 0;
        float speed = Mathf.Abs(velocity.x);
        bool fast = speed > 0.4f * RunClipSpeed;

        if (press != 0 && press != Facing && Current != State.Dash)
            ChangeFacing(press, fast && velocity.x * Facing > 0f, grounded);

        if (dashRequested && grounded)
            Play(State.Dash, DashId, 0.04f);
        dashRequested = false;

        if (Current == State.Dash) DashState(press, grounded);
        else if (!grounded) AirStates(velocity.y);
        else if (InAir) { if (velocity.y <= 0.1f) Touchdown(press); }
        else GroundStates(press, fast);

        animator.SetFloat(VelocityYId, Mathf.Clamp(velocity.y / jumpSpeed, -1f, 1f), 0.05f, dt);
        animator.SetFloat(RunRateId, Mathf.Clamp(speed / RunClipSpeed, 0.5f, 1.6f), 0.08f, dt);
    }

    // Runs after the Animator has posed the bones for this frame.
    void LateUpdate()
    {
        TurnBody();
        KeepFeetAboveFloor();
    }

    bool InAir => Current == State.Takeoff || Current == State.Airborne;

    // ------------------------------------------------------------------ states

    void DashState(int press, bool grounded)
    {
        if (clock < dashTime) return;
        if (!grounded) Play(State.Airborne, AirborneId, 0.12f);
        else if (press != 0) Play(State.Run, RunId, 0.12f, 0.02f);
        else Play(State.DashEnd, DashEndId, 0.05f);
    }

    void AirStates(float velocityY)
    {
        if (!InAir)
        {
            if (velocityY > 0.5f) Play(State.Takeoff, TakeoffId, 0.05f);
            else if (airTime > 0.06f) Play(State.Airborne, AirborneId, 0.16f);      // ran off a ledge
        }
        else if (Current == State.Takeoff && clock > TakeoffLength - 0.06f)
            Play(State.Airborne, AirborneId, 0.10f);
    }

    void Touchdown(int press)
    {
        if (press != 0) Play(State.Run, RunId, 0.10f, 0.02f);
        else Play(State.Land, LandId, 0.05f);
    }

    void GroundStates(int press, bool fast)
    {
        switch (Current)
        {
            case State.RunStart:
                if (press == 0) StopRunning(fast);
                else if (clock > RunStartLength - 0.05f) Play(State.Run, RunId, 0.05f, RunStartJoinsRunAt - 0.05f);
                break;

            case State.Turn:
                if (clock < TurnLength - 0.05f) break;       // always finish the turn
                if (press == 0) StopRunning(fast);
                else Play(State.Run, RunId, 0.05f, (Facing < 0 ? TurnLeftJoinsRunAt : TurnRightJoinsRunAt) - 0.05f);
                break;

            case State.Run:
                if (press == 0) StopRunning(fast);
                break;

            default:                                          // standing, or coming to a stop
                if (press != 0)
                {
                    if (Current == State.RunStop && fast) Play(State.Run, RunId, 0.12f);
                    else Play(State.RunStart, RunStartId, 0.08f);
                }
                else if (Current == State.Idle)
                {
                    if (clock > idleWait) Fidget();
                }
                else if (clock > LengthOf(Current) - 0.20f)
                {
                    NewIdleWait();
                    Play(State.Idle, IdleId, 0.20f);
                }
                break;
        }
    }

    void StopRunning(bool fast)
    {
        NewIdleWait();
        if (!fast)
        {
            Play(State.Idle, IdleId, 0.18f);
            return;
        }
        // There are two stops, one for each foot. Pick the one that fits the leg he has in front.
        float stride = Stride();
        Play(State.RunStop, stride > 0.06f && stride < 0.56f ? RunStopMirrorId : RunStopId, 0.08f);
    }

    /// <summary>Where he is in the run cycle, 0 to 1. The left foot lands at 0, the right foot at 0.5.</summary>
    float Stride()
    {
        float seconds = RunStartJoinsRunAt;
        if (Current == State.Turn) seconds = Facing < 0 ? TurnLeftJoinsRunAt : TurnRightJoinsRunAt;
        if (Current == State.Run) seconds = ClipPosition(RunId, 0f) * RunLength;
        return Mathf.Repeat(seconds / RunLength, 1f);
    }

    /// <summary>How far the Animator is through a state: 0 at the start, 1 at the end, above 1 after a loop.</summary>
    float ClipPosition(int state, float otherwise)
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        return info.shortNameHash == state ? info.normalizedTime : otherwise;
    }

    void Fidget()
    {
        lookedLast = !lookedLast;
        if (lookedLast) Play(State.LookAround, LookAroundId, 0.30f);
        else Play(State.CheckArms, CheckArmsId, 0.30f);
    }

    void NewIdleWait()
    {
        idleWait = Random.Range(idleWaitMin, idleWaitMax);
    }

    static float LengthOf(State state)
    {
        switch (state)
        {
            case State.LookAround: return LookAroundLength;
            case State.CheckArms: return CheckArmsLength;
            case State.RunStop: return RunStopLength;
            case State.Land: return LandLength;
            case State.DashEnd: return DashEndLength;
            default: return 0.20f;
        }
    }

    void Play(State state, int clip, float fade, float startAt = 0f)
    {
        Current = state;
        clock = 0f;
        animator.CrossFadeInFixedTime(clip, fade, 0, startAt);
    }

    // ------------------------------------------------------------------ facing

    void ChangeFacing(int direction, bool runningTheOtherWay, bool grounded)
    {
        Facing = direction;
        yawFrom = yaw;
        yawTo = direction > 0 ? FaceRight : FaceLeft;
        yawClock = 0f;

        bool running = Current == State.Run || Current == State.Turn || Current == State.RunStart || Current == State.RunStop;
        if (grounded && running && runningTheOtherWay)
        {
            Play(State.Turn, direction < 0 ? TurnLeftId : TurnRightId, 0.06f);
            yawDelay = TurnBegins;                             // the same curve the feet were animated to
            yawLength = TurnTakes;
        }
        else
        {
            if (Current == State.Turn) Play(State.Run, RunId, 0.12f);      // changed his mind halfway round
            yawDelay = 0f;
            yawLength = 0.20f;
        }
    }

    void TurnBody()
    {
        if (Current == State.Turn)      // stay in step with the clip, so the planted foot does not slide
            yawClock = ClipPosition(Facing < 0 ? TurnLeftId : TurnRightId, clock / TurnClipLength) * TurnClipLength;
        else yawClock += Time.deltaTime;

        float t = Mathf.Clamp01((yawClock - yawDelay) / yawLength);
        yaw = Mathf.Lerp(yawFrom, yawTo, t * t * (3f - 2f * t));
        transform.localRotation = Quaternion.Euler(0f, yaw + IdleTurnOffset(), 0f);
    }

    /// <summary>
    /// Standing still, Spark turns part of the way towards the camera; moving, he is side-on again.
    /// Leans the yaw towards 180 (facing the camera), so it stays smooth even in the middle of a turn.
    /// </summary>
    float IdleTurnOffset()
    {
        bool standing = Current == State.Idle || Current == State.LookAround || Current == State.CheckArms;
        standingTime = standing ? standingTime + Time.deltaTime : 0f;

        bool turned = standing && standingTime >= idleTurnDelay;
        idleTurn = Mathf.MoveTowards(idleTurn, turned ? 1f : 0f, Time.deltaTime / (turned ? idleTurnTime : 0.12f));

        float eased = idleTurn * idleTurn * (3f - 2f * idleTurn);
        return (FaceCamera - yaw) * (idleTurnAngle / 90f) * eased;
    }

    // ------------------------------------------------------------------ feet

    /// <summary>Halfway through a blend a foot can dip a few centimetres. Lift the body by that much.</summary>
    void KeepFeetAboveFloor()
    {
        if (InAir || hips == null) return;
        float lowest = 0f;
        float scale = transform.lossyScale.y;
        foreach (Transform t in toes) lowest = Mathf.Min(lowest, t.position.y - transform.position.y - ToeHeight * scale);
        foreach (Transform t in claws) lowest = Mathf.Min(lowest, t.position.y - transform.position.y - ClawHeight * scale);
        if (lowest < 0f) hips.position += new Vector3(0f, -lowest, 0f);
    }
}
