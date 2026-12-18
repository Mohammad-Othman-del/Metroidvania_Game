using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player.States;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Spark's Power Surge (GDD section 4): press Ability to fire an electric bolt straight ahead.
    /// It powers circuits at range (power nodes for doors, lifts, conveyors) and stings enemies.
    /// Works on the ground and in the air. Cooldown and cost come from the ability asset.
    /// </summary>
    public class PowerSurgeAbility : AbilityBehaviour
    {
        [SerializeField] PowerBolt boltPrefab;
        [SerializeField, Min(1f)] float boltSpeed = 22f;
        [SerializeField, Min(1f)] float boltRange = 10f;
        [SerializeField, Min(1)] int damage = 1;
        [Tooltip("What the bolt can hit: walls, power nodes (Default) and enemy hurtboxes.")]
        [SerializeField] LayerMask hitLayers;
        [Tooltip("Where the bolt starts, relative to the feet (forward, up).")]
        [SerializeField] Vector2 muzzle = new(0.5f, 1f);
        [SerializeField] AudioClip fireClip;
        [SerializeField] Color sparkColor = new(0.55f, 0.95f, 1f);

        void Reset()
        {
            hitLayers = LayerMask.GetMask("Default", "Ground", "Hurtbox");
        }

        public override bool WantsActivation(in PlayerInputFrame input)
        {
            if (!input.AbilityPressed || boltPrefab == null)
                return false;
            PlayerStateId state = Player.State;
            return state == PlayerStateId.Idle || state == PlayerStateId.Run
                || state == PlayerStateId.Jump || state == PlayerStateId.Fall;
        }

        public override void Activate(in PlayerInputFrame input) => Fire(showOnly: false);

        /// <summary>The partner's machine shows the bolt flying, but only the shooter's bolt has effects.</summary>
        public override void ActivateRemote() => Fire(showOnly: true);

        void Fire(bool showOnly)
        {
            if (boltPrefab == null)
                return;
            int facing = Player.Facing;
            Vector3 start = transform.position + new Vector3(muzzle.x * facing, muzzle.y, 0f);

            PowerBolt bolt = Instantiate(boltPrefab, start, Quaternion.identity);
            bolt.Launch(new Vector2(facing, 0f), boltSpeed, boltRange, damage, gameObject, hitLayers, sparkColor, showOnly);

            CombatFeedback feedback = CombatFeedback.Instance;
            if (feedback != null)
                feedback.PlaySfx(fireClip, 0.7f, 1f);
        }
    }
}
