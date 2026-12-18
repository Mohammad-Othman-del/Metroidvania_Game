using System;
using Metroidvania.Combat;
using UnityEngine;

namespace Metroidvania.Player
{
    /// <summary>
    /// A character's attacks and the hitbox they use. Forge and Spark assign different
    /// <see cref="AttackDefinition"/> assets here; the Attack state does the timing.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class PlayerCombat : MonoBehaviour
    {
        const float HitboxDepth = 2f; // generous along Z so nothing on the gameplay plane slips past

        [SerializeField] AttackDefinition lightAttack;
        [Tooltip("Hitbox under the mirrored Visual child, so it faces the same way as the character.")]
        [SerializeField] Hitbox hitbox;

        public AttackDefinition LightAttack => lightAttack;
        public Hitbox Hitbox => hitbox;
        public bool CanAttack => lightAttack != null && hitbox != null;

        /// <summary>An attack began (wind-up starts). For sound, animation and effects later.</summary>
        public event Action<AttackDefinition> AttackStarted;

        /// <summary>The hitbox just switched on.</summary>
        public event Action<AttackDefinition> AttackStruck;

        /// <summary>Starts a swing: shapes the hitbox for this attack.</summary>
        internal void BeginSwing(AttackDefinition attack)
        {
            hitbox.Deactivate();
            hitbox.SetShape(
                new Vector3(attack.hitboxCenter.x, attack.hitboxCenter.y, 0f),
                new Vector3(attack.hitboxSize.x, attack.hitboxSize.y, HitboxDepth));
            AttackStarted?.Invoke(attack);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlaySwing(attack);
        }

        /// <summary>The wind-up is over: the hitbox goes live for the attack's active time.</summary>
        internal void Strike(AttackDefinition attack)
        {
            hitbox.Activate(attack.active, attack.damage, attack.knockback);
            AttackStruck?.Invoke(attack);
        }

        /// <summary>The swing ended or was cancelled.</summary>
        internal void EndSwing() => hitbox.Deactivate();
    }
}
