using System;
using System.Collections.Generic;
using UnityEngine;

namespace Metroidvania.Combat
{
    /// <summary>
    /// Health counted in pips (GDD section 5: most hits take 1). Other systems react through the
    /// events (flash, knockback, death, HUD) instead of Health knowing about them.
    ///
    /// Online, the host owns the value. On other machines this component is a "mirror": the network
    /// layer feeds it the host's value (raising the same events), and requests like Heal or RestoreFull
    /// are forwarded to the host instead of being applied here.
    /// </summary>
    [DisallowMultipleComponent]
    public class Health : MonoBehaviour, IDamageable
    {
        [SerializeField] Team team = Team.Enemies;
        [SerializeField, Min(1)] int maxHealth = 5;
        [Tooltip("Seconds of invulnerability after taking a hit. 0 = none. " +
                 "Players usually want a little so one enemy can't hit them several times in a row.")]
        [SerializeField, Min(0f)] float invulnerableAfterHit;

        int current;
        float invulnerableUntil;
        IInvulnerabilitySource[] invulnerabilitySources;
        IDamageFilter[] damageFilters;
        IHealthAuthority authority;

        static readonly List<Health> active = new();

        /// <summary>Every enabled Health in the game, so enemies can find players without searching the scene.</summary>
        public static IReadOnlyList<Health> Active => active;

        public Team Team => team;
        public int Max => maxHealth;
        public int Current => current;
        public bool IsDead => current <= 0;

        /// <summary>True when another machine (the host) owns this health and this one only displays it.</summary>
        public bool IsMirror => authority != null;

        public bool IsInvulnerable
        {
            get
            {
                if (Time.time < invulnerableUntil)
                    return true;
                if (invulnerabilitySources == null)
                    return false;
                foreach (IInvulnerabilitySource source in invulnerabilitySources)
                    if (source.IsInvulnerable)
                        return true;
                return false;
            }
        }

        public bool CanBeDamaged => !IsDead && !IsInvulnerable;

        /// <summary>Took damage and survived or died from it. Raised before <see cref="Died"/>.</summary>
        public event Action<DamageInfo> Damaged;

        /// <summary>Health reached zero. Raised once until health is restored.</summary>
        public event Action<DamageInfo> Died;

        /// <summary>Amount healed.</summary>
        public event Action<int> Healed;

        /// <summary>(current, max) after any change. Handy for health bars.</summary>
        public event Action<int, int> Changed;

        void Awake()
        {
            current = maxHealth;
            invulnerabilitySources = GetComponents<IInvulnerabilitySource>();
            damageFilters = GetComponents<IDamageFilter>();
        }

        void OnEnable() => active.Add(this);

        void OnDisable() => active.Remove(this);

        /// <summary>A hit was blocked (e.g. by Shield Brace): no damage was taken.</summary>
        public event Action<DamageInfo> Blocked;

        /// <summary>Would this hit be blocked right now (shield raised towards the attacker...)?</summary>
        public bool WouldBlock(in DamageInfo info)
        {
            if (damageFilters == null)
                return false;
            foreach (IDamageFilter filter in damageFilters)
                if (filter.Blocks(info))
                    return true;
            return false;
        }

        /// <summary>Raises <see cref="Blocked"/>. Also used online to show a block the host decided.</summary>
        public void NotifyBlocked(in DamageInfo info) => Blocked?.Invoke(info);

        public void TakeDamage(in DamageInfo info)
        {
            if (IsMirror || !CanBeDamaged || info.Amount <= 0)
                return; // mirrors receive damage from the host instead
            if (WouldBlock(info))
            {
                NotifyBlocked(info);
                return;
            }

            current = Mathf.Max(current - info.Amount, 0);
            if (invulnerableAfterHit > 0f)
                invulnerableUntil = Time.time + invulnerableAfterHit;

            Damaged?.Invoke(info);
            Changed?.Invoke(current, maxHealth);
            if (current == 0)
                Died?.Invoke(info);
        }

        public void Heal(int amount)
        {
            if (IsMirror)
            {
                authority.RequestHeal(amount);
                return;
            }
            if (IsDead || amount <= 0 || current == maxHealth)
                return;

            int before = current;
            current = Mathf.Min(current + amount, maxHealth);
            Healed?.Invoke(current - before);
            Changed?.Invoke(current, maxHealth);
        }

        /// <summary>Back to full, e.g. after respawning or resting at a bench. Also revives.</summary>
        public void RestoreFull()
        {
            if (IsMirror)
            {
                authority.RequestRestoreFull();
                return;
            }
            current = maxHealth;
            invulnerableUntil = 0f;
            Changed?.Invoke(current, maxHealth);
        }

        /// <summary>Brings a downed character back with some health. Authority only (the host online).</summary>
        public void Revive(int amount)
        {
            if (IsMirror || !IsDead)
                return;
            current = Mathf.Clamp(amount, 1, maxHealth);
            Changed?.Invoke(current, maxHealth);
        }

        /// <summary>Drops health to zero regardless of invulnerability (instant-death pits, debug tools).</summary>
        public void Kill()
        {
            if (IsMirror)
            {
                authority.RequestKill();
                return;
            }
            if (IsDead)
                return;
            current = 0;
            Changed?.Invoke(current, maxHealth);
            Died?.Invoke(new DamageInfo(0, Vector2.zero, 0f, Team.Neutral, null));
        }

        /// <summary>Can't be damaged for the given time (e.g. right after respawning).</summary>
        public void GrantInvulnerability(float seconds)
        {
            invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds); // also drives the blink here
            if (IsMirror)
                authority.RequestInvulnerability(seconds);
        }

        /// <summary>Changes max health (health upgrades). Optionally refills.</summary>
        public void SetMax(int max, bool refill)
        {
            if (IsMirror)
                return; // the host's value arrives through SetFromNetwork
            maxHealth = Mathf.Max(1, max);
            current = refill ? maxHealth : Mathf.Min(current, maxHealth);
            Changed?.Invoke(current, maxHealth);
        }

        // ------------------------------------------------------------------ network mirror

        /// <summary>Makes this a mirror of a value owned elsewhere (null = own the value again).</summary>
        public void SetAuthority(IHealthAuthority owner) => authority = owner;

        /// <summary>Mirror only: shows the host's value, raising Changed (and Died when it reaches zero).</summary>
        public void SetFromNetwork(int value, int max)
        {
            bool wasDead = IsDead;
            maxHealth = Mathf.Max(1, max);
            current = Mathf.Clamp(value, 0, maxHealth);
            Changed?.Invoke(current, maxHealth);
            if (!wasDead && IsDead)
                Died?.Invoke(new DamageInfo(0, Vector2.zero, 0f, Team.Neutral, null));
        }

        /// <summary>Mirror only: a hit the host applied, so flash and knockback play here too.</summary>
        public void ShowDamageFromNetwork(in DamageInfo info)
        {
            if (invulnerableAfterHit > 0f)
                invulnerableUntil = Time.time + invulnerableAfterHit; // keeps the blink in step with the host
            Damaged?.Invoke(info);
        }
    }
}
