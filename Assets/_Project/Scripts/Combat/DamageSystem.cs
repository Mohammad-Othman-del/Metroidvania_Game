using System;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// The single place every hit passes through.
    /// Offline it applies damage straight away. Online, <see cref="Network"/> takes over: the host
    /// applies hits, and a client's hit becomes a request the host checks before applying it
    /// (GDD: the host validates all damage). Hitboxes and Health don't need to know which case it is.
    /// </summary>
    public static class DamageSystem
    {
        /// <summary>Set by the network layer during a session; null offline.</summary>
        public static ICombatNetwork Network { get; set; }

        /// <summary>
        /// Raised when a hit lands, for feedback (hit-stop, shake, sparks, sound). Online it is raised
        /// immediately on the attacker's machine so hits feel instant, and on the others when the
        /// host confirms the hit.
        /// </summary>
        public static event Action<Hurtbox, DamageInfo> Applied;

        /// <summary>Raised when a hit is blocked instead of landing (feedback: clang, sparks).</summary>
        public static event Action<Hurtbox, DamageInfo> BlockedHit;

        /// <summary>A clock that matches across machines online (Time.time offline).</summary>
        public static double SharedTime => Network != null ? Network.SharedTime : Time.time;

        /// <summary>Does this machine make the game's decisions? The host online, always true offline.</summary>
        public static bool IsAuthority => Network == null || Network.IsAuthority;

        /// <summary>Is this character controlled from this machine? Always true offline.</summary>
        public static bool IsLocallyControlled(GameObject character) => Network == null || Network.IsLocallyControlled(character);

        /// <summary>Should hitboxes of this attacker deal damage on this machine?</summary>
        public static bool SimulatesHitsFor(GameObject attacker) => Network == null || Network.SimulatesHitsFor(attacker);

        /// <summary>Applies (or, online, submits) the hit if the target can currently be damaged. Returns true if it landed.</summary>
        public static bool Apply(Hurtbox target, in DamageInfo info)
        {
            IDamageable damageable = target != null ? target.Owner : null;
            if (damageable == null || !damageable.CanBeDamaged)
                return false;

            // Blocked (e.g. Shield Brace): no damage. Online the host makes the final call.
            if (damageable is Health health && health.WouldBlock(info))
            {
                if (Network == null || !Network.TryRoute(target, info))
                    health.NotifyBlocked(info);
                BlockedHit?.Invoke(target, info);
                return true;
            }

            if (Network == null || !Network.TryRoute(target, info))
                damageable.TakeDamage(info);

            Applied?.Invoke(target, info);
            return true;
        }

        /// <summary>Plays block feedback for a block decided by the host that this machine didn't predict.</summary>
        public static void RaiseBlocked(Hurtbox target, in DamageInfo info) => BlockedHit?.Invoke(target, info);

        /// <summary>Plays hit feedback for a hit confirmed by the host that this machine didn't predict.</summary>
        public static void RaiseApplied(Hurtbox target, in DamageInfo info) => Applied?.Invoke(target, info);
    }
}
