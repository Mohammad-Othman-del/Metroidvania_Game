using System;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Whoever is holding an enemy up with air hits (a player). While the hold is decided on this machine, the
    /// enemy stays up exactly as long as its holder does, so the two always come down together.
    /// </summary>
    public interface IAirHolder
    {
        /// <summary>Is this holder's hold decided on this machine (my character, offline or online)?</summary>
        bool ControlsHoldHere { get; }

        /// <summary>Is the holder still being held up by its combo right now?</summary>
        bool IsHoldingInAir { get; }

        /// <summary>Online: the host refused the launch or hold this holder predicted. Stop holding and fall.</summary>
        void OnHoldRejected();
    }

    /// <summary>What a combo hit asks an enemy's body to do (sent to the host online).</summary>
    public enum AirAction : byte { Launch, Hold, KnockAway, Slam, Pin }

    /// <summary>
    /// Lets bodies ask the host without depending on the network code (like GateNetwork for gates).
    /// The network layer sets <see cref="SendToHost"/> while a session runs; offline it is null.
    /// </summary>
    public static class AirborneNetwork
    {
        /// <summary>
        /// Sends a predicted action to the host. Returns a request id (≥ 0), or -1 if this body isn't networked
        /// here (then the client doesn't predict it at all).
        /// </summary>
        public static Func<AirborneBody, AirAction, Vector4, GameObject, int> SendToHost;
    }

    /// <summary>
    /// What player combos can do to an enemy's body: launch it, hold it in the air, knock it away, and slam it
    /// down. It moves the enemy through its own <see cref="CharacterMotor"/>, so it stays on the gameplay plane
    /// and never passes through walls, floors or ceilings. While it is not <see cref="AirState.None"/>, the
    /// enemy's own AI waits and it can't attack (the walker checks <see cref="IsBusy"/>).
    ///
    /// "Can be launched" is the enemy-data flag from the combo spec: on for the training dummy, walkers and
    /// other light enemies; off for bosses, side bosses, turrets, wall/ceiling enemies and heavy enemies,
    /// which still take damage from every attack but never move. Flying enemies are held by air lights and
    /// dropped by the slam.
    ///
    /// Online the host owns it (position through NetworkTransform, state through NetworkAirborneBody). On the
    /// attacking client, a launch, hold, knock-away or slam shows at once (predicted here, the same simulation)
    /// while the request goes to the host; when the enemy settles it blends to the host's position. If the
    /// host refuses, it blends back straight away and the attacker is told to fall.
    /// </summary>
    [RequireComponent(typeof(CharacterMotor), typeof(Health))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)] // before players, so their hits see the predicted position
    public class AirborneBody : MonoBehaviour
    {
        // Keep new states at the end: the number is what gets sent over the network.
        public enum AirState : byte { None, Launched, Held, Slammed, Recover }

        const float MaxStep = 1f / 30f;
        const float AirDrag = 6f;              // m/s² that slows sideways drift in the air
        const float BlendTime = 0.3f;          // seconds to blend from the predicted to the host's position
        const float HostAnswerTimeout = 1f;    // no answer from the host this long: treat as refused

        [Tooltip("Enemy data: can combos launch, hold and slam it? Off for bosses, turrets, wall/ceiling and heavy enemies.")]
        [SerializeField] bool canBeLaunched = true;
        [Tooltip("Flies by itself: no gravity once released. Air lights hold it, the slam drops it.")]
        [SerializeField] bool flying;
        [Tooltip("Shared combo values (max air time, re-launch cooldown, slam stun).")]
        [SerializeField] CombatTuning tuning;
        [SerializeField, Min(0f)] float gravity = 35f;
        [SerializeField, Min(0f)] float maxFallSpeed = 25f;
        [Tooltip("Seconds lying on the ground after falling from a launch before it acts again.")]
        [SerializeField, Min(0f)] float recoverTime = 0.4f;

        CharacterMotor motor;
        Health health;
        Vector2 velocity;
        Vector2 riseVelocity;
        float riseUntil;
        float heldUntil;
        float airSince;
        float recoverUntil;
        float relaunchAllowedAt;
        float slamSpeed;
        IAirHolder holder;

        // Client prediction (online, on the attacker's machine only).
        bool predicting;
        bool blendingOut;
        float predictionWeight;
        Vector3 predictedPosition;
        int awaitingRequest = -1;
        float awaitingSince;

        public AirState State { get; private set; }

        /// <summary>Online clients: the host's state, as synced (null offline and on the host).</summary>
        public AirState? HostState { get; set; }

        /// <summary>A combo has it: its own AI waits and it can't attack.</summary>
        public bool IsBusy => State != AirState.None;

        public bool CanBeLaunched => canBeLaunched;

        /// <summary>Set from the enemy's data when it appears.</summary>
        public void SetLaunchRules(bool launchable, bool flies)
        {
            canBeLaunched = launchable;
            flying = flies;
        }

        public bool IsFlying => flying;

        /// <summary>This client is showing its own prediction instead of the host's position.</summary>
        public bool IsPredicting => predicting;

        /// <summary>Free, alive, launchable, and not within the re-launch cooldown.</summary>
        public bool CanLaunch => canBeLaunched && State == AirState.None && !health.IsDead && Time.time >= relaunchAllowedAt;

        /// <summary>Seconds it has been up since the launch (or since an air light caught it).</summary>
        public float AirTime => State is AirState.Launched or AirState.Held ? Time.time - airSince : 0f;

        public Vector2 Velocity => velocity;

        /// <summary>(previous, next) whenever the state changes.</summary>
        public event Action<AirState, AirState> StateChanged;

        float MaxAirTime => tuning != null ? tuning.enemyMaxAirTime : 4f;

        void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            health = GetComponent<Health>();
        }

        // ------------------------------------------------------------------ what combos do

        /// <summary>
        /// The launcher hit: rises <paramref name="height"/> metres over <paramref name="riseTime"/>, moving sideways to
        /// <paramref name="sideX"/> (hitting distance from the attacker), then hangs while <paramref name="by"/> is
        /// held up (or <paramref name="hangTime"/> when that isn't known here). Returns false if it can't be launched
        /// (the attacker then stays on the ground).
        /// </summary>
        public bool Launch(float height, float riseTime, float sideX, float hangTime, IAirHolder by = null) =>
            Request(AirAction.Launch, new Vector4(height, riseTime, sideX, hangTime), by, null);

        /// <summary>
        /// An air light hit it: it stops falling as long as <paramref name="by"/> is held up by its combo (or, when
        /// that isn't known here, for <paramref name="seconds"/>, the attacker's combo window). Only bodies already
        /// in the air (or flying) are held, and never past the max air time.
        /// </summary>
        public void Hold(float seconds, IAirHolder by = null) => Request(AirAction.Hold, new Vector4(seconds, 0f, 0f, 0f), by, null);

        /// <summary>The air finisher: knocked away and falls. On the ground it is just a normal hit.</summary>
        public void KnockAway(Vector2 direction, float speed, float up, GameObject attacker = null) =>
            Request(AirAction.KnockAway, new Vector4(direction.x, speed, up, 0f), null, attacker);

        /// <summary>The air slam hit it: carried straight down at the slam's speed, then stunned on the ground.</summary>
        public bool Slam(float speed, GameObject attacker = null) => Request(AirAction.Slam, new Vector4(speed, 0f, 0f, 0f), null, attacker);

        /// <summary>Spark's thrown spike hit it: pinned in place (ground or air) for <paramref name="seconds"/>, then free again.</summary>
        public bool Pin(float seconds, GameObject attacker = null) => Request(AirAction.Pin, new Vector4(seconds, 0f, 0f, 0f), null, attacker);

        /// <summary>
        /// Host or offline: apply it. Online client: predict it here and ask the host (which may refuse).
        /// <paramref name="attacker"/> (or the holder) is who asked, so the host can check their combo.
        /// </summary>
        bool Request(AirAction action, Vector4 values, IAirHolder by, GameObject attacker)
        {
            if (DamageSystem.IsAuthority)
                return Apply(action, values, by);

            if (AirborneNetwork.SendToHost == null)
                return false;

            // Start from what the host shows (e.g. joining a partner's air combo), then predict.
            if (!predicting || blendingOut)
            {
                predictedPosition = transform.position;
                AirState shown = HostState ?? AirState.None;
                if (shown != State)
                {
                    State = shown;
                    airSince = Time.time;
                    velocity = Vector2.zero;
                    heldUntil = shown == AirState.Held ? Time.time + 0.5f : 0f;
                }
            }
            else
                transform.position = predictedPosition;

            if (!Apply(action, values, by))
                return false;

            GameObject source = attacker != null ? attacker : by is Component c ? c.gameObject : null;
            int request = AirborneNetwork.SendToHost(this, action, values, source);
            if (request < 0)
            {
                Enter(AirState.None); // not networked here: don't predict what the host won't hear about
                return false;
            }
            predicting = true;
            blendingOut = false;
            predictionWeight = 1f;
            predictedPosition = transform.position;
            awaitingRequest = request;
            awaitingSince = Time.time;
            return true;
        }

        /// <summary>Host: a client asked for this (already checked by the network layer). Returns whether it was applied.</summary>
        public bool ApplyFromNetwork(AirAction action, Vector4 values, IAirHolder by) => Apply(action, values, by);

        /// <summary>Client: the host answered request <paramref name="request"/>.</summary>
        public void OnHostAnswer(int request, bool accepted)
        {
            if (!accepted)
                RejectPrediction();
            else if (request == awaitingRequest)
                awaitingRequest = -1;
        }

        bool Apply(AirAction action, Vector4 v, IAirHolder by)
        {
            if (health.IsDead)
                return false;
            switch (action)
            {
                case AirAction.Launch:
                {
                    if (!CanLaunch)
                        return false;
                    float riseTime = Mathf.Max(v.y, 0.05f);
                    airSince = Time.time;
                    riseVelocity = new Vector2((v.z - transform.position.x) / riseTime, v.x / riseTime);
                    riseUntil = Time.time + riseTime;
                    heldUntil = riseUntil + v.w;
                    holder = by;
                    velocity = riseVelocity;
                    motor.Unground();
                    Enter(AirState.Launched);
                    return true;
                }

                case AirAction.Hold:
                    if (!canBeLaunched && !flying)
                        return false;
                    if (State is AirState.Slammed or AirState.Recover)
                        return false;
                    if (State == AirState.None)
                    {
                        if (!flying)
                            return false; // on the ground: a normal hit
                        airSince = Time.time;
                    }
                    if (Time.time - airSince >= MaxAirTime)
                        return false; // up too long: it falls
                    riseUntil = 0f;
                    heldUntil = Mathf.Max(heldUntil, Time.time + v.x);
                    holder = by;
                    velocity = Vector2.zero;
                    Enter(AirState.Held);
                    return true;

                case AirAction.KnockAway:
                    if (!canBeLaunched || State is AirState.None or AirState.Recover or AirState.Slammed)
                        return false;
                    riseUntil = 0f;
                    heldUntil = 0f;
                    holder = null;
                    velocity = new Vector2((v.x >= 0f ? 1f : -1f) * v.y, v.z);
                    Enter(AirState.Launched);
                    return true;

                case AirAction.Pin:
                    if ((!canBeLaunched && !flying) || State is AirState.Slammed or AirState.Recover)
                        return false;
                    if (State == AirState.None)
                        airSince = Time.time;
                    riseUntil = 0f;
                    heldUntil = Mathf.Max(heldUntil, Time.time + v.x);
                    holder = null;
                    velocity = Vector2.zero;
                    Enter(AirState.Held);
                    return true;

                case AirAction.Slam:
                    if ((!canBeLaunched && !flying) || State == AirState.Recover)
                        return false;
                    slamSpeed = v.x;
                    riseUntil = 0f;
                    heldUntil = 0f;
                    holder = null;
                    velocity = new Vector2(0f, -slamSpeed);
                    motor.Unground();
                    Enter(AirState.Slammed);
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ simulation

        void Update()
        {
            bool authority = DamageSystem.IsAuthority;
            if (!authority && (!predicting || blendingOut))
                return; // clients show the host's body (or are blending back to it in LateUpdate)
            if (!authority)
            {
                if (awaitingRequest >= 0 && Time.time - awaitingSince > HostAnswerTimeout)
                {
                    RejectPrediction();
                    return;
                }
                transform.position = predictedPosition; // the network moved it to the host's view; carry on from ours
            }

            if (State != AirState.None)
                Simulate();

            if (!authority)
            {
                predictedPosition = transform.position;
                if (State == AirState.None)
                    blendingOut = true; // settled: hand over to the host's position
            }
        }

        void Simulate()
        {
            float dt = Mathf.Min(Time.deltaTime, MaxStep);
            if (dt <= 0f)
                return;
            if (health.IsDead)
            {
                velocity = Vector2.zero;
                Enter(AirState.None);
                return;
            }

            float now = Time.time;
            bool upTooLong = now - airSince >= MaxAirTime;
            switch (State)
            {
                case AirState.Launched:
                {
                    bool rising = now < riseUntil;
                    if (rising)
                        velocity = riseVelocity;
                    else if (StillHeld(now) && !upTooLong)
                    {
                        velocity = Vector2.zero;
                        Enter(AirState.Held); // at the top: hangs for the combo window
                        break;
                    }
                    else
                    {
                        velocity.x = Mathf.MoveTowards(velocity.x, 0f, AirDrag * dt);
                        velocity.y = flying ? 0f : Mathf.Max(velocity.y - gravity * dt, -maxFallSpeed);
                    }

                    velocity = motor.Move(velocity, dt);
                    if (flying && !rising)
                        Enter(AirState.None); // flies on by itself again
                    else if (!rising && motor.IsGrounded && velocity.y <= 0f)
                        Land(recoverTime);
                    break;
                }

                case AirState.Held:
                    velocity = Vector2.zero;
                    if (!StillHeld(now) || upTooLong)
                    {
                        // Pinned on the ground: simply free again. In the air: the window ran out, it falls.
                        if (flying || motor.IsGrounded)
                            Enter(AirState.None);
                        else
                            Enter(AirState.Launched);
                    }
                    break;

                case AirState.Slammed:
                    velocity = motor.Move(new Vector2(0f, -slamSpeed), dt);
                    if (motor.IsGrounded)
                        Land(tuning != null ? tuning.slamStunTime : 0.6f);
                    break;

                case AirState.Recover:
                    if (!motor.IsGrounded)
                        velocity = motor.Move(new Vector2(0f, Mathf.Max(velocity.y - gravity * dt, -maxFallSpeed)), dt);
                    else
                        velocity = Vector2.zero;
                    if (now >= recoverUntil)
                    {
                        relaunchAllowedAt = now + (tuning != null ? tuning.relaunchCooldown : 0.5f);
                        Enter(AirState.None);
                    }
                    break;
            }
        }

        // NetworkTransform puts the host's position in place just before this; show the prediction on top,
        // blending back to the host's position once the prediction is over.
        void LateUpdate()
        {
            if (!predicting || DamageSystem.IsAuthority)
                return;
            if (blendingOut)
            {
                predictionWeight = Mathf.MoveTowards(predictionWeight, 0f, Time.deltaTime / BlendTime);
                if (predictionWeight <= 0f)
                {
                    predicting = false;
                    blendingOut = false;
                    return; // fully on the host's position
                }
            }
            transform.position = Vector3.Lerp(transform.position, predictedPosition, predictionWeight);
        }

        /// <summary>The host refused (or never answered): blend back to its position, and the attacker falls.</summary>
        void RejectPrediction()
        {
            IAirHolder rejectedHolder = holder;
            awaitingRequest = -1;
            velocity = Vector2.zero;
            Enter(AirState.None);
            blendingOut = true;
            if (rejectedHolder != null && !(rejectedHolder is UnityEngine.Object o && o == null))
                rejectedHolder.OnHoldRejected();
        }

        /// <summary>
        /// Held while its holder is (decided here: exactly as long as the attacker's combo holds them up),
        /// otherwise for the time the hit asked for (online, when the holder is on another machine).
        /// </summary>
        bool StillHeld(float now)
        {
            if (holder is UnityEngine.Object o && o == null)
                holder = null; // the holder is gone
            if (holder != null && holder.ControlsHoldHere)
                return holder.IsHoldingInAir;
            return now < heldUntil;
        }

        void Land(float lieTime)
        {
            velocity = Vector2.zero;
            recoverUntil = Time.time + lieTime;
            Enter(AirState.Recover);
        }

        void Enter(AirState next)
        {
            if (next == State)
                return;
            if (next is AirState.None or AirState.Recover)
                holder = null;
            AirState previous = State;
            State = next;
            StateChanged?.Invoke(previous, next);
        }
    }
}
