namespace Metroidvania.Combat
{
    /// <summary>
    /// How combat talks to the network without depending on it. The network layer registers an
    /// implementation in <see cref="DamageSystem.Network"/> while a session runs; offline it is null
    /// and every hit is simply applied locally.
    /// </summary>
    public interface ICombatNetwork
    {
        /// <summary>
        /// Should hitboxes belonging to this attacker deal damage on this machine? Each hit must be
        /// detected on exactly one machine: players' on their owner's, enemies' and hazards' on the host.
        /// </summary>
        bool SimulatesHitsFor(UnityEngine.GameObject attacker);

        /// <summary>
        /// Takes over a detected hit (apply it on the host, or send it to the host as a request).
        /// Returns false if the target isn't networked, so the hit is applied locally instead.
        /// </summary>
        bool TryRoute(Hurtbox target, in DamageInfo info);

        /// <summary>A clock that reads the same on every machine (for hazards' rhythm).</summary>
        double SharedTime { get; }

        /// <summary>Is this character controlled from this machine (my character, not my partner's)?</summary>
        bool IsLocallyControlled(UnityEngine.GameObject character);

        /// <summary>Does this machine make the game's decisions (the host, or anyone while offline)?</summary>
        bool IsAuthority { get; }
    }

    /// <summary>
    /// Where a mirrored <see cref="Health"/> sends changes it isn't allowed to make itself.
    /// Online, health values are owned by the host; other machines only display them.
    /// </summary>
    public interface IHealthAuthority
    {
        void RequestHeal(int amount);
        void RequestRestoreFull();
        void RequestKill();
        void RequestInvulnerability(float seconds);
    }
}
