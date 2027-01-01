using Metroidvania.Enemies;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// A frontal shield on an enemy (GDD section 5, the Shielded archetype: Enforcer, Core Warden). Hits from the side it
    /// faces are blocked (a clang, no damage), except a shock punch from Forge's Charged Fists, which breaks through.
    /// Hits from behind always land. If "slam breaks it" is on, Forge's Ground Slam goes through as well,
    /// and the shield is down while its enemy is dazed or up in the air. It faces the way a walker faces, or a fixed side
    /// for things that don't turn.
    /// Put it next to the enemy's Health: Health asks every damage filter on its object.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyShield : MonoBehaviour, IDamageFilter
    {
        [Tooltip("For enemies that don't turn: +1 shields the right side, -1 the left. Walkers use their own facing.")]
        [SerializeField] int fixedSide = -1;
        [Tooltip("Forge's Ground Slam breaks through it (the Enforcer).")]
        [SerializeField] bool slamBreaksIt;
        [Tooltip("Shown on the shielded side (a slab in front of the enemy).")]
        [SerializeField] Transform shieldVisual;

        EnemyBase enemy;
        AirborneBody airborne;

        /// <summary>Not covering anything right now: its guard was broken, or a combo has it in the air.</summary>
        public bool IsDown => enemy != null
            && (enemy.IsDazed || enemy.CurrentState == EnemyBase.State.Airborne || (airborne != null && airborne.IsBusy));

        /// <summary>+1: shield on the right, -1: on the left.</summary>
        public int Side => enemy != null ? enemy.Facing : (fixedSide >= 0 ? 1 : -1);

        void Awake()
        {
            enemy = GetComponent<EnemyBase>();
            airborne = GetComponent<AirborneBody>();
        }

        public bool Blocks(in DamageInfo info)
        {
            if (info.Shock || IsDown)
                return false; // Charged Fists breaks through
            if (info.BreaksGuard && slamBreaksIt)
                return false;
            // The hit's direction points from the attacker to this enemy: a hit coming from the shielded side travels
            // the opposite way to the shield's side.
            return info.Direction.x * Side < 0f;
        }

        void LateUpdate()
        {
            if (shieldVisual == null)
                return;
            bool show = !IsDown && (enemy == null || enemy.CurrentState != EnemyBase.State.Dead);
            if (shieldVisual.gameObject.activeSelf != show)
                shieldVisual.gameObject.SetActive(show);
            Vector3 p = shieldVisual.localPosition;
            float x = Mathf.Abs(p.x) * Side;
            if (!Mathf.Approximately(p.x, x))
                shieldVisual.localPosition = new Vector3(x, p.y, p.z);
        }
    }
}
