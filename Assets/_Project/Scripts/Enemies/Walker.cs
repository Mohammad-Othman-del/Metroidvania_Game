using UnityEngine;

namespace Metroidvania.Enemies
{
    /// <summary>
    /// Line Worker, the basic walker (GDD section 5): patrols its platform, and when a player comes close it notices,
    /// chases, telegraphs (orange glow and a sound, at least 0.4 s), lunges, then recovers, which is the opening for the
    /// player to punish it. Walking is in <see cref="GroundEnemy"/>; everything else it shares is in <see cref="EnemyBase"/>.
    /// </summary>
    public class Walker : GroundEnemy
    {
        [Header("Lunge")]
        [Tooltip("Starts the wind-up when the player is this close.")]
        [SerializeField, Min(0f)] float attackRange = 1.5f;
        [Tooltip("Forward speed during the attack.")]
        [SerializeField, Min(0f)] float attackLunge = 5f;

        protected override void Think()
        {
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
            if (Mathf.Abs(offset.x) <= attackRange && Mathf.Abs(offset.y) <= verticalRange)
                Enter(State.Telegraph);
        }

        protected override float DesiredSpeed()
        {
            if (state == State.Attack)
                return LedgeAhead() ? 0f : facing * attackLunge;
            return base.DesiredSpeed();
        }
    }
}
