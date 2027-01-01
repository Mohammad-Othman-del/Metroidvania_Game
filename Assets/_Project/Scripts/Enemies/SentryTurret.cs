using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Sentry Turret: follows a player with its barrel and fires bursts in a rhythm: the barrel glows orange
    /// (<see cref="AttackWarning"/>), a few shots along one line, a rest, and again. Forge's Shield Brace blocks the shots
    /// when he faces the turret. Mounting and aiming are in <see cref="TurretBase"/>.
    /// </summary>
    public class SentryTurret : TurretBase
    {
        [Header("Burst (damage, warning and rest time are in its data)")]
        [Tooltip("The barrel stops following this long before the burst, so there is time to step aside.")]
        [SerializeField, Min(0f)] float lockTime = 0.25f;
        [SerializeField] EnemyShot shotPrefab;
        [SerializeField, Min(1)] int shotsPerBurst = 3;
        [SerializeField, Min(0.02f)] float shotInterval = 0.18f;
        [SerializeField, Min(1f)] float shotSpeed = 11f;
        [SerializeField, Min(1f)] float shotRange = 16f;
        [SerializeField] AudioClip shotClip;

        int shotsFired;

        protected override bool IsLocked => base.IsLocked || (state == State.Telegraph && stateTime >= data.TelegraphTime - lockTime);

        protected override void BeginAttack() => shotsFired = 0;

        protected override void Attack()
        {
            if (shotsFired < shotsPerBurst)
            {
                if (stateTime >= shotsFired * shotInterval)
                    Fire();
            }
            else if (stateTime >= shotsPerBurst * shotInterval)
                Rest();
        }

        void Fire()
        {
            shotsFired++;
            Vector2 from = (Vector2)head.position + DirectionOf(AimAngle) * barrelLength;
            SpawnShot(from, AimAngle, showOnly: false);
            RaiseShotFired(from, AimAngle);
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
