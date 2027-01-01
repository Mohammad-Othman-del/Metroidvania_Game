using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Everything a hit carries (GDD section 5): how much, which way, and who caused it.
    /// Kept small and plain so it can later be sent to the host for validation.
    /// </summary>
    public readonly struct DamageInfo
    {
        /// <summary>Health pips to remove. Most hits are 1.</summary>
        public readonly int Amount;

        /// <summary>Unit direction from attacker to target, on the gameplay plane.</summary>
        public readonly Vector2 Direction;

        /// <summary>Speed in m/s to push the target along <see cref="Direction"/>. 0 = no push.</summary>
        public readonly float Knockback;

        /// <summary>Team of the attacker.</summary>
        public readonly Team SourceTeam;

        /// <summary>Root object of the attacker (may be null for hazards).</summary>
        public readonly GameObject Source;

        /// <summary>
        /// The player attack that caused it, for its own hit-stop, shake and sound (null for enemies, hazards
        /// and, for now, hits shown from the network).
        /// </summary>
        public readonly AttackDefinition Attack;

        /// <summary>From a projectile (Power Surge bolt, thrown spike): the host allows a longer reach when checking it.</summary>
        public readonly bool Ranged;

        /// <summary>A shock punch (Forge's Charged Fists): breaks through enemy shields.</summary>
        public readonly bool Shock;

        /// <summary>
        /// Spark's electricity (Power Surge bolt, Cut Through wave): stuns the enemy it hurts. Not the same as
        /// <see cref="Shock"/>: a shield still blocks it, and a blocked hit stuns nobody.
        /// </summary>
        public readonly bool Stuns;

        /// <summary>Forge's Ground Slam: goes through and breaks a guard that can be broken (the Enforcer's shield).</summary>
        public readonly bool BreaksGuard;

        public DamageInfo(int amount, Vector2 direction, float knockback, Team sourceTeam, GameObject source,
            AttackDefinition attack = null, bool ranged = false, bool shock = false, bool stuns = false,
            bool breaksGuard = false)
        {
            Amount = amount;
            Direction = direction;
            Knockback = knockback;
            SourceTeam = sourceTeam;
            Source = source;
            Attack = attack;
            Ranged = ranged;
            Shock = shock;
            Stuns = stuns;
            BreaksGuard = breaksGuard;
        }

        public override string ToString() =>
            $"{Amount} dmg from {(Source != null ? Source.name : SourceTeam.ToString())} dir {Direction}";
    }
}
