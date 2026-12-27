using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Basic walker (GDD section 5): patrols its platform, turns at ledges and walls, and when a
    /// player comes close it notices, chases, telegraphs (orange glow, at least 0.4 s), lunges,
    /// then recovers, which is the opening for the player to punish it.
    /// Uses the same CharacterMotor as the players, so it handles slopes and walls the same way.
    /// Everything it shares with other enemies is in <see cref="EnemyBase"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterMotor))]
    public class Walker : EnemyBase
    {
        [Header("Movement")]
        [SerializeField, Min(0f)] float acceleration = 30f;
        [SerializeField, Min(0f)] float gravity = 40f;
        [SerializeField, Min(0f)] float maxFallSpeed = 25f;
        [Tooltip("Pause before turning around at a ledge or wall.")]
        [SerializeField, Min(0f)] float turnPause = 0.4f;
        [Tooltip("Layers the ledge check treats as floor.")]
        [SerializeField] LayerMask floorLayers;

        [Header("Lunge")]
        [Tooltip("Starts the wind-up when the player is this close.")]
        [SerializeField, Min(0f)] float attackRange = 1.5f;
        [Tooltip("Forward speed during the attack.")]
        [SerializeField, Min(0f)] float attackLunge = 5f;

        CharacterMotor motor;
        CapsuleCollider capsule;

        void Reset()
        {
            floorLayers = LayerMask.GetMask("Default", "Ground", "OneWayPlatform");
        }

        protected override void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            capsule = GetComponent<CapsuleCollider>();
            motor.MaxSlopeAngle = 45f;
            motor.GroundSnapDistance = 0.3f;
            base.Awake();
        }

        protected override void Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (CanSee(target))
                        Enter(State.Notice);
                    else if (WallAhead() || LedgeAhead())
                        Enter(State.TurnPause);
                    break;

                case State.TurnPause:
                    if (stateTime >= turnPause)
                    {
                        facing = -facing;
                        Enter(State.Patrol);
                    }
                    break;

                case State.Chase:
                {
                    if (target == null || Distance(target) > loseRange)
                    {
                        Enter(State.Patrol);
                        break;
                    }
                    FaceTarget();
                    Vector2 offset = target.transform.position - transform.position;
                    if (Mathf.Abs(offset.x) <= attackRange && Mathf.Abs(offset.y) <= verticalRange)
                        Enter(State.Telegraph);
                    break;
                }

                default:
                    base.Think();
                    break;
            }
        }

        protected override void Act(float dt)
        {
            float desiredSpeed = DesiredSpeed();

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

        float DesiredSpeed()
        {
            switch (state)
            {
                case State.Patrol:
                    return facing * data.PatrolSpeed;
                case State.Chase:
                    // Wait at the ledge instead of following the player off it.
                    return WallAhead() || LedgeAhead() ? 0f : facing * data.ChaseSpeed;
                case State.Attack:
                    return LedgeAhead() ? 0f : facing * attackLunge;
                default:
                    return 0f;
            }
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
    }
}
