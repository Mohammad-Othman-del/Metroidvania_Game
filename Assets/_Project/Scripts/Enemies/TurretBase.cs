using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// What every turret shares: it is fixed to a wall or ceiling, looks around while calm, follows a player with its
    /// barrel, and attacks in a rhythm: orange warning, attack, rest, and again. The Sentry Turret adds bursts of shots, the
    /// Flame Turret a sweep of fire. Turrets have no AirborneBody, so launchers, holds and slams only deal their damage.
    /// Everything they share with other enemies is in <see cref="EnemyBase"/>.
    /// </summary>
    public abstract class TurretBase : EnemyBase
    {
        public enum MountSide { Ceiling, LeftWall, RightWall }

        [Header("Mounting")]
        [Tooltip("What it is fixed to. Put the turret's origin on that surface; the parts arrange themselves.")]
        [SerializeField] MountSide mount = MountSide.Ceiling;
        [Tooltip("How far the head sits out from the surface.")]
        [SerializeField, Min(0.1f)] float headDistance = 0.5f;
        [SerializeField] Transform plate;
        [SerializeField] protected Transform head;
        [SerializeField] Transform hurtbox;

        [Header("Aiming")]
        [Tooltip("Direct child of the head. Its +X is where it shoots.")]
        [SerializeField] Transform barrel;
        [SerializeField, Min(0f)] protected float barrelLength = 0.75f;
        [Tooltip("Degrees per second.")]
        [SerializeField, Min(1f)] float turnSpeed = 110f;
        [Tooltip("Degrees it can turn to each side of straight out from its surface.")]
        [SerializeField, Range(0f, 90f)] protected float maxTurn = 85f;
        [Tooltip("Walls block its view and its attack.")]
        [SerializeField] protected LayerMask solidLayers;

        float nextAttackAt;

        protected override bool HuntsInWave => false;

        /// <summary>Straight out from the surface it is fixed to.</summary>
        protected float RestAngle => mount switch
        {
            MountSide.LeftWall => 0f,
            MountSide.RightWall => 180f,
            _ => -90f,
        };

        void Reset() => solidLayers = LayerMask.GetMask("Default", "Ground");

        void OnValidate() => ArrangeParts();

        protected override void Awake()
        {
            ArrangeParts();
            AimAngle = RestAngle;
            base.Awake();
            ShowAim(AimAngle);
        }

        void ArrangeParts()
        {
            Vector3 outwards = DirectionOf(RestAngle);
            if (plate != null)
                plate.localRotation = Quaternion.Euler(0f, 0f, RestAngle);
            if (head != null)
                head.localPosition = outwards * headDistance;
            if (hurtbox != null)
                hurtbox.localPosition = outwards * headDistance;
        }

        // ------------------------------------------------------------------ what each turret adds

        /// <summary>The warning is about to start.</summary>
        protected virtual void BeginAttack() { }

        /// <summary>One frame of the attack. Call <see cref="Rest"/> when it is over.</summary>
        protected abstract void Attack();

        /// <summary>The barrel doesn't follow the player right now.</summary>
        protected virtual bool IsLocked => state is State.Attack or State.Stunned or State.Dazed;

        /// <summary>Where the barrel should point while it is following a player.</summary>
        protected virtual float WantedAngle => AngleTo(head.position, AimPoint);

        /// <summary>
        /// The middle of the target, or in a squad the point the squad gives it (where the player will be), if the barrel can reach
        /// it and no wall is in the way.
        /// </summary>
        protected Vector3 AimPoint
        {
            get
            {
                Vector3 middle = CenterOf(target);
                if (Squad == null || !Squad.InSquad || !Squad.Order.HasAim)
                    return middle;
                Vector3 point = Squad.Order.Aim;
                bool reachable = Mathf.Abs(Mathf.DeltaAngle(RestAngle, AngleTo(head.position, point))) <= maxTurn && IsClear(head.position, point, solidLayers);
                return reachable ? point : middle;
            }
        }

        /// <summary>Where the barrel points right now, on every machine (clients turn it to the host's aim).</summary>
        public float BarrelAngle { get; private set; }

        /// <summary>The end of the barrel, where its squad aim line starts.</summary>
        public Vector3 MuzzlePosition => head.position + (Vector3)DirectionOf(BarrelAngle) * barrelLength;

        // ------------------------------------------------------------------ deciding (host only)

        protected override void Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (CanSee(target) && CanHit(target))
                        Enter(State.Notice);
                    break;

                case State.Chase: // following the player with the barrel until the next attack is due
                    if (!CanSee(target) || !CanHit(target))
                        Enter(State.Patrol);
                    else if (Time.time >= nextAttackAt && Mathf.Abs(Mathf.DeltaAngle(AimAngle, AngleTo(head.position, AimPoint))) < 8f
                             && MayStartWarning()) // in a squad: only with an attack turn, before the attack is prepared
                    {
                        BeginAttack();
                        Enter(State.Telegraph);
                    }
                    break;

                case State.Attack:
                    Attack();
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        /// <summary>The attack is over: waits its rest time before the next warning.</summary>
        protected void Rest()
        {
            nextAttackAt = Time.time + data.RecoverTime; // hitting it doesn't bring the next attack forward
            Enter(State.Recover);
        }

        /// <summary>Within the barrel's reach, and no wall in between.</summary>
        protected virtual bool CanHit(Health player)
        {
            Vector3 point = player == target ? AimPoint : CenterOf(player); // in a squad: where the player will be
            float angle = AngleTo(head.position, point);
            return Mathf.Abs(Mathf.DeltaAngle(RestAngle, angle)) <= maxTurn && IsClear(head.position, point, solidLayers);
        }

        // ------------------------------------------------------------------ aiming (host only)

        protected override void Act(float dt)
        {
            velocity = Vector2.zero; // fixed in place: hits don't push it
            if (!IsLocked)
            {
                float wanted = state != State.Patrol && target != null && !target.IsDead
                    ? WantedAngle
                    : RestAngle + Mathf.Sin(Time.time) * 30f; // looks around while calm
                float turn = Mathf.Clamp(Mathf.DeltaAngle(RestAngle, wanted), -maxTurn, maxTurn);
                float current = Mathf.DeltaAngle(RestAngle, AimAngle);
                AimAngle = RestAngle + Mathf.MoveTowards(current, turn, turnSpeed * dt); // never swings through its own wall
            }
            ShowAim(AimAngle);
        }

        // ------------------------------------------------------------------ looks (every machine)

        public override void ShowAim(float angle)
        {
            BarrelAngle = angle;
            if (barrel != null)
                PointAt(barrel, angle);
        }
    }
}
