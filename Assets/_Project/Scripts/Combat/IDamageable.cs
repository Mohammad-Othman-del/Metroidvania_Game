namespace Metroidvania.Combat
{
    /// <summary>Anything that can be hurt: players, enemies, the training dummy, breakable objects.</summary>
    public interface IDamageable
    {
        Team Team { get; }

        /// <summary>False while dead or invulnerable (e.g. dodging); hits are then ignored.</summary>
        bool CanBeDamaged { get; }

        void TakeDamage(in DamageInfo info);
    }

    /// <summary>
    /// Something that can make its object temporarily immune, such as the player's dodge.
    /// <see cref="Health"/> checks every one of these on its GameObject before taking damage.
    /// </summary>
    public interface IInvulnerabilitySource
    {
        bool IsInvulnerable { get; }
    }
}
