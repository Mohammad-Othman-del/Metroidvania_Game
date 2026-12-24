using System;
using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Basic walker (GDD section 5): patrols its platform, turns at ledges and walls, and when a
    /// player comes close it notices, chases, telegraphs (orange glow, at least 0.4 s), attacks,
    /// then recovers, which is the opening for the player to punish it.
    /// Uses the same CharacterMotor as the players, so it handles slopes and walls the same way.
    /// Online, only the host runs this AI; other machines turn it off and show the host's state
    /// through <see cref="ShowRemote"/> (see NetworkWalker). Phase 5 generalises this into the enemy base.
    /// </summary>
    [RequireComponent(typeof(CharacterMotor), typeof(Health))]
    public class Walker : MonoBehaviour
    {
        // Keep new states at the end: the number is what gets sent over the network.
        public enum State : byte { Patrol, TurnPause, Notice, Chase, Telegraph, Attack, Recover, Stagger, Dead, Airborne }

        const float MaxStep = 1f / 30f;
        const float TargetSearchInterval = 0.25f;

        [Header("Movement")]
        [SerializeField, Min(0f)] float patrolSpeed = 2f;
        [SerializeField, Min(0f)] float chaseSpeed = 3.2f;
        [SerializeField, Min(0f)] float acceleration = 30f;
        [SerializeField, Min(0f)] float gravity = 40f;
        [SerializeField, Min(0f)] float maxFallSpeed = 25f;
        [Tooltip("Pause before turning around at a ledge or wall.")]
        [SerializeField, Min(0f)] float turnPause = 0.4f;
        [Tooltip("Layers the ledge check treats as floor.")]
        [SerializeField] LayerMask floorLayers;

        [Header("Senses")]
        [Tooltip("Horizontal distance at which it notices a player.")]
        [SerializeField, Min(0f)] float detectRange = 7f;
        [Tooltip("Players further above or below than this are ignored.")]
        [SerializeField, Min(0f)] float verticalRange = 2.5f;
        [Tooltip("Gives up the chase beyond this distance.")]
        [SerializeField, Min(0f)] float loseRange = 10f;
        [Tooltip("Delay between noticing a player and reacting (GDD: short reaction delay).")]
        [SerializeField, Min(0f)] float reactionTime = 0.3f;

        [Header("Attack")]
        [Tooltip("Starts the wind-up when the player is this close.")]
        [SerializeField, Min(0f)] float attackRange = 1.5f;
        [Tooltip("Wind-up with the orange glow. The GDD asks for at least 0.4 s.")]
        [SerializeField, Min(0f)] float telegraphTime = 0.5f;
        [SerializeField, Min(0.01f)] float attackActiveTime = 0.15f;
        [Tooltip("Forward speed during the attack.")]
        [SerializeField, Min(0f)] float attackLunge = 5f;
        [Tooltip("Standing still after attacking: the player's chance to punish.")]
        [SerializeField, Min(0f)] float recoverTime = 0.6f;
        [SerializeField, Min(1)] int attackDamage = 1;
        [SerializeField, Min(0f)] float attackKnockback = 7f;

        [Header("Getting hit")]
        [SerializeField, Min(0f)] float staggerTime = 0.25f;
        [SerializeField, Min(0f)] float hitPopUp = 3f;
        [Tooltip("Seconds after dying before respawning where it started. 0 = stays dead.")]
        [SerializeField, Min(0f)] float respawnDelay = 3f;

        [Header("Parts")]
        [Tooltip("Mirrored to face left/right. The hitbox lives under it.")]
        [SerializeField] Transform visual;
        [Tooltip("Squashed during the wind-up so the telegraph reads as a pose, not just a colour.")]
        [SerializeField] Transform body;
        [SerializeField] Hitbox hitbox;
        [Tooltip("Shown only during the wind-up.")]
        [SerializeField] GameObject telegraphGlow;

        CharacterMotor motor;
        Health health;
        CapsuleCollider capsule;
        AirborneBody airborne;
        Vector2 velocity;
        int facing = 1;
        State state;
        float stateTime;
        Health target;
        float nextTargetSearch;
        Vector3 spawnPosition;
        Vector3 bodyRestScale = Vector3.one;

        void Reset()
        {
            floorLayers = LayerMask.GetMask("Default", "Ground", "OneWayPlatform");
        }

        void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            health = GetComponent<Health>();
            capsule = GetComponent<CapsuleCollider>();
            airborne = GetComponent<AirborneBody>();
            spawnPosition = transform.position;
            if (body != null)
                bodyRestScale = body.localScale;

            motor.MaxSlopeAngle = 45f;
            motor.GroundSnapDistance = 0.3f;
            Enter(State.Patrol);
        }

        void OnEnable()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, MaxStep);
            if (dt <= 0f || state == State.Dead)
                return;

            // A combo has it (launched, held, slammed, getting up): its body moves it, its attack is cancelled.
            if (airborne != null && airborne.IsBusy)
            {
                if (state != State.Airborne)
                    Enter(State.Airborne);
                velocity = Vector2.zero;
                return;
            }
            if (state == State.Airborne)
                Enter(CanSee(target) ? State.Chase : State.Patrol); // back on its feet

            stateTime += dt;
            if (Time.time >= nextTargetSearch)
            {
                nextTargetSearch = Time.time + TargetSearchInterval;
                target = FindNearestPlayer();
            }

            float desiredSpeed = Think();
            Move(desiredSpeed, dt);
            ApplyFacing();
        }

        public State CurrentState => state;
        public int Facing => facing;

        /// <summary>(previous, next) whenever the state changes. Used to sync it online.</summary>
        public event Action<State, State> StateChanged;

        /// <summary>
        /// Clients only (AI turned off): shows the host's state and facing. When the host's walker has
        /// just started attacking, the slash plays here too (this machine's hitbox never deals damage).
        /// </summary>
        public void ShowRemote(State remoteState, int remoteFacing, bool justEntered)
        {
            facing = remoteFacing >= 0 ? 1 : -1;
            ApplyFacing();
            if (justEntered && state == State.Attack && hitbox != null)
                hitbox.Deactivate();
            state = remoteState;
            ApplyVisuals(remoteState);
            if (justEntered && remoteState == State.Attack && hitbox != null)
                hitbox.Activate(attackActiveTime, attackDamage, attackKnockback);
        }

        void ApplyFacing()
        {
            if (visual == null)
                return;
            Vector3 scale = visual.localScale;
            scale.x = Mathf.Abs(scale.x) * facing;
            visual.localScale = scale;
        }

        /// <summary>The look of each state: wind-up pose and glow, hidden while dead.</summary>
        void ApplyVisuals(State s)
        {
            bool winding = s == State.Telegraph;
            if (telegraphGlow != null)
                telegraphGlow.SetActive(winding);
            if (body != null)
                body.localScale = winding ? Vector3.Scale(bodyRestScale, new Vector3(1.12f, 0.88f, 1.12f)) : bodyRestScale;
            if (visual != null)
                visual.gameObject.SetActive(s != State.Dead);
        }

        // ------------------------------------------------------------------ behaviour

        /// <summary>Runs the current state; returns the horizontal speed it wants.</summary>
        float Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (CanSee(target))
                    {
                        Enter(State.Notice);
                        return 0f;
                    }
                    if (WallAhead() || LedgeAhead())
                    {
                        Enter(State.TurnPause);
                        return 0f;
                    }
                    return facing * patrolSpeed;

                case State.TurnPause:
                    if (stateTime >= turnPause)
                    {
                        facing = -facing;
                        Enter(State.Patrol);
                    }
                    return 0f;

                case State.Notice:
                    FaceTarget();
                    if (stateTime >= reactionTime)
                        Enter(State.Chase);
                    return 0f;

                case State.Chase:
                {
                    if (target == null || Distance(target) > loseRange)
                    {
                        Enter(State.Patrol);
                        return 0f;
                    }
                    FaceTarget();
                    Vector2 offset = target.transform.position - transform.position;
                    if (Mathf.Abs(offset.x) <= attackRange && Mathf.Abs(offset.y) <= verticalRange)
                    {
                        Enter(State.Telegraph);
                        return 0f;
                    }
                    // Wait at the ledge instead of following the player off it.
                    return WallAhead() || LedgeAhead() ? 0f : facing * chaseSpeed;
                }

                case State.Telegraph:
                    if (stateTime >= telegraphTime)
                        Enter(State.Attack);
                    return 0f;

                case State.Attack:
                    if (stateTime >= attackActiveTime)
                        Enter(State.Recover);
                    return LedgeAhead() ? 0f : facing * attackLunge;

                case State.Recover:
                case State.Stagger:
                    float wait = state == State.Recover ? recoverTime : staggerTime;
                    if (stateTime >= wait)
                        Enter(CanSee(target) ? State.Chase : State.Patrol);
                    return 0f;

                default:
                    return 0f;
            }
        }

        void Enter(State next)
        {
            State previous = state;
            state = next;
            stateTime = 0f;

            if (previous == State.Attack && hitbox != null)
                hitbox.Deactivate();

            ApplyVisuals(next);

            if (next == State.Attack && hitbox != null)
                hitbox.Activate(attackActiveTime, attackDamage, attackKnockback);

            if (previous != next)
                StateChanged?.Invoke(previous, next);
        }

        void Move(float desiredSpeed, float dt)
        {
            // Being knocked back (stagger, recovery) slides to a stop; walking reaches speed quickly.
            float accel = state == State.Stagger ? acceleration * 0.5f : acceleration;
            if (state == State.Attack)
                velocity.x = desiredSpeed; // the lunge is immediate
            else
                velocity.x = Mathf.MoveTowards(velocity.x, desiredSpeed, accel * dt);

            if (!motor.IsGrounded || velocity.y > 0f)
                velocity.y = Mathf.Max(velocity.y - gravity * dt, -maxFallSpeed);
            else
                velocity.y = 0f;

            velocity = motor.Move(velocity, dt);
        }

        // ------------------------------------------------------------------ getting hit

        void OnDamaged(DamageInfo info)
        {
            if (state == State.Dead)
                return;
            if (airborne != null && airborne.IsBusy)
                return; // in the air or getting up: the combo moves it, not knockback

            float side = Mathf.Abs(info.Direction.x) > 0.01f ? Mathf.Sign(info.Direction.x) : -facing;
            velocity = new Vector2(side * info.Knockback, info.Knockback > 0f ? hitPopUp : 0f);
            facing = (int)-side; // turn towards whoever hit it

            // Hits push it back but don't cancel a wind-up or an attack already under way:
            // the telegraph is a promise, so the player still has to respect it.
            if (state != State.Telegraph && state != State.Attack && !health.IsDead)
                Enter(State.Stagger);
        }

        void OnDied(DamageInfo info)
        {
            Enter(State.Dead); // hides the visual
            velocity = Vector2.zero;
            if (respawnDelay > 0f)
                Invoke(nameof(Respawn), respawnDelay);
        }

        void Respawn()
        {
            transform.position = spawnPosition;
            velocity = Vector2.zero;
            health.RestoreFull();
            Enter(State.Patrol); // shows the visual again
        }

        // ------------------------------------------------------------------ senses

        Health FindNearestPlayer()
        {
            Health best = null;
            float bestDistance = float.MaxValue;
            foreach (Health candidate in FindObjectsByType<Health>(FindObjectsSortMode.None))
            {
                if (candidate.Team != Team.Players || candidate.IsDead || !candidate.isActiveAndEnabled)
                    continue;
                float d = Distance(candidate);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = candidate;
                }
            }
            return best;
        }

        bool CanSee(Health player)
        {
            if (player == null || player.IsDead)
                return false;
            Vector2 offset = player.transform.position - transform.position;
            return Mathf.Abs(offset.x) <= detectRange && Mathf.Abs(offset.y) <= verticalRange;
        }

        float Distance(Health other) => Vector2.Distance(other.transform.position, transform.position);

        void FaceTarget()
        {
            if (target == null)
                return;
            float dx = target.transform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.1f)
                facing = dx > 0f ? 1 : -1;
        }

        bool WallAhead() => motor.WallDirection == facing;

        /// <summary>True if there is no floor just in front of its feet.</summary>
        bool LedgeAhead()
        {
            if (!motor.IsGrounded)
                return false;
            float radius = capsule != null ? capsule.radius : 0.4f;
            Vector3 origin = transform.position + new Vector3(facing * (radius + 0.25f), 0.3f, 0f);
            return !Physics.Raycast(origin, Vector3.down, 0.9f, floorLayers, QueryTriggerInteraction.Ignore);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GUIStyle labelStyle;

        // Health and state above its head while testing.
        void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null || state == State.Dead)
                return;
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.3f);
            if (screen.z < 0f)
                return;
            labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(16 * Screen.height / 1080f),
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
            };
            GUI.Label(new Rect(screen.x - 120f, Screen.height - screen.y - 15f, 240f, 30f),
                $"{health.Current}/{health.Max}  {state}", labelStyle);
        }
#endif
    }
}
