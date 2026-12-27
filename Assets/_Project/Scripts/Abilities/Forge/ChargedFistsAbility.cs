using System;
using System.Collections.Generic;
using Metroidvania.Input;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Charged Fists (full game ability, a co-op move): when Spark's Power Surge bolt hits Forge, his gauntlets charge for
    /// a few seconds (they glow on every screen). His next punch is a shock punch: extra damage, harder knockback, and
    /// it breaks through enemy shields (<see cref="Combat.EnemyShield"/>). Forge must have it unlocked. No button: the
    /// bolt charges it, the next attack spends it.
    /// Online the charge reaches every machine (the host uses it to accept the shock punch's extra damage).
    /// </summary>
    public class ChargedFistsAbility : AbilityBehaviour
    {
        [Tooltip("Seconds the gauntlets stay charged.")]
        [SerializeField, Min(0.5f)] float chargeTime = 5f;
        [Tooltip("Extra damage on the shock punch.")]
        [SerializeField, Min(0)] int bonusDamage = 3;
        [SerializeField, Min(1f)] float knockbackScale = 1.5f;
        [Tooltip("Shown on the gauntlets while charged.")]
        [SerializeField] GameObject glow;
        [SerializeField] AudioClip chargeClip;

        float chargedUntil = -1f;
        float lastChargedAt = -100f;

        static readonly List<ChargedFistsAbility> all = new();

        /// <summary>Every Forge in the scene with this ability (Spark's Charged Fists move looks for one in front of him).</summary>
        public static IReadOnlyList<ChargedFistsAbility> All => all;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        public int BonusDamage => bonusDamage;
        public float KnockbackScale => knockbackScale;
        public bool IsCharged => Time.time < chargedUntil;

        /// <summary>Unlocked, so a Power Surge bolt stops on Forge and charges him (otherwise it flies past).</summary>
        public bool CanBeCharged => Definition != null && Abilities != null && Abilities.IsUnlocked(Definition);

        /// <summary>Online: a Power Surge hit Forge on some machine; the network layer passes it to every machine.</summary>
        public event Action SurgeRequested;

        /// <summary>Online: Forge's machine spent the charge; the network layer clears the glow elsewhere.</summary>
        public event Action ShockUsed;

        // No button of its own.
        public override bool WantsActivation(in PlayerInputFrame input) => false;
        public override void Activate(in PlayerInputFrame input) { }

        /// <summary>Spark's Power Surge bolt hit Forge (on whichever machine the bolt flew). Needs Charged Fists unlocked.</summary>
        public void ReceiveSurge()
        {
            if (!CanBeCharged)
                return;
            if (SurgeRequested != null)
                SurgeRequested(); // online: every machine charges
            else
                Charge();
        }

        /// <summary>Spark, standing at this position, starts sending current into the gauntlets (on every machine): the pose for it.</summary>
        public event Action<Vector3> ReceiveStarted;

        /// <summary>Spark began the Charged Fists move with this Forge. Only for show; the charge itself comes with ReceiveSurge.</summary>
        public void BeginReceive(Vector3 from) => ReceiveStarted?.Invoke(from);

        /// <summary>Charge the gauntlets here (also the debug panel's test button).</summary>
        public void Charge()
        {
            chargedUntil = Time.time + chargeTime;
            lastChargedAt = Time.time;
            var feedback = Combat.CombatFeedback.Instance;
            if (feedback != null)
            {
                feedback.PlayImpact(transform.position + Vector3.up * 1.2f, Vector2.zero, new Color(0.55f, 0.95f, 1f), 12);
                if (chargeClip != null)
                    feedback.PlaySfx(chargeClip, 0.8f, 1.3f);
            }
        }

        /// <summary>Forge's machine, as an attack strikes: spend the charge if there is one.</summary>
        public bool TryConsumeShock()
        {
            if (!IsCharged)
                return false;
            chargedUntil = -1f;
            ShockUsed?.Invoke();
            return true;
        }

        /// <summary>Another machine spent it: just clear the glow here.</summary>
        public void ClearCharge() => chargedUntil = -1f;

        /// <summary>Host: was he charged recently enough for a shock punch to be believable?</summary>
        public bool WasChargedRecently(float slack) => Time.time - lastChargedAt <= chargeTime + slack;

        void LateUpdate()
        {
            if (glow != null && glow.activeSelf != IsCharged)
                glow.SetActive(IsCharged);
        }
    }
}
