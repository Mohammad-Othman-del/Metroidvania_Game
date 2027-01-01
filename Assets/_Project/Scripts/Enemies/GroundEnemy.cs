using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// What every walking enemy shares: patrols its platform, turns at ledges and walls, falls, and slides to a stop when
    /// it is knocked back. It uses the same CharacterMotor as the players, so slopes and walls work the same way.
    /// The Line Worker, Furnace Worker, Hauler and Enforcer add how they approach (<see cref="EnemyBase.Think"/>) and how
    /// fast they move in each state (<see cref="DesiredSpeed"/>).
    /// </summary>
    [RequireComponent(typeof(CharacterMotor))]
    public abstract class GroundEnemy : EnemyBase
    {
        [Header("Movement")]
        [SerializeField, Min(0f)] float acceleration = 30f;
        [SerializeField, Min(0f)] float gravity = 40f;
        [SerializeField, Min(0f)] float maxFallSpeed = 25f;
        [Tooltip("Pause before turning around at a ledge or wall.")]
        [SerializeField, Min(0f)] float turnPause = 0.4f;
        [Tooltip("Layers the ledge check treats as floor.")]
        [SerializeField] LayerMask floorLayers;

        CharacterMotor motor;
        CapsuleCollider capsule;

        protected bool IsGrounded => motor.IsGrounded;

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
                velocity.x = desiredSpeed; // a lunge or charge is immediate
            else
                velocity.x = Mathf.MoveTowards(velocity.x, desiredSpeed, accel * dt);

            if (!motor.IsGrounded || velocity.y > 0f)
                velocity.y = Mathf.Max(velocity.y - gravity * dt, -maxFallSpeed);
            else
                velocity.y = 0f;

            velocity = motor.Move(velocity, dt);
        }

        /// <summary>Speed it wants in this state (+ right, - left). 0 = stand still.</summary>
        protected virtual float DesiredSpeed()
        {
            switch (state)
            {
                case State.Patrol:
                    return facing * data.PatrolSpeed;
                case State.Chase:
                    if (Squad != null && Squad.HasPlace)
                        return SquadSpeed();
                    // Wait at the ledge instead of following the player off it.
                    return WallAhead() || LedgeAhead() ? 0f : facing * data.ChaseSpeed;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// In a squad: walks to the spot its squad gave it. It keeps facing the player (its own code turns it), so it can back away;
        /// the wall and ledge checks look the way it walks, not the way it faces.
        /// </summary>
        float SquadSpeed()
        {
            float dx = Squad.GoalX - transform.position.x;
            if (Squad.Hesitating || Mathf.Abs(dx) < 0.15f)
                return 0f;
            int direction = dx > 0f ? 1 : -1;
            if (WallAhead(direction) || LedgeAhead(direction))
                return 0f; // against a wall or at a ledge: it stays and fights from there
            float speed = direction == facing ? data.ChaseSpeed : data.PatrolSpeed; // backs away slower than it walks in
            return direction * Mathf.Min(speed, Mathf.Abs(dx) * 4f); // eases in near the spot
        }

        protected bool WallAhead() => WallAhead(facing);

        protected bool WallAhead(int direction) => motor.WallDirection == direction;

        /// <summary>True if there is no floor just in front of its feet.</summary>
        protected bool LedgeAhead() => LedgeAhead(facing);

        /// <summary>True if there is no floor just beside its feet on that side (-1 left, 1 right).</summary>
        protected bool LedgeAhead(int direction)
        {
            if (!motor.IsGrounded)
                return false;
            float radius = capsule != null ? capsule.radius : 0.4f;
            Vector3 origin = transform.position + new Vector3(direction * (radius + 0.25f), 0.3f, 0f);
            return !Physics.Raycast(origin, Vector3.down, 0.9f, floorLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>The floor right below a point near its feet. False over a gap.</summary>
        protected bool FindFloor(Vector3 near, out Vector3 floor)
        {
            bool found = Physics.Raycast(near + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 1.5f, floorLayers, QueryTriggerInteraction.Ignore);
            floor = hit.point;
            return found;
        }
    }
}
