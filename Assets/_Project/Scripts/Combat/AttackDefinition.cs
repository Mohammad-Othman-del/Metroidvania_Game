using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// One attack's data (GDD section 7: attack data lives in ScriptableObjects).
    /// Timings follow the startup / active / recovery model from the GDD timing table:
    /// startup = wind-up before it can hit, active = the hitbox is on, recovery = the opening after.
    /// </summary>
    [CreateAssetMenu(menuName = "Metroidvania/Attack Definition", fileName = "SO_Attack_New")]
    public class AttackDefinition : ScriptableObject
    {
        [Header("Timing (seconds)")]
        [Tooltip("Wind-up before the hit can land.")]
        [Min(0f)] public float startup = 0.1f;
        [Tooltip("How long the hitbox stays on.")]
        [Min(0.01f)] public float active = 0.1f;
        [Tooltip("Time after the hit before the attacker can act normally again.")]
        [Min(0f)] public float recovery = 0.2f;

        [Header("Hit")]
        [Min(1)] public int damage = 1;
        [Tooltip("Push speed in m/s given to the target.")]
        [Min(0f)] public float knockback = 6f;

        [Header("Hitbox (facing right, metres from the character's feet)")]
        public Vector2 hitboxCenter = new(0.9f, 1f);
        public Vector2 hitboxSize = new(1.2f, 1f);

        [Header("Movement while attacking")]
        [Tooltip("Share of run speed kept while attacking on the ground. 0 = planted.")]
        [Range(0f, 1f)] public float groundMoveMultiplier = 0.2f;
        [Tooltip("Share of air control kept while attacking in the air.")]
        [Range(0f, 1f)] public float airMoveMultiplier = 0.8f;

        [Header("Cancels (during recovery only)")]
        public bool dodgeCancelsRecovery = true;
        public bool jumpCancelsRecovery = true;

        public float TotalTime => startup + active + recovery;
    }
}
