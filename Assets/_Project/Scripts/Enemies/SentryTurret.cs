using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Sentry Turret: fixed to a wall or ceiling. It follows a player with its barrel and fires bursts in a rhythm:
    /// the barrel glows orange (<see cref="AttackWarning"/>), a few shots along one line, a rest, and again.
    /// Forge's Shield Brace blocks the shots when he faces the turret. It has no AirborneBody, so launchers, holds and
    /// slams only deal their damage. Everything it shares with other enemies is in <see cref="EnemyBase"/>.
    /// </summary>
    public class SentryTurret : EnemyBase
    {
        public enum MountSide { Ceiling, LeftWall, RightWall }

        [Header("Mounting")]
        [Tooltip("What it is fixed to. Put the turret's origin on that surface; the parts arrange themselves.")]
        [SerializeField] MountSide mount = MountSide.Ceiling;
        [Tooltip("How far the head sits out from the surface.")]
        [SerializeField, Min(0.1f)] float headDistance = 0.5f;
        [SerializeField] Transform plate;
        [SerializeField] Transform head;
        [SerializeField] Transform hurtbox;

        [Header("Aiming")]
        [Tooltip("Direct child of the head. Its +X is where it shoots.")]
        [SerializeField] Transform barrel;
        [SerializeField, Min(0f)] float barrelLength = 0.75f;
        [Tooltip("Degrees per second.")]
        [SerializeField, Min(1f)] float turnSpeed = 110f;
        [Tooltip("Degrees it can turn to each side of straight out from its surface.")]
        [SerializeField, Range(0f, 90f)] float maxTurn = 85f;
        [Tooltip("The barrel stops following this long before the burst, so there is time to step aside.")]
        [SerializeField, Min(0f)] float lockTime = 0.25f;
        [Tooltip("Walls block its view and its shots.")]
        [SerializeField] LayerMask solidLayers;

        [Header("Burst (damage, warning and rest time are in its data)")]
        [SerializeField] EnemyShot shotPrefab;
        [SerializeField, Min(1)] int shotsPerBurst = 3;
        [SerializeField, Min(0.02f)] float shotInterval = 0.18f;
        [SerializeField, Min(1f)] float shotSpeed = 11f;
        [SerializeField, Min(1f)] float shotRange = 16f;
        [SerializeField] AudioClip shotClip;

        int shotsFired;
        float nextBurstAt;

        /// <summary>Straight out from the surface it is fixed to.</summary>
        float RestAngle => mount switch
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

        // ------------------------------------------------------------------ deciding (host only)

        protected override void Think()
        {
            switch (state)
            {
                case State.Patrol:
                    if (CanSee(target) && CanHit(target))
                        Enter(State.Notice);
                    break;

                case State.Chase: // following the player with the barrel until the next burst is due
                    if (!CanSee(target) || !CanHit(target))
                        Enter(State.Patrol);
                    else if (Time.time >= nextBurstAt && Mathf.Abs(Mathf.DeltaAngle(AimAngle, AngleTo(head.position, CenterOf(target)))) < 8f)
                    {
                        shotsFired = 0;
                        Enter(State.Telegraph);
                    }
                    break;

                case State.Attack:
                    if (shotsFired < shotsPerBurst)
                    {
                        if (stateTime >= shotsFired * shotInterval)
                            Fire();
                    }
                    else if (stateTime >= shotsPerBurst * shotInterval)
                    {
                        nextBurstAt = Time.time + data.RecoverTime; // hitting it doesn't bring the next burst forward
                        Enter(State.Recover);
                    }
                    break;

                default:
                    base.Think();
                    break;
            }
        }

        /// <summary>Within the barrel's reach, and no wall in between.</summary>
        bool CanHit(Health player)
        {
            float angle = AngleTo(head.position, CenterOf(player));
            return Mathf.Abs(Mathf.DeltaAngle(RestAngle, angle)) <= maxTurn && IsClear(head.position, CenterOf(player), solidLayers);
        }

        // ------------------------------------------------------------------ aiming and firing (host only)

        protected override void Act(float dt)
        {
            velocity = Vector2.zero; // fixed in place: hits don't push it

            bool locked = state is State.Attack or State.Stunned || (state == State.Telegraph && stateTime >= data.TelegraphTime - lockTime);
            if (!locked)
            {
                float wanted = state != State.Patrol && target != null && !target.IsDead
                    ? AngleTo(head.position, CenterOf(target))
                    : RestAngle + Mathf.Sin(Time.time) * 30f; // looks around while calm
                float turn = Mathf.Clamp(Mathf.DeltaAngle(RestAngle, wanted), -maxTurn, maxTurn);
                float current = Mathf.DeltaAngle(RestAngle, AimAngle);
                AimAngle = RestAngle + Mathf.MoveTowards(current, turn, turnSpeed * dt); // never swings through its own wall
            }
            ShowAim(AimAngle);
        }

        void Fire()
        {
            shotsFired++;
            Vector2 from = (Vector2)head.position + DirectionOf(AimAngle) * barrelLength;
            SpawnShot(from, AimAngle, showOnly: false);
            RaiseShotFired(from, AimAngle);
        }

        // ------------------------------------------------------------------ looks (every machine)

        public override void ShowAim(float angle)
        {
            if (barrel != null)
                PointAt(barrel, angle);
        }

        public override void ShowShot(Vector2 from, float angle) => SpawnShot(from, angle, showOnly: true);

        void SpawnShot(Vector2 from, float angle, bool showOnly)
        {
            if (shotPrefab == null)
            {
                Debug.LogWarning($"[SentryTurret] {name} has no shot prefab assigned.", this);
                return;
            }
            EnemyShot shot = Instantiate(shotPrefab, from, Quaternion.identity);
            shot.Launch(DirectionOf(angle), shotSpeed, shotRange, data.AttackDamage, data.AttackKnockback, gameObject, solidLayers, showOnly);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null && shotClip != null && AttackWarning.IsNearCamera(from, 20f))
                feedback.PlaySfx(shotClip, 0.4f, 1.3f);
        }
    }
}
