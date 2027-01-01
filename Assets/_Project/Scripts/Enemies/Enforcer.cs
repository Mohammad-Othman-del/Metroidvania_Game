using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Enforcer: walks behind a big shield (<see cref="EnemyShield"/>) and strikes with a baton. Hits from the front are
    /// blocked. Three ways in: get behind it (it turns slowly, and a hit doesn't make it spin round), Forge's Charged Fists,
    /// or his Ground Slam, which breaks its guard: the shield drops and it is dazed for a while.
    /// Walking is in <see cref="GroundEnemy"/>; everything else it shares is in <see cref="EnemyBase"/>.
    /// </summary>
    [RequireComponent(typeof(EnemyShield))]
    public class Enforcer : GroundEnemy
    {
        [Header("Baton")]
        [Tooltip("Starts the wind-up when the player is this close.")]
        [SerializeField, Min(0f)] float attackRange = 1.8f;
        [Tooltip("Forward speed during the attack.")]
        [SerializeField, Min(0f)] float attackLunge = 4f;

        [Header("Shield")]
        [Tooltip("Seconds it needs to turn round to a player behind it.")]
        [SerializeField, Min(0f)] float turnTime = 0.7f;
        [Tooltip("Seconds it stands dazed, without its shield, after a Ground Slam.")]
        [SerializeField, Min(0f)] float guardBrokenTime = 2.5f;

        float turnAt;

        protected override bool TurnsWhenHit => false;

        protected override void OnHitTaken(in DamageInfo info)
        {
            if (info.BreaksGuard)
                Daze(guardBrokenTime);
        }

        protected override void Think()
        {
            if (state is not (State.Notice or State.Chase))
                turnAt = Time.time + turnTime; // busy: it starts turning only when it is free again

            if (state != State.Chase)
            {
                base.Think();
                return;
            }
            if (HasLost(target))
            {
                Enter(State.Patrol);
                return;
            }
            FaceTarget();
            Vector2 offset = target.transform.position - transform.position;
            if (offset.x * facing > 0f && Mathf.Abs(offset.x) <= attackRange && Mathf.Abs(offset.y) <= verticalRange)
                Enter(State.Telegraph);
        }

        /// <summary>Turns only after the player has been behind it for a moment.</summary>
        protected override void FaceTarget()
        {
            if (target == null)
                return;
            float dx = target.transform.position.x - transform.position.x;
            if (Mathf.Abs(dx) < 0.1f || dx * facing > 0f)
                turnAt = Time.time + turnTime;
            else if (Time.time >= turnAt)
                facing = dx > 0f ? 1 : -1;
        }

        protected override float DesiredSpeed()
        {
            switch (state)
            {
                case State.Attack:
                    return LedgeAhead() ? 0f : facing * attackLunge;
                case State.Chase when target != null && (target.transform.position.x - transform.position.x) * facing < 0f:
                    return 0f; // the player is behind it: it stands still while it turns
                default:
                    return base.DesiredSpeed();
            }
        }
    }
}
