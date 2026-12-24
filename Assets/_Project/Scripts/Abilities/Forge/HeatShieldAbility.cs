using Metroidvania.Input;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Forge's Heat Shield (full game ability): press Ability 3 (F / R3) to withstand extreme heat for a few seconds, so
    /// he can walk through heat zones (Furnace Works' molten areas). A glowing shell shows while it's up and flickers
    /// just before it runs out. Everything else works normally while it's active.
    /// Online the partner's machine (and the host, which decides who gets burned) start the same timer when they hear
    /// he used it.
    /// </summary>
    public class HeatShieldAbility : AbilityBehaviour
    {
        [Tooltip("Seconds the shield lasts.")]
        [SerializeField, Min(0.5f)] float duration = 4f;
        [Tooltip("It flickers this long before running out, as a warning.")]
        [SerializeField, Min(0f)] float warningTime = 1f;
        [Tooltip("The glowing shell shown while the shield is up.")]
        [SerializeField] GameObject aura;
        [SerializeField] AudioClip activateClip;

        float activeUntil = -1f;

        /// <summary>Forge withstands heat right now.</summary>
        public bool IsActive => Time.time < activeUntil;

        public override bool WantsActivation(in PlayerInputFrame input) => input.Ability3Pressed && !Player.IsDead && !IsActive;

        public override void Activate(in PlayerInputFrame input) => Raise();

        /// <summary>Partner's machine and the host: he raised the shield on his machine.</summary>
        public override void ActivateRemote() => Raise();

        void Raise()
        {
            activeUntil = Time.time + duration;
            var feedback = Combat.CombatFeedback.Instance;
            if (feedback != null && activateClip != null)
                feedback.PlaySfx(activateClip, 0.7f, 0.8f);
        }

        void LateUpdate()
        {
            if (aura == null)
                return;
            float left = activeUntil - Time.time;
            bool show = left > 0f && (left > warningTime || Mathf.Repeat(Time.time * 8f, 1f) < 0.5f);
            if (aura.activeSelf != show)
                aura.SetActive(show);
        }
    }
}
