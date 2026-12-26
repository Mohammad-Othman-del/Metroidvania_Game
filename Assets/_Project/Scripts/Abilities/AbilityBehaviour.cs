using Metroidvania.Input;
using Metroidvania.Player;
using UnityEngine;

namespace Metroidvania.Abilities
{
    /// <summary>
    /// Base for what an ability actually does (Shield Brace, Ground Slam...). One component per ability
    /// on the character. <see cref="AbilityController"/> handles unlocks, cooldowns and cost, and asks
    /// each behaviour whether the current input should trigger it.
    /// </summary>
    [RequireComponent(typeof(AbilityController))]
    public abstract class AbilityBehaviour : MonoBehaviour
    {
        [SerializeField] AbilityDefinition definition;

        protected AbilityController Abilities { get; private set; }
        protected PlayerController Player { get; private set; }

        public AbilityDefinition Definition => definition;

        protected virtual void Awake()
        {
            Abilities = GetComponent<AbilityController>();
            Player = GetComponent<PlayerController>();
        }

        /// <summary>
        /// Does this input mean "use me" right now? E.g. Forge's Ability button is Shield Brace on
        /// the ground and Ground Slam in the air. Unlock, cooldown and cost are checked separately.
        /// </summary>
        public abstract bool WantsActivation(in PlayerInputFrame input);

        /// <summary>Starts the ability. Cooldown and charge have already been taken.</summary>
        public abstract void Activate(in PlayerInputFrame input);

        /// <summary>
        /// Online, on the partner's machine: show this ability being used, with no real effect.
        /// Most abilities show through the synced movement state and need nothing here.
        /// </summary>
        public virtual void ActivateRemote() { }

        /// <summary>
        /// Online, on the partner's machine: a moment of this ability that the owner announced with
        /// <see cref="SendRemoteEvent"/> (e.g. Cut Through released). Codes are up to each ability.
        /// </summary>
        public virtual void OnRemoteEvent(byte code) { }

        /// <summary>Tells the partner's machine about a moment of this ability (nothing happens offline).</summary>
        protected void SendRemoteEvent(byte code)
        {
            if (Abilities != null)
                Abilities.RaiseRemoteEvent(this, code);
        }

        /// <summary>
        /// When two abilities want the same press, the higher priority is offered it first (e.g. a contextual use of a
        /// button before its everyday use). Unlock, cooldown and cost still apply.
        /// </summary>
        public virtual int Priority => 0;

        /// <summary>Called every step while the character is controlled here (for held or ongoing abilities).</summary>
        public virtual void Tick(in PlayerInputFrame input, float dt) { }
    }
}
