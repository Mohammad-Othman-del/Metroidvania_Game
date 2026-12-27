using Metroidvania.Enemies;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// A frontal shield on an enemy (GDD section 5, the Shielded archetype: Enforcer, Core Warden). Hits from the side it
    /// faces are blocked (a clang, no damage), except a shock punch from Forge's Charged Fists, which breaks through.
    /// Hits from behind always land. It faces the way a walker faces, or a fixed side for things that don't turn.
    /// Put it next to the enemy's Health: Health asks every damage filter on its object.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyShield : MonoBehaviour, IDamageFilter
    {
        [Tooltip("For enemies that don't turn: +1 shields the right side, -1 the left. Walkers use their own facing.")]
        [SerializeField] int fixedSide = -1;
        [Tooltip("Shown on the shielded side (a slab in front of the enemy).")]
        [SerializeField] Transform shieldVisual;

        EnemyBase enemy;

        /// <summary>+1: shield on the right, -1: on the left.</summary>
        public int Side => enemy != null ? enemy.Facing : (fixedSide >= 0 ? 1 : -1);

        void Awake() => enemy = GetComponent<EnemyBase>();

        public bool Blocks(in DamageInfo info)
        {
            if (info.Shock)
                return false; // Charged Fists breaks through
            // The hit's direction points from the attacker to this enemy: a hit coming from the shielded side travels
            // the opposite way to the shield's side.
            return info.Direction.x * Side < 0f;
        }

        void LateUpdate()
        {
            if (shieldVisual == null)
                return;
            Vector3 p = shieldVisual.localPosition;
            float x = Mathf.Abs(p.x) * Side;
            if (!Mathf.Approximately(p.x, x))
                shieldVisual.localPosition = new Vector3(x, p.y, p.z);
        }
    }
}
