using Metroidvania.Combat;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Inspection Drone (flyer): hovers around its post sweeping a scan beam. When it notices a player the beam locks
    /// on and it flies up beside them; the beam then turns orange along the line it is about to dive
    /// (<see cref="AttackWarning"/>), it dives, and stays low for a moment, which is the opening to punish it.
    /// Air lights hold it and the Air Slam drops it: <see cref="AirborneBody"/> does that for every enemy whose data
    /// says "flying". Everything it shares with other enemies is in <see cref="EnemyBase"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterMotor), typeof(AirborneBody))]
    public class InspectionDrone : EnemyBase
    {
        const float TurnSpeed = 300f; // degrees per second the beam turns to follow a player

        [Header("Hovering")]
        [Tooltip("How far it drifts to each side of where it was placed.")]
        [SerializeField, Min(0f)] float patrolDistance = 3f;
        [Tooltip("Hovers this far above the player's feet before diving.")]
        [SerializeField, Min(0.5f)] float hoverHeight = 2.4f;
        [Tooltip("...and this far to the side.")]
        [SerializeField, Min(0f)] float hoverSide = 1.8f;
        [SerializeField, Min(0f)] float acceleration = 16f;
        [SerializeField, Min(0f)] float bobHeight = 0.15f;

        [Header("Scan beam")]
        [Tooltip("Direct child of the visual. Its +X is the beam's direction; it is stretched to the beam's length.")]
        [SerializeField] Transform beam;
        [SerializeField, Min(0.5f)] float beamLength = 6f;
        [Tooltip("Degrees it sweeps to each side of straight down while calm.")]
        [SerializeField, Range(0f, 80f)] float sweepAngle = 35f;
        [Tooltip("Walls stop the beam, and it needs a clear line to dive.")]
        [SerializeField] LayerMask solidLayers;

        [Header("Dive")]
        [Tooltip("Dives when the player is at most this far to the side.")]
        [SerializeField, Min(0f)] float attackRange = 3f;
        [Tooltip("Follows the player at least this long before each warning.")]
        [SerializeField, Min(0f)] float settleTime = 0.5f;
        [SerializeField, Min(1f)] float diveSpeed = 13f;
        [Tooltip("Dives this far past the point it aimed at (the floor stops it earlier).")]
        [SerializeField, Min(0f)] float overshoot = 1.2f;

        CharacterMotor motor;
        CapsuleCollider capsule;
        Vector3 home;
        Vector3 divePoint;
        float diveLeft;
        bool diveOver;

        Vector3 Center => transform.position + capsule.center;

        void Reset() => solidLayers = LayerMask.GetMask("Default", "Ground");

        protected override void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            capsule = GetComponent<CapsuleCollider>();
            motor.GroundSnapDistance = 0f; // a flyer is never pulled down onto the floor
            home = transform.position;
            AimAngle = -90f;
            base.Awake();
        }

        // ------------------------------------------------------------------ deciding (host only)

        protected override void Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (CanSee(target) && IsClear(Center, CenterOf(target), solidLayers))
                        Enter(State.Notice);
                    break;

                case State.Chase:
                    if (HasLost(target))
                    {
                        Enter(State.Patrol);
                        break;
                    }
                    FaceTarget();
                    if (stateTime >= settleTime && CanDive())
                    {
                        // Locked on: from here the dive line no longer follows the player, so they can step out of it.
                        divePoint = CenterOf(target);
                        diveOver = false;
                        Enter(State.Telegraph);
                    }
                    break;

                case State.Attack:
                    if (diveOver)
                        Enter(State.Recover);
                    else
                        base.Think(); // safety limit: the attack's active time
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        /// <summary>Above the player, close enough, and nothing in between.</summary>
        bool CanDive()
        {
            Vector3 offset = CenterOf(target) - Center;
            return Mathf.Abs(offset.x) <= attackRange && offset.y <= -0.8f && IsClear(Center, CenterOf(target), solidLayers);
        }

        // ------------------------------------------------------------------ moving (host only)

        protected override void Act(float dt)
        {
            switch (state)
            {
                case State.Patrol:
                {
                    Vector3 goal = home + new Vector3(facing * patrolDistance, Mathf.Sin(Time.time * 2f) * bobHeight, 0f);
                    if (Mathf.Abs(goal.x - transform.position.x) < 0.2f || motor.WallDirection == facing)
                        facing = -facing;
                    FlyTo(goal, data.PatrolSpeed, dt);
                    AimAngle = Mathf.MoveTowardsAngle(AimAngle, -90f + Mathf.Sin(Time.time * 1.5f) * sweepAngle, TurnSpeed * dt);
                    break;
                }

                case State.Chase:
                    if (target != null)
                    {
                        int squadSide = Squad != null ? Squad.HoverSide : 0; // in a squad: the side away from the front
                        float side = squadSide != 0 ? squadSide : transform.position.x >= target.transform.position.x ? 1f : -1f;
                        FlyTo(target.transform.position + new Vector3(side * hoverSide, hoverHeight, 0f), data.ChaseSpeed, dt);
                        AimTowards(CenterOf(target), dt);
                    }
                    break;

                case State.Attack:
                    Dive(dt);
                    break;

                default: // noticing, warning, recovering, knocked back: slows down to a hover
                    velocity = motor.Move(Vector2.MoveTowards(velocity, Vector2.zero, acceleration * dt), dt);
                    if (state == State.Notice && target != null)
                        AimTowards(CenterOf(target), dt);
                    else if (state == State.Telegraph)
                    {
                        AimTowards(divePoint, dt);
                        diveLeft = Vector2.Distance(Center, divePoint) + overshoot;
                    }
                    break;
            }
            ShowAim(AimAngle);
        }

        void FlyTo(Vector3 goal, float speed, float dt)
        {
            Vector2 wanted = Vector2.ClampMagnitude((Vector2)(goal - transform.position) * 3f, speed); // eases in near the goal
            velocity = motor.Move(Vector2.MoveTowards(velocity, wanted, acceleration * dt), dt);
        }

        /// <summary>Straight along the beam, until it has gone far enough or runs into the floor or a wall.</summary>
        void Dive(float dt)
        {
            if (diveOver)
                return;
            velocity = motor.Move(DirectionOf(AimAngle) * diveSpeed, dt);
            diveLeft -= diveSpeed * dt;
            bool blocked = velocity.magnitude < diveSpeed * 0.9f;
            if (diveLeft <= 0f || motor.IsGrounded || blocked)
            {
                diveOver = true;
                velocity = Vector2.zero;
            }
        }

        void AimTowards(Vector3 point, float dt) =>
            AimAngle = Mathf.MoveTowardsAngle(AimAngle, AngleTo(Center, point), TurnSpeed * dt);

        // ------------------------------------------------------------------ looks (every machine)

        protected override void ShowState(State s)
        {
            if (beam != null)
                beam.gameObject.SetActive(s is State.Patrol or State.Notice or State.Chase or State.Telegraph);
        }

        public override void ShowAim(float angle)
        {
            if (beam == null || !beam.gameObject.activeInHierarchy)
                return;
            PointAt(beam, angle);
            float length = Physics.Raycast(beam.position, DirectionOf(angle), out RaycastHit hit, beamLength, solidLayers, QueryTriggerInteraction.Ignore)
                ? hit.distance
                : beamLength;
            beam.localScale = new Vector3(length, 1f, 1f);
        }
    }
}
