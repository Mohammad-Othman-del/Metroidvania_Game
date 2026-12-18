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

        public DamageInfo(int amount, Vector2 direction, float knockback, Team sourceTeam, GameObject source)
        {
            Amount = amount;
            Direction = direction;
            Knockback = knockback;
            SourceTeam = sourceTeam;
            Source = source;
        }

        public override string ToString() =>
            $"{Amount} dmg from {(Source != null ? Source.name : SourceTeam.ToString())} dir {Direction}";
    }
}
