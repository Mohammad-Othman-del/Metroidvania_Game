using System;
using System.Collections.Generic;
using System.Linq;
using Metroidvania.Combat;
using Metroidvania.Input;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// A character's abilities (GDD section 7): which ones it has, whether each is unlocked
    /// (asked of <see cref="AbilityUnlocks"/>), cooldowns and charge cost. Each step it offers the
    /// input to the character's <see cref="AbilityBehaviour"/>s and starts the one that wants it.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    [DisallowMultipleComponent]
    public class AbilityController : MonoBehaviour
    {
        [Tooltip("Which character this is. Abilities belong to the slot, so unlocks follow the character.")]
        [SerializeField] CharacterSlot slot = CharacterSlot.None;
        [Tooltip("This character's abilities (in the slice: Forge = Shield Brace, Ground Slam; Spark = Wall Cling, Power Surge).")]
        [SerializeField] AbilityDefinition[] abilities = Array.Empty<AbilityDefinition>();

        readonly Dictionary<AbilityDefinition, float> readyAt = new();
        AbilityBehaviour[] behaviours = Array.Empty<AbilityBehaviour>();
        PlayerController controller;
        ChargeMeter charge;
        Health health;

        public CharacterSlot Slot => slot;
        public IReadOnlyList<AbilityDefinition> Abilities => abilities;

        /// <summary>An ability started (sound, effects, HUD).</summary>
        public event Action<AbilityDefinition> Used;

        /// <summary>A moment of an ability the partner's machine should see (the network layer sends it).</summary>
        public event Action<AbilityDefinition, byte> RemoteEventRaised;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            charge = GetComponent<ChargeMeter>();
            health = GetComponent<Health>();
            behaviours = GetComponents<AbilityBehaviour>();
            // Higher priority first; equal priorities keep their component order.
            var ordered = new List<AbilityBehaviour>(behaviours);
            behaviours = ordered.OrderByDescending(b => b.Priority).ToArray();

            // Starting signature abilities are unlocked from the beginning.
            foreach (AbilityDefinition ability in abilities)
            {
                AbilityUnlocks.Instance.Register(ability);
                if (ability != null && ability.startsUnlocked)
                    AbilityUnlocks.Instance.Unlock(ability, announce: false);
            }
        }

        // ------------------------------------------------------------------ queries

        public bool Has(AbilityDefinition ability) => Array.IndexOf(abilities, ability) >= 0;

        public int IndexOf(AbilityDefinition ability) => Array.IndexOf(abilities, ability);

        /// <summary>
        /// Online, on machines that only display this character: show the ability the owner just used
        /// (e.g. Spark's bolt flying), without any of its effects. The owner's machine decides those.
        /// </summary>
        public void PlayRemote(int index)
        {
            if (index < 0 || index >= abilities.Length)
                return;
            foreach (AbilityBehaviour behaviour in behaviours)
                if (behaviour.Definition == abilities[index])
                    behaviour.ActivateRemote();
        }

        /// <summary>Online, on machines that only display this character: a moment of an ability (see AbilityBehaviour.OnRemoteEvent).</summary>
        public void PlayRemoteEvent(int index, byte code)
        {
            if (index < 0 || index >= abilities.Length)
                return;
            foreach (AbilityBehaviour behaviour in behaviours)
                if (behaviour.Definition == abilities[index])
                    behaviour.OnRemoteEvent(code);
        }

        internal void RaiseRemoteEvent(AbilityBehaviour behaviour, byte code)
        {
            if (behaviour.Definition != null && Has(behaviour.Definition))
                RemoteEventRaised?.Invoke(behaviour.Definition, code);
        }

        public bool IsUnlocked(AbilityDefinition ability) => Has(ability) && AbilityUnlocks.Instance.IsUnlocked(ability);

        /// <summary>Seconds until it can be used again (0 = ready).</summary>
        public float CooldownLeft(AbilityDefinition ability) =>
            readyAt.TryGetValue(ability, out float t) ? Mathf.Max(0f, t - Time.time) : 0f;

        /// <summary>Unlocked, off cooldown, affordable, and the character is alive.</summary>
        public bool CanUse(AbilityDefinition ability)
        {
            if (!IsUnlocked(ability) || CooldownLeft(ability) > 0f)
                return false;
            if (health != null && health.IsDead)
                return false;
            if (ability.chargeCost > 0 && (charge == null || charge.Current < ability.chargeCost))
                return false;
            return true;
        }

        // ------------------------------------------------------------------ use

        /// <summary>
        /// Takes the cost and starts the cooldown if the ability can be used. Behaviours call this
        /// through <see cref="Tick"/>; the debug panel can call it directly to test.
        /// </summary>
        public bool TryUse(AbilityDefinition ability)
        {
            if (!CanUse(ability))
                return false;
            if (ability.chargeCost > 0 && !charge.TrySpend(ability.chargeCost))
                return false;

            readyAt[ability] = Time.time + ability.cooldown;
            Used?.Invoke(ability);
            return true;
        }

        /// <summary>
        /// Called by PlayerController every step on the machine that controls this character.
        /// Offers the input to each ability behaviour and starts the first one that wants it.
        /// </summary>
        public void Tick(in PlayerInputFrame input, float dt)
        {
            foreach (AbilityBehaviour behaviour in behaviours)
            {
                behaviour.Tick(input, dt);

                AbilityDefinition ability = behaviour.Definition;
                if (ability != null && behaviour.WantsActivation(input) && TryUse(ability))
                {
                    behaviour.Activate(input);
                    break; // one ability per press
                }
            }
        }
    }
}
