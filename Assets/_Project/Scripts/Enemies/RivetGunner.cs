using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Rivet Gunner: a walking shooter with no close attack. It keeps its distance from the player (backing away while it faces
    /// them), and fires one rivet at a time: the gun glows orange (<see cref="AttackWarning"/>) while it aims, the aim locks a
    /// moment before the shot so there is time to step aside, then it fires and needs a long recovery, the opening to punish it.
    /// In a squad it stands behind the fronts where the squad tells it to (<see cref="Squads.SquadAgent"/>).
    /// Walking is in <see cref="GroundEnemy"/>; everything else it shares is in <see cref="EnemyBase"/>.
    /// Warning time (0.8 s), recovery (1.6 s), speeds, health and damage are in its <see cref="EnemyData"/>.
    /// </summary>
    public class RivetGunner : GroundEnemy
    {
        const float TurnSpeed = 240f; // degrees per second the gun turns to follow a player

        [Header("Shooting")]
        [Tooltip("Direct child of the visual: the gun. Its +X is where it shoots.")]
        [SerializeField] Transform gun;
        [Tooltip("Where the rivet leaves the gun: metres forward and up from its feet.")]
        [SerializeField] Vector2 muzzle = new(1.34f, 1.08f);
        [Tooltip("The aim stops following the player this long before the shot.")]
        [SerializeField, Min(0f)] float lockTime = 0.3f;
        [Tooltip("Starts its warning when the player is at most this far away.")]
        [SerializeField, Min(1f)] float shootRange = 10f;
        [Tooltip("Degrees it can aim up or down from straight ahead.")]
        [SerializeField, Range(0f, 80f)] float maxTilt = 35f;
        [SerializeField] EnemyShot shotPrefab;
        [SerializeField, Min(1f)] float shotSpeed = 12f;
        [SerializeField, Min(1f)] float shotRange = 14f;
        [Tooltip("Walls block its view and its rivets.")]
        [SerializeField] LayerMask solidLayers;
        [SerializeField] AudioClip shotClip;

        [Header("Keeping its distance (on its own; a squad tells it where to stand)")]
        [Tooltip("Backs away when the player is closer than this.")]
        [SerializeField, Min(0f)] float keepAway = 4f;
        [Tooltip("Walks closer when the player is further than this.")]
        [SerializeField, Min(0f)] float comeCloser = 6f;

        EnemyShot shot; // one rivet at a time
        int aimFacing = 1;

        /// <summary>Where the rivet leaves the gun.</summary>
        Vector2 Muzzle => (Vector2)transform.position + new Vector2(facing * muzzle.x, muzzle.y);

        bool AimLocked => state == State.Telegraph && stateTime >= data.TelegraphTime - lockTime;

        void Reset() => solidLayers = LayerMask.GetMask("Default", "Ground");

        protected override void Awake()
        {
            base.Awake();
            aimFacing = facing;
            AimAngle = facing > 0 ? 0f : 180f;
            ShowAim(AimAngle);
        }

        // ------------------------------------------------------------------ deciding (host only)

        protected override void Think()
        {
            switch (state)
            {
                case State.Chase:
                    if (HasLost(target))
                    {
                        Enter(State.Patrol);
                        break;
                    }
                    FaceTarget();
                    if (shot == null && CanShoot())
                        Enter(State.Telegraph); // in a squad only with an attack turn
                    break;

                case State.Attack:
                    Fire();
                    Enter(State.Recover);
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        bool CanShoot()
        {
            Vector2 offset = target.transform.position - transform.position;
            if (Mathf.Abs(offset.x) > shootRange || Mathf.Abs(offset.y) > verticalRange || offset.x * facing <= 0f)
                return false;
            return Mathf.Abs(Mathf.DeltaAngle(AimAngle, WantedAngle())) < 12f && IsClear(Muzzle, AimPoint(), solidLayers);
        }

        /// <summary>The middle of the target, or in a squad the point the squad wants it to aim at.</summary>
        Vector3 AimPoint() => Squad != null && Squad.InSquad && Squad.Order.HasAim ? (Vector3)Squad.Order.Aim : CenterOf(target);

        /// <summary>Straight at the aim point, but never further up or down than it can tilt.</summary>
        float WantedAngle()
        {
            float ahead = facing > 0 ? 0f : 180f;
            float tilt = Mathf.Clamp(Mathf.DeltaAngle(ahead, AngleTo(Muzzle, AimPoint())), -maxTilt, maxTilt);
            return ahead + tilt;
        }

        protected override float DesiredSpeed()
        {
            if (state != State.Chase || target == null || (Squad != null && Squad.HasPlace))
                return base.DesiredSpeed(); // patrolling, or standing where its squad wants it
            float dx = target.transform.position.x - transform.position.x;
            int toward = dx > 0f ? 1 : -1;
            int direction = Mathf.Abs(dx) < keepAway ? -toward : Mathf.Abs(dx) > comeCloser ? toward : 0;
            if (direction == 0 || WallAhead(direction) || LedgeAhead(direction))
                return 0f; // against a wall or at a ledge it stays and shoots
            return direction * (direction == facing ? data.ChaseSpeed : data.PatrolSpeed);
        }

        protected override void Act(float dt)
        {
            base.Act(dt);
            if (facing != aimFacing)
            {
                aimFacing = facing;
                AimAngle = 180f - AimAngle; // turned round: the gun turns with it instead of swinging over its head
            }
            bool follows = state is State.Notice or State.Chase || (state == State.Telegraph && !AimLocked);
            if (follows && target != null && !target.IsDead)
                AimAngle = Mathf.MoveTowardsAngle(AimAngle, WantedAngle(), TurnSpeed * dt);
            else if (state is State.Patrol or State.TurnPause)
                AimAngle = Mathf.MoveTowardsAngle(AimAngle, facing > 0 ? 0f : 180f, TurnSpeed * dt);
            ShowAim(AimAngle);
        }

        void Fire()
        {
            Vector2 from = Muzzle;
            shot = SpawnShot(from, AimAngle, showOnly: false);
            RaiseShotFired(from, AimAngle);
        }

        // ------------------------------------------------------------------ looks (every machine)

        public override void ShowShot(Vector2 from, float angle) => SpawnShot(from, angle, showOnly: true);

        EnemyShot SpawnShot(Vector2 from, float angle, bool showOnly)
        {
            if (shotPrefab == null)
            {
                Debug.LogWarning($"[RivetGunner] {name} has no shot prefab assigned.", this);
                return null;
            }
            EnemyShot rivet = Instantiate(shotPrefab, from, Quaternion.identity);
            rivet.Launch(DirectionOf(angle), shotSpeed, shotRange, data.AttackDamage, data.AttackKnockback, gameObject, solidLayers, showOnly);
            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && shotClip != null && AttackWarning.IsNearCamera(from, 20f))
                feedback.PlaySfx(shotClip, 0.5f, 1.1f);
            return rivet;
        }

        public override void ShowAim(float angle)
        {
            if (gun != null)
                PointAt(gun, angle);
        }
    }
}
